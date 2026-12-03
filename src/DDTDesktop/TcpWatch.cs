// 读系统 TCP 连接表（iphlpapi），判断某个 Flash 插件进程是否还连着游戏服。
// 游戏 socket 由 Flash 自己用 Winsock 建连，所以连接归属在 ppapi 进程上；
// 排除 80/443/53，避免把素材下载/HTTP 长连接误当成"游戏在线"。
using System;
using System.Runtime.InteropServices;

namespace DDTDesktop
{
    static class TcpWatch
    {
        [DllImport("iphlpapi.dll", SetLastError = true)]
        static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int pdwSize, bool sort,
            int af, int tableClass, int reserved);

        const int AF_INET = 2;
        const int TCP_TABLE_OWNER_PID_ALL = 5;
        const uint ERROR_INSUFFICIENT_BUFFER = 122;
        const uint MIB_TCP_STATE_ESTAB = 5;

        [StructLayout(LayoutKind.Sequential)]
        struct MIB_TCPROW_OWNER_PID
        {
            public uint state;
            public uint localAddr;
            public uint localPort;
            public uint remoteAddr;
            public uint remotePort;
            public uint owningPid;
        }

        /// <summary>端口在 MIB 行里是网络字节序，只占低 16 位</summary>
        static int HostPort(uint v)
        {
            int p = (int)(v & 0xFFFF);
            return ((p & 0xFF) << 8) | ((p >> 8) & 0xFF);
        }

        /// <summary>该进程已建立（ESTABLISHED）且对端不是 80/443/53 的连接数</summary>
        public static int CountGameConnections(int pid)
        {
            int count;
            string desc;
            GetGameConnections(pid, out count, out desc);
            return count;
        }

        /// <summary>
        /// 统计游戏连接并给出对端 "ip:port" 描述（用于日志，排查连到了哪个频道服）。
        /// 端口排除 80/443/53，避免把素材下载连接当成游戏 socket。
        /// </summary>
        public static void GetGameConnections(int pid, out int count, out string desc)
        {
            count = 0;
            desc = "";
            if (pid <= 0) return;
            IntPtr buf = IntPtr.Zero;
            try
            {
                int size = 0;
                uint r = GetExtendedTcpTable(IntPtr.Zero, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0);
                if (r != ERROR_INSUFFICIENT_BUFFER || size <= 0) return;

                buf = Marshal.AllocHGlobal(size);
                r = GetExtendedTcpTable(buf, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0);
                if (r != 0) return;

                int entries = Marshal.ReadInt32(buf);
                int rowSize = Marshal.SizeOf(typeof(MIB_TCPROW_OWNER_PID));
                IntPtr row = (IntPtr)((long)buf + 4);
                for (int i = 0; i < entries; i++, row = (IntPtr)((long)row + rowSize))
                {
                    var e = (MIB_TCPROW_OWNER_PID)Marshal.PtrToStructure(row, typeof(MIB_TCPROW_OWNER_PID));
                    if (e.owningPid != (uint)pid) continue;
                    if (e.state != MIB_TCP_STATE_ESTAB) continue;
                    int port = HostPort(e.remotePort);
                    if (port == 80 || port == 443 || port == 53) continue;
                    count++;
                    string ep;
                    try { ep = new System.Net.IPAddress((long)e.remoteAddr).ToString() + ":" + port; }
                    catch { ep = "?" + ":" + port; }
                    desc = desc.Length == 0 ? ep : desc + "," + ep;
                }
            }
            catch { count = 0; desc = ""; }
            finally
            {
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
            }
        }
    }
}
