# DDTDesktop macOS 移植设计（CEF 87 + Rust `cef` crate）

> 目标：在 macOS 上复刻 Windows v0.2 客户端体验（工作台 + 多账号标签 + Flash 自动运行，
> 永不出现插件许可提示），技术栈与 Windows 同源：CEF（Chromium Embedded Framework）。

---

## 1. 硬约束（先说明天花板）

| 约束 | 事实 | 影响 |
|------|------|------|
| Flash 支持上限 | Chromium 87 是最后一个带 PPAPI Flash 的内核（Chromium 88 移除） | CEF 版本钉死 87 |
| CEF 87 mac 构建 | 官方 cef-builds 提供 `cef_binary_87.1.14+chromium-87.0.4280.141_macosx64`（**仅 x64**） | Apple Silicon 必须 Rosetta 2 |
| Flash mac 插件 | Adobe PPAPI Flash mac 最后版本 32.0.0.465，形态为 `PepperFlashPlayer.plugin`（bundle 目录） | 从 Chrome/Chromium 86–87 mac 安装包提取 |
| 强制放行 | 只有 CEF 的 `OnBeforePluginLoad → PLUGIN_POLICY_ALLOW`；NW.js/Electron 无此钩子 | 这就是选 CEF 的唯一理由 |
| 代码签名 | 本地自用可 ad-hoc（`codesign -s -`）；对外分发需 Apple Developer ID + 公证 | 影响分发方式 |

---

## 2. 总体架构

```
DDTDesktop.app
└── Contents/
    ├── MacOS/
    │   └── DDTDesktop                  ← Rust 主程序（浏览器进程）
    ├── Frameworks/
    │   ├── Chromium Embedded Framework.framework   ← CEF 87 mac x64
    │   └── DDTDesktop Helper.app                   ← CEF 子进程（同一二进制改名，--type=... 参数区分）
    └── Resources/
        ├── ui/                          ← 工作台前端（HTML/CSS/JS，复用 NW.js 版 index.html 改造）
        └── PepperFlashPlayer.plugin     ← Adobe PPAPI Flash 32.0.0.465 (mac)
```

进程内结构（Rust 主进程）：

```
┌───────────────────────────── DDTDesktop.app ─────────────────────────────┐
│                                                                          │
│  ┌────────────┐   fetch   ┌──────────────────────────────┐               │
│  │ 工作台浏览器 │ ────────▶ │ Rust 内置本地 HTTP API        │               │
│  │ (CEF windowed│ ◀──────── │ 127.0.0.1:<随机端口>          │               │
│  │  app://ui)  │           │ /api/login  /api/accounts ... │               │
│  └────────────┘           └──────────┬───────────────────┘               │
│        │                              │ 登录成功 → 创建游戏视图            │
│        ▼                              ▼                                  │
│  ┌─────────────────────────────────────────────────────────┐             │
│  │ TabManager（Rust）                                       │             │
│  │  ├─ tab1: NSView + CefBrowser(RequestContext A)  ← 账号1 │             │
│  │  ├─ tab2: NSView + CefBrowser(RequestContext B)  ← 账号2 │             │
│  │  └─ 每个 RequestContext 独立 cache/cookie → 多号在线     │             │
│  └─────────────────────────────────────────────────────────┘             │
│                                                                          │
│  CefApp::OnBeforeCommandLineProcessing → Flash 参数                      │
│  RequestContextHandler::OnBeforePluginLoad → PLUGIN_POLICY_ALLOW         │
└──────────────────────────────────────────────────────────────────────────┘
```

**分层说明**

- **工作台**（登录/账号/渠道筛选/排序）跑在一个 CEF windowed browser 里，加载本地
  `ui/index.html`。直接改造 NW.js 版的 HTML —— 那套 UI 已完成并验证过，只需把
  `<webview>` 换成 `fetch` 调 Rust 本地 API。
- **游戏页**每个账号一个独立 `CefBrowser`（windowed 模式，挂在各自 NSView 上），
  按需显示/隐藏，等价于 Windows 版 `GamePanel` 的叠加逻辑。CEF 没有原生标签页，
  标签切换由 Rust `TabManager` 控制 NSView 的 `hidden`。
- **登录协议**在 Rust 侧完成（不依赖页面 JS），成功后直接把游戏页 URL 交给新
  `CefBrowser` 加载。

---

## 3. 模块划分（Rust workspace）

