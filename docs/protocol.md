# 弹弹堂（7Road 代理）登录协议文档

> 通过 Ghidra 静态反编译 + Frida 动态 hook + 抓包样本三重验证。
> 所有结论均经过真实账号实测（返回 `value="true"` 并成功进入游戏）。

## 登录验证接口

```
GET http://ddtgn-login.7road.net/Check7RoadLogin.ashx
```

## 请求参数

| 参数 | 说明 | 示例 |
|------|------|------|
| `username` | 账号（明文） | `ddt2575525962` |
| `password` | 密码（明文） | `ddt2575525962` |
| `time` | UTC 秒级时间戳（10 位） | `1795638540` |
| `serverid` | 区服 ID | `100001` |
| `sign` | **签名（必须正确）**，见下 | `e6cfa159...` |
| `userkey` | **服务器不校验**，可为空或任意值 | `ef969c0c...` |

## sign 签名算法（已破解 ✅）

```python
KEY = "DDT_CLIENT_7Road_aIYDUhblcYBSxvlupQVoVPFQLRRCGqAY"

raw = md5_hex(username + password + time + KEY)   # 32 个小写 hex 字符

# 字节交换（对 32 字符 hex 串，下标从 0 起）：
#   (3,13) (4,25) (7,19) (10,21) (15,29)
def transform(h):
    l = list(h)
    for a, b in [(3,13),(4,25),(7,19),(10,21),(15,29)]:
        l[a], l[b] = l[b], l[a]
    return ''.join(l)

sign = transform(raw)
```

### 验证样本（三个全部匹配）

| time | 真实 sign | 复现结果 |
|------|-----------|----------|
| 1795638540 | `e6cfa159b71059d2f4482c0eeff13408` | ✅ |
| 1795639342 | `73230fa52822fff551dad098d4f29326` | ✅ |
| 1795640467 | `b49f00d05a52d86af8f14093c05e0882` | ✅（Frida 实时抓取） |

### userkey 说明

- 两次登录值相同（`ef969c0cd36dfdb188078292b611b95b`），来自 duilib XML 属性串
- 实测：空值/随机值均登录成功，**服务器不校验此参数**
- 原客户端逻辑：`FUN_00411df0`（MD5+变换）对某全局串计算后缓存（`FUN_00412c50` 写入对象 +0x3c）

## 响应格式

```xml
<Result value="true" message="账号登录成功!"
        url="http://quest1000.ddt.7road.net/ddtclientLogin.ashx?username=10023452075&amp;password=VHFCsE&amp;time=1795640529216&amp;sign=b6b50f86...&amp;request=quest1000.ddt.7road.net&amp;uuid=..." />
```

- `value`：`true` 成功 / `false` 失败
- `message`：失败原因（`登录失败,参数错误!` = 缺参数；`登录失败,系统验证失败!` = sign 错误）
- `url`：**游戏入口地址**——成功后由 CEF 直接加载（内部是二次登录：
  服务器下发临时 `username`（数字 ID）、`password`（随机 token）、毫秒 `time`、服务器侧 `sign`、`uuid`）

## 客户端架构（旧版参考）

| 组件 | 说明 |
|------|------|
| 内核 | CEF 75.1.14 / Chromium 75.0.3770.100（PPAPI Flash 可用的老内核） |
| Flash | `plugins/pepflashplayer.dll` 26.0.0.151（无时间炸弹的老版本） |
| UI 框架 | duilib（皮肤 zip 内嵌于 exe：`Resources/themes/default/ClientSkin/MainSkin.xml`） |
| 窗口 | `maxinfo="1420,750"` 硬编码上限（已通过补丁放开到 2560,1440） |
| 账号存储 | `Data/UserList.xml`（base64 密码，多平台代理：7Road/4399/多玩/7k7k/YY） |
| 更新机制 | 启动时 `DDTUpdate.exe` 拉 `UpdateFile/FileList.xml`（53 文件 MD5 清单）校验还原 |
| 多开 | 互斥量 `10767BD1-1988-4DDE-9D46-1D89B29CF3C8` 单实例限制（仅 loader） |

## 平台代理接口（loader 支持的其他平台）

| 平台 | 接口 | 备注 |
|------|------|------|
| 7Road | `Check7RoadLogin.ashx` | 本文档主协议 |
| 4399 | `Check4399Login.ashx` / `Get4399LoginURL.ashx` | key: `DDT_CLIENT_4399_MfNnDZiGsFmdSyBXJyxkYZOVDQsPrPJc` 及 GETURL 变体 |
| 7k7k | `Check7k7kLogin.ashx` | key: `DDT_CLIENT_7k7k_qXwgVYThjNoJwwiucEATIuAqZbdyBCtE` |
| YY | `CheckYYLogin.ashx` | key: `DDT_CLIENT_YY_lOlZYeI2DxFGOxhGKjCdKB4UTV6Aj4vB` |

## 验证用 Python 实现

```python
import hashlib, time, urllib.request

KEY = "DDT_CLIENT_7Road_aIYDUhblcYBSxvlupQVoVPFQLRRCGqAY"

def transform(h):
    l = list(h)
    for a, b in [(3,13),(4,25),(7,19),(10,21),(15,29)]:
        l[a], l[b] = l[b], l[a]
    return ''.join(l)

def login(username, password, serverid="100001"):
    t = str(int(time.time()))
    sign = transform(hashlib.md5((username + password + t + KEY).encode()).hexdigest())
    qs = f"username={username}&password={password}&time={t}&serverid={serverid}&sign={sign}&userkey="
    with urllib.request.urlopen(f"http://ddtgn-login.7road.net/Check7RoadLogin.ashx?{qs}", timeout=15) as r:
        return r.read().decode("utf-8")
```

