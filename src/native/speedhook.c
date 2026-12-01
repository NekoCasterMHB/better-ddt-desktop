// speedhook32.dll —— 被注入到 CEF 的 Flash 插件进程（--type=ppapi）里，
// 通过改写 Flash 模块的导入表（IAT）把时间函数换成按倍速缩放的实现。
//
// 只改 pepflashplayer.dll 的导入表，不动 Chromium 自己的计时，避免影响网络/IPC 超时。
// 倍速来自共享内存 "Local\DDTSpeed"（int，倍速 x1000，由客户端写入）。
//
// 构建: python -m ziglang cc -target x86-windows-gnu -shared -O2 -o speedhook32.dll speedhook.c

#include <windows.h>
#include <stdint.h>

typedef BOOL (WINAPI *QPC_FN)(LARGE_INTEGER *);
typedef DWORD (WINAPI *GTC_FN)(void);
typedef DWORD (WINAPI *TGT_FN)(void);

static QPC_FN  g_realQPC;
static GTC_FN  g_realGTC;
static TGT_FN  g_realTGT;
static volatile LONG *g_ratio;      // 倍速 x1000

static double qAnchorReal, qAnchorVirt, qLastReal;
static int    qInit;
static float  qK = 1.0f;

static double mAnchorReal, mAnchorVirt, mLastReal;
static int    mInit;
static float  mK = 1.0f;

static float ratio(void)
{
    LONG v = g_ratio ? *g_ratio : 1000;
    if (v < 1000) v = 1000;
    if (v > 5000) v = 5000;
    return (float)v / 1000.0f;
}

// 虚拟时钟：线性拉伸，改倍速时以"旧系数下的当前虚拟值"为新锚点，保证单调
static double scale_q(double real)
{
    float k = ratio();
    if (!qInit) { qInit = 1; qK = k; qAnchorReal = qAnchorVirt = qLastReal = real; return real; }
    if (k != qK) {
        double cur = qAnchorVirt + (real - qAnchorReal) * qK;
        qK = k; qAnchorReal = real; qAnchorVirt = cur;
    }
    qLastReal = real;
    return qAnchorVirt + (real - qAnchorReal) * (double)k;
}

static double scale_m(double real)
{
    float k = ratio();
    if (!mInit) { mInit = 1; mK = k; mAnchorReal = mAnchorVirt = mLastReal = real; return real; }
    if (k != mK) {
        double cur = mAnchorVirt + (real - mAnchorReal) * mK;
        mK = k; mAnchorReal = real; mAnchorVirt = cur;
    }
    mLastReal = real;
    return mAnchorVirt + (real - mAnchorReal) * (double)k;
}

static BOOL WINAPI HookQPC(LARGE_INTEGER *p)
{
    BOOL r = g_realQPC(p);
    if (!r || !p) return r;
    // 始终返回虚拟时钟（倍速=1 也走）：否则从 3x 切回 1x 时时间戳会倒退几分钟，
    // Flash 的帧循环拿到巨大负 delta 就卡死。scale 函数在切倍速时会重设锚点，保证单调连续。
    double real = (double)p->QuadPart;
    double v = scale_q(real) + 0.5;
    p->QuadPart = (LONGLONG)v;
    return r;
}

static DWORD WINAPI HookGTC(void)
{
    DWORD real = g_realGTC();
    // 同上：不再在 1x 时直接返回真实时钟，避免时间倒流
    return (DWORD)((uint32_t)(int64_t)scale_m((double)real));
}

static DWORD WINAPI HookTGT(void)
{
    DWORD real = g_realTGT();
    return (DWORD)((uint32_t)(int64_t)scale_m((double)real));
}