```
ddt-desktop/
├── Cargo.toml            (workspace)
├── core/                 # 纯 Rust，无 CEF 依赖，可 cargo test
│   ├── protocol.rs       # sign = byteswap(md5(user+pass+time+KEY))，直连 IP + Host 头
│   ├── accounts.rs       # accounts.json（与 Windows 版格式一致，可直接互通）
│   └── servers.rs        # 1–10 区 → serverid 100001–100010
├── shell/                # CEF 集成层
│   ├── main.rs           # CefApp / 进程初始化 / 单实例
│   ├── flash.rs          # 命令行参数 + OnBeforePluginLoad
│   ├── tabs.rs           # TabManager：Browser 生命周期 + NSView 叠加
│   ├── api.rs            # 本地 HTTP API（tiny_http），供工作台页面 fetch
│   └── window.rs         # 主窗口、F11→toggleFullScreen、菜单
└── ui/                   # 工作台前端（布局/样式/交互，无 webview）
    ├── index.html
    ├── app.js
    └── style.css
```

**为什么用本地 HTTP API 而不是 CefQuery**：`cefQuery` 需要配 `CefMessageRouterBrowserSide`
和 renderer 侧 JS 绑定，样板代码多、调试困难；本地 127.0.0.1 端口 + `fetch` 是零 CEF
耦合的方案，前端可以用普通浏览器直接调试（直接在 Chrome 里打开 `ui/index.html` 调
后端也能跑）。CefQuery 作为备选保留。

---

## 4. CEF 关键实现点

### 4.1 强制放行 Flash（核心）

```rust
// CefApp::on_before_command_line_processing —— 与 Windows v0.2 参数一致
let args = [
    ("ppapi-flash-path",   "<bundle>/Contents/Resources/PepperFlashPlayer.plugin"),
    ("ppapi-flash-version", "32.0.0.465"),
    ("allow-outdated-plugins", "1"),
    ("run-all-flash-in-allow-listing", "1"),
    ("enable-features",  "AllowFlashInListing"),
    ("disable-features", "PreferHtmlOverPlugins,BlockSmallPlugins,PluginPlaceholder"),
];
```

```rust
// RequestContextHandler::on_before_plugin_load —— 决定性的一行
fn on_before_plugin_load(&mut self, _mime: &str, _url: &str, _main: bool,
                         _top: &str, _info: &WebPluginInfo,
                         policy: &mut PluginPolicy) -> bool {
    *policy = PluginPolicy::Allow;   // ← NW.js/Electron 没有这个接口
    true
}
```

没有 `AllowFlashInListing` + `PluginPolicy::Allow` 时，Chromium 87 会因“Flash 弃用”策略
显示“右键运行 Adobe Flash Player”占位符（Windows 上实测）。两者都要有。

### 4.2 多账号隔离（等价 Windows 的 RequestContext）

```rust
// 每个游戏标签一个 RequestContext，cache 目录独立 → cookie 隔离
let settings = RequestContextSettings {
    cache_path: data_dir.join(format!("tab{}", n)),
    ..
};
let ctx = RequestContext::new(&settings, Some(Box::new(FlashAllowHandler)));
let browser = BrowserHost::create_browser(&window_info, client, url, &browser_settings, None, Some(&ctx));
```

### 4.3 登录 + 二次跳转（比 Windows 更简单）

Windows 版是在 CEF 里 `GetSource` 解析 `ddtclientLogin` 页面。Rust 版直接在 core 层
把两步 HTTP 做完：

```
GET http://ddtgn-login.7road.net/Check7RoadLogin.ashx?…
  → <Result value="true" url="…/ddtclientLogin.ashx?…"/>
GET <ddtclientLogin URL>
  → <pre>http://s1000.ddt.7road.net/Default.aspx?…</pre>
  → 提取 URL，交给 CefBrowser 加载（此时 Flash 自动运行，无需任何点击）
```

### 4.4 标签与全屏

- 标签：`TabManager` 持有 `Vec<GameTab { nsview, browser }>`，切换时对 NSView 设
  `setHidden:`，工作台浏览器同理（游戏标签激活时隐藏）。
- F11：`NSWindow.toggleFullScreen:`；Esc 退出全屏。
- 关闭标签：`browser.close(true)` + 从父视图移除并释放 NSView。

### 4.5 主窗口

`NSWindow`（titled 或 borderless 自绘标题栏），内容视图 = 工作台 browser 的 NSView；
游戏 browser 的 NSView 同尺寸叠加在上层，切标签时隐藏/显示。窗口尺寸默认
972×602（与 Windows 版一致），可拖拽缩放。