## 反编译产物索引（D:\workspace\_tools\decomp_out\）

| 文件 | 内容 |
|------|------|
| `all_decompiled.c` | 全量 5917 个函数伪代码（6.3MB） |
| `string_xref_map.txt` | 字符串 → 引用函数映射 |
| `auth_decompiled.c` | 验证函数族（FUN_00405610 等） |
| `sign_decompiled.c` / `crypt_callers.c` | 签名相关（部分失败） |

关键函数：
- `FUN_00405610`：7Road 登录验证 + URL 拼接（vtable @ 0x4fadb4）
- `FUN_00411df0`：MD5 包装（输入 UTF-8 化 → `FUN_00447a40` Update → `FUN_00448210` Final → hex）
- `FUN_00411f70`：hex 字节交换变换（len>31 时，5 对交换）
- `FUN_00412c50`：机器指纹收集（卷序列号 + CPUID）+ 写 sign 对象
- `FUN_00406690` / `FUN_00443580`：HTTP 请求执行
- `FUN_00415220`：响应 XML 解析

## Flash 自动运行配置（CefSharp 87 spike 验证通过）

```csharp
settings.CefCommandLineArgs.Add("ppapi-flash-path", flashDllPath);      // pepflashplayer.dll (x86!)
settings.CefCommandLineArgs.Add("ppapi-flash-version", "26.0.0.151");
settings.CefCommandLineArgs.Add("allow-outdated-plugins", "1");
settings.CefCommandLineArgs.Add("plugin-policy", "allow");
settings.CefCommandLineArgs.Add("run-all-flash-in-allow-listing", "1");
settings.CefCommandLineArgs["disable-features"] = "PreferHtmlOverPlugins,BlockSmallPlugins,PluginPlaceholder";
settings.Locale = "zh-CN";   // 连字符！否则 DependencyChecker 报缺 locales\zh_CN.pak
settings.LogSeverity = LogSeverity.Info;
settings.LogFile = logPath;
settings.CachePath = cachePath;
```

登录进入游戏后（FrameLoadEnd ddtclientLogin）：
1. 读取页面 `<pre>` 文本提取游戏 URL → `browser.Load(url)`
2. `RequestContext.SetPreference("profile.default_content_setting_values.plugins", 1, ...)`
3. `RequestContext.SetPreference("profile.content_settings.exceptions.plugins",
   "{\"http://[*.]7road.net:*\":{\"setting\":1},\"https://[*.]7road.net:*\":{\"setting\":1}}", ...)`

分发目录必需文件：`CefSharp.BrowserSubprocess.exe`、`CefSharp/x86/CefSharp.Core.Runtime.dll`、
CEF 全套 native、`flash/pepflashplayer.dll`。

---

## 多平台渠道（v0.2 实现，2026-11-26 实测）

所有渠道**共用登录主机** `http://ddtgn-login.7road.net/`，仅路径与签名 KEY 不同；
参数格式与 7Road 完全一致（`username/password/time/serverid/sign/userkey`）。
KEY 来自 DDTLoader.exe 的 UTF-16 字符串表。

| 渠道 | 路径 | 签名 KEY |
|------|------|----------|
| 7road / 7road经典 | `/Check7RoadLogin.ashx` | `DDT_CLIENT_7Road_aIYDUhblcYBSxvlupQVoVPFQLRRCGqAY` |
| 4399 | `/Check4399Login.ashx` | `DDT_CLIENT_4399_MfNnDZiGsFmdSyBXJyxkYZOVDQsPrPJc` |
| 7k7k | `/Check7k7kLogin.ashx` | `DDT_CLIENT_7k7k_qXwgVYThjNoJwwiucEATIuAqZbdyBCtE` |

另有两个未采用的东西（记录备查）：
- `Get4399LoginURL.ashx` + KEY `DDT_CLIENT_4399_GETURL_Iyy40Np8TGTsDr1y8OCHZuZ9lxRIIEfG`（4399 网站登录流程的中间接口）
- `CheckYYLogin.ashx` + KEY `DDT_CLIENT_YY_lOlZYeI2DxFGOxhGKjCdKB4UTV6Aj4vB`（YY 端点实测超时，且用户决定不做）
- 多玩（DUOWAN）在二进制里只有平台标识（`ddt.wan.com`/`ddts.wan.com`），无独立登录端点，用户决定不做

### 探测结论（假账号实测）

| 渠道 | 响应 | 含义 |
|------|------|------|
| 7road | `登录失败,用户名和密码错误!` | 格式/签名正确，仅凭据错 |
| 7k7k | `登录失败,用户名和密码错误!` | 同上（KEY 与格式已验证） |
| 4399 | `value="true"` + `url="http://web.4399.com/user/?_c=login&user=..&pwd=0x...&code=&systime=.."` | **4399 走网页授权**：服务端把密码转成 `pwd=0x<hash>` 的校验地址，客户端加载该地址由 4399 站点完成登录，成功后跳游戏。真实账号页面会返回 `{"state":false,"code":320,"msg":"用户不存在"}` 之类业务结果 |