// 把一个模块导入表里指定的函数换成我们的实现
static int patch_module(HMODULE mod, const char *name, void *replacement, void **original)
{
    if (!mod) return 0;
    BYTE *base = (BYTE *)mod;
    IMAGE_DOS_HEADER *dos = (IMAGE_DOS_HEADER *)base;
    if (dos->e_magic != IMAGE_DOS_SIGNATURE) return 0;
    IMAGE_NT_HEADERS *nt = (IMAGE_NT_HEADERS *)(base + dos->e_lfanew);
    if (nt->Signature != IMAGE_NT_SIGNATURE) return 0;

    IMAGE_DATA_DIRECTORY dir = nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT];
    if (!dir.VirtualAddress) return 0;

    IMAGE_IMPORT_DESCRIPTOR *imp = (IMAGE_IMPORT_DESCRIPTOR *)(base + dir.VirtualAddress);
    for (; imp->Name; imp++) {
        IMAGE_THUNK_DATA *thunkName = (IMAGE_THUNK_DATA *)(base + (imp->OriginalFirstThunk ? imp->OriginalFirstThunk : imp->FirstThunk));
        IMAGE_THUNK_DATA *thunkAddr = (IMAGE_THUNK_DATA *)(base + imp->FirstThunk);
        for (; thunkName->u1.AddressOfData; thunkName++, thunkAddr++) {
            if (thunkName->u1.Ordinal & IMAGE_ORDINAL_FLAG) continue;
            IMAGE_IMPORT_BY_NAME *ibn = (IMAGE_IMPORT_BY_NAME *)(base + thunkName->u1.AddressOfData);
            if (lstrcmpiA((LPCSTR)ibn->Name, name) != 0) continue;

            DWORD oldProt = 0;
            if (!VirtualProtect(&thunkAddr->u1.Function, sizeof(void *), PAGE_READWRITE, &oldProt)) continue;
            if (original && !*original) *original = (void *)thunkAddr->u1.Function;
            thunkAddr->u1.Function = (ULONG_PTR)replacement;
            VirtualProtect(&thunkAddr->u1.Function, sizeof(void *), oldProt, &oldProt);
            return 1;
        }
    }
    return 0;
}

static DWORD WINAPI InitThread(LPVOID param)
{
    (void)param;

    // 共享内存（客户端创建；拿不到就保持 1.0x）
    // 按进程独立倍速：优先 Local\DDTSpeed_<pid>（客户端为每个插件进程单独建），找不到退回全局
    {
        char mapName[64];
        DWORD pid = GetCurrentProcessId();
        wsprintfA(mapName, "Local\\DDTSpeed_%lu", (unsigned long)pid);
        HANDLE map = OpenFileMappingA(FILE_MAP_READ | FILE_MAP_WRITE, FALSE, mapName);
        if (!map) map = OpenFileMappingA(FILE_MAP_READ | FILE_MAP_WRITE, FALSE, "Local\\DDTSpeed");
        if (map) g_ratio = (volatile LONG *)MapViewOfFile(map, FILE_MAP_READ | FILE_MAP_WRITE, 0, 0, sizeof(LONG));
    }

    // 原函数地址：从 kernel32 / winmm 直接取
    HMODULE k32 = GetModuleHandleA("kernel32.dll");
    HMODULE mm = LoadLibraryA("winmm.dll");
    g_realQPC = (QPC_FN)GetProcAddress(k32, "QueryPerformanceCounter");
    g_realGTC = (GTC_FN)GetProcAddress(k32, "GetTickCount");
    if (mm) g_realTGT = (TGT_FN)GetProcAddress(mm, "timeGetTime");

    // 等 Flash 模块加载（插件进程里通常已加载，保险起见重试 15 秒）
    HMODULE flash = NULL;
    for (int i = 0; i < 60 && !flash; i++) {
        flash = GetModuleHandleA("pepflashplayer.dll");
        if (!flash) Sleep(250);
    }
    if (!flash) return 0;

    void *o1 = (void *)g_realQPC;
    patch_module(flash, "QueryPerformanceCounter", (void *)HookQPC, &o1);
    patch_module(flash, "GetTickCount", (void *)HookGTC, (void **)&g_realGTC);
    if (g_realTGT) patch_module(flash, "timeGetTime", (void *)HookTGT, (void **)&g_realTGT);
    return 0;
}

BOOL WINAPI DllMain(HINSTANCE inst, DWORD reason, LPVOID reserved)
{
    (void)inst; (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        DisableThreadLibraryCalls(inst);
        HANDLE t = CreateThread(NULL, 0, InitThread, NULL, 0, NULL);
        if (t) CloseHandle(t);
    }
    return TRUE;
}