---

## 5. 构建与打包

```bash
# 1) 取 CEF 87 mac x64 二进制
curl -LO https://cef-builds.spotifycdn.com/cef_binary_87.1.14+chromium-87.0.4280.141_macosx64.tar.bz2
export CEF_PATH=$(pwd)/cef_binary_87.1.14+chromium-87.0.4280.141_macosx64

# 2) 依赖
#    cef crate 版本必须与 CEF 二进制版本对应（87.x）。
#    若 crates.io 无精确 87 版本：用最接近版本 + cef-build 对 87 头文件重新生成绑定，实测通过即可。

# 3) 构建
cargo build --release

# 4) 组装 .app（helper 子进程必须改名）
#    Contents/MacOS/DDTDesktop
#    Contents/Frameworks/DDTDesktop Helper.app/Contents/MacOS/DDTDesktop Helper
#    Contents/Frameworks/Chromium Embedded Framework.framework/
#    Contents/Resources/{ui,PepperFlashPlayer.plugin}

# 5) 签名（自用 ad-hoc；分发用 Developer ID + notarytool 公证）
codesign --force --deep -s - DDTDesktop.app
```

**Flash 插件获取**：从 Chrome/Chromium 86–87 的 mac 安装包中提取
`PepperFlashPlayer.plugin`（`versions/*/Google Chrome Framework.framework/Versions/*/Libraries/PepperFlashPlayer.plugin`），
`defaults read …/Contents/Info CFBundleVersion` 确认版本号，与 `--ppapi-flash-version` 一致。
注意：Flash 已 EOL，仅限自用/内部使用，不可商业分发。

---

## 6. 风险清单

| 风险 | 等级 | 缓解 |
|------|------|------|
| `cef` crate 无精确 87 版本 | 中 | 用 86/87 邻版 + `cef-build` 对 87 头文件生成绑定；失败则退 **C++ `cefsimple` 改造**（CEF 87 官方样例，零兼容风险）或 Swift/ObjC++ 壳 + C++ 中间层 |
| Apple Silicon 仅能 Rosetta | 中 | CEF 87 无 arm64；Rosetta 2 目前随 macOS 提供，性能可接受；长期风险需接受（原生 arm64 只有放弃 Flash 或走 AIR 路线） |
| Flash mac 插件获取与合法性 | 中 | 从旧 Chrome 包提取，自用；记录来源与校验值 |
| macOS Gatekeeper/公证 | 低 | 自用 ad-hoc 签名 + 右键打开；分发需开发者账号 |
| NSView 叠加与 windowed browser 生命周期 | 低 | 严格在 CEF UI 线程回调里操作；关闭标签走 `DoClose` 流程 |
| 87 老旧 Chromium 的安全面 | 中 | 仅加载 7road 游戏域；禁用无关功能；不用于日常浏览 |

---

## 7. 工作量（有 mac 实机前提下）

| 里程碑 | 内容 | 估时 |
|--------|------|------|
| M1 | Rust core（协议/账号/区服）+ 单元测试（用 docs/protocol.md 的验证样本） | 0.5–1 天 |
| M2 | CEF 87 + cef crate 跑通 hello world；Flash 参数 + PluginPolicy 放行验证（加载本地 SWF 测试页） | 2–3 天 |
| M3 | 工作台 UI 移植（index.html → fetch 本地 API）+ TabManager + 多 context | 3–5 天 |
| M4 | 打包脚本（.app 组装、helper 改名、签名、DMG） | 1 天 |
| M5 | Intel Mac + Apple Silicon(Rosetta) 双环境 E2E（登录→游戏→多开→全屏） | 1–2 天 |
| 合计 | | **约 8–12 个工作日** |

前置条件：一台 macOS 实机（Intel 或 M 系均可，M 系需装 Rosetta）。

---

## 8. 结论

- **可行**，且与 Windows 版同源（CEF + 同一套 Flash 放行逻辑），不是另起炉灶。
- 唯一"硬"取舍：**CEF 87 只有 x64**，Apple Silicon 走 Rosetta；若原生 arm64 是硬需求，
  CEF 路线不可行，只能转向 AIR（自带 Flash runtime，官方支持 arm64，但需 AS3 重写壳、
  且受 crossdomain/SWF 直连可行性约束——正在并行验证）。
- Windows 交付保持现状（CefSharp 87，已端到端验证）；macOS 按本文档推进。

---

## 附：与 Windows 版共享的资产

| 资产 | Windows | macOS | 复用方式 |
|------|---------|-------|----------|
| 登录协议 | `Protocol.cs` | `core/protocol.rs` | 按 docs/protocol.md 的测试向量对齐 |
| 账号存储 | `Data/accounts.xml` | `accounts.json`（同一 schema） | 可互导 |
| 工作台 UI | WinForms 自绘 | `ui/index.html` | HTML 版 UI 已在 NW.js 版本完成，改造复用 |
| Flash 放行 | `PluginAllowContextHandler` | `RequestContextHandler` | 同一 CEF 接口，语言不同 |

---

## 附录：AIR 路线对比（已由独立验证任务实测）

### AIR 现状（2026-11 实测）

- 维护方已从 HARMAN 转 **Wipro**，SDK 站迁移至 `airsdk.wxlift.com`，最新 **51.5.1.1**。
- **macOS 原生 arm64**（universal binary，x86_64+arm64），min target 10.13 —— 这是相对 CEF 87 的最大优势。
- AIR 自带 AVM2（Flash 内核），**不存在浏览器插件许可墙**。
- **许可门槛**：点击式许可协议（非注册墙）；免费层仅个人/非商业且有 **Wipro/Adobe 启动水印**；商用需年费；§6.1 禁止"免安装"分发。

### 实测结论（纯 HTTP 已跑通，SDK 未装）

| 项 | 结果 |
|----|------|
| 登录链 | `Check7RoadLogin` → `ddtclientLogin` → `Default.aspx` 全通；**DNS 直连可用，无需 Host 头**（AS3 `URLRequest` 无法设 Host 头，正好不冲突） |
| SWF 参数 | `Loading.swf?user=..&key=..&config=config.xml`，**FlashVars 全空**，参数都在 query string → "需页面 JS 注入参数"的风险不成立 |
| crossdomain | `s1000` / `quest1000` / `ddts-cdnres.aiykj.com` 全部 `allow-access-from domain="*"` → 跨域无障碍 |
| 架构发现 | **`Loading.swf` 是版本更新器**（`VersionUpdateManager`/`LoaderSavingManager`），主游戏从 CDN 拉版本文件 |
| 最高风险 | 游戏页 JS 提供 `setFlashCall`/`openWin`/`closeWindow` 等 **ExternalInterface 桥**，AIR 无 HTML 宿主，充值/公告/右键菜单可能失能，需实测 |
| 次高风险 | 更新器缓存机制（`LoaderSavingManager`）依赖浏览器存储还是 SharedObject，决定 AIR 内更新流程能否走通 |
| 分发成本 | mac 必须签名+公证（Apple Developer $99/年 + mac 实机），且 §6.1 要求安装式 |

### 两条路线决策矩阵

| 维度 | CEF 87 + Rust | Harman AIR |
|------|---------------|------------|
| Flash 放行 | `PluginPolicy::Allow`（Windows 已 E2E 验证） | 自带 runtime，无此问题 |
| Mac 原生 arm64 | ❌ x64 + Rosetta | ✅ universal binary |
| 技术风险 | 低（与已验证的 Windows 同源，风险只在打包/NSView） | 中（ExternalInterface 桥、更新器、wmode=direct 渲染差异均未实测） |
| 开发量 | 8–12 天（UI/协议已有资产） | AS3 重写壳 + ExternalInterface shim，估 2–3 周起 |
| 许可 | CEF BSD；Flash 插件 EOL 自用 | 免费层水印；商用年费；禁止免安装 |
| 分发 | ad-hoc 自用即可 | 必须签名公证 + 安装器 |
| 已知验证 | Windows E2E 通过 | 网络链全通；SWF 渲染未验证（许可协议未接受） |

**建议**：Mac 首选 CEF 87（与 Windows 同源、风险最低、复用已有 UI/协议资产；接受 Rosetta）。

### 决策记录（2026-11-26）

- **AIR 路线已放弃**：原因是 Wipro 许可协议点击墙（§1.3 下载即接受、免费层带启动水印、
  §6.1 禁止免安装分发），不引入第三方许可约束。
- **macOS 路线确定：CEF 87 + Rust `cef` crate**（本文档正文方案）。
- 待办前置条件：一台 macOS 实机（Intel 或 M 系 + Rosetta 2）。
- 先行项：`core/`（协议/账号/区服，纯 Rust）不依赖 mac，可先在 Windows 上开发并跑测试。

