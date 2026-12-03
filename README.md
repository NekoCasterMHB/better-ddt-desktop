# Better DDT Desktop

> 更好的弹弹堂登陆器 —— **多开免手切**
>
> 项目主页：https://github.com/NekoCasterMHB/better-ddt-desktop

用 C# + CefSharp 重写的第三方启动器，替代原版 Flash 客户端。内置多账号工作台与 Chrome 风格标签栏，最核心的一点是：**两个号同时在线打一场，轮到哪个号出手就自动切到它的标签，不用手动点。**

![工作台](docs/screenshots/workbench.png)

> 本项目为第三方非官方实现，与游戏运营方无关，不含任何游戏资源。

---

## 亮点

### 多开免手切（核心）

多开最烦的是"该我出手了但我还在另一个号的界面上"。这里做到了全自动：

- 游戏在每个号轮到自己出手时会把**浏览器页面标题**改成「轮到你出手了」，并逐字滚动（到你出手了 / 你出手了 / 出手了 / 手了 / 了）；
- 客户端监听 `document.title` 变化，命中动画的任意一帧即触发，**后台标签同样生效**；
- 触发后立刻切到该账号的标签，可选同时把客户端置顶（老板模式期间不置顶、不弹窗）；
- 一次出手只切一次：命中后置位，标题恢复成游戏名时才重新武装，不会来回跳。

相比截图识别的方案，标题信号**零截图、零延迟、零误判**，不占 CPU。

### 多账号管理

- 多渠道登录：7road / 7road 经典 / 4399 / 7k7k
- 账号卡片：双击直接登录、备注、在线状态、上次启动时间、「⋯」编辑 / 删除
- 卡片可标记备注，**标签页直接用备注当标题**（两个小号一眼分清）
- 登录请求在后台线程执行，不会卡界面

### 老板键

- 全局热键（默认 `F9`）：一键全部静音 + 隐藏窗口，再按恢复
- 隐藏期间回合自动切换照常工作，但**不会**把窗口弹出来

### 智能声音控制

- 多开自动静音：只让当前活跃的标签发声
- 切到工作台**不改变**静音状态，最后一个活跃的标签继续发声
- 每个标签独立的音量开关，非活跃标签不显示音量/刷新图标（避免一排小图标糊在一起）
- 自定义全局热键：上一个 / 下一个标签（默认 `F2` / `F3`），以及自定义老板键
- 截图热键（默认 `F4`），保存目录可在设置里指定

---

## 其他功能

| 分类 | 内容 |
|---|---|
| 窗口 | 两种尺寸：最小窗口（游戏 1:1，1000×600）/ 完整窗口（1600×900 背景图完整显示，不拉伸 Flash）；上次关闭时的尺寸会被记住；空白标题栏可拖动窗口，右下角可缩放 |
| 标签栏 | Chrome 风格；标签右键无菜单但顶部内嵌 音量 / 刷新 / 关闭；**拖动标签换位**（跟手 + 平滑动画）；非活跃标签自动精简图标 |
| 交互 | 刷新 / 关闭标签 / 关窗口都走自定义确认框（拦截了游戏原生 `onbeforeunload` 弹窗） |
| 启动 | 标签打开时用深色遮罩盖住中间的裸 URL 文本页，等游戏页真正加载完才揭开 |
| 设置 | 基础 / 战斗 / 快捷键 / 关于四类；所有变更即时保存生效 |
| 工具箱 | 标题栏工具箱：**多开助手**（每账号 自动准备/开始、回合动作、倍速）、**屏距计算**（风力/高差/打法表、点击行代打）、**力度帮打**（按客户端蓄力速度自动按住空格）、**备忘录**；右侧工具有 tab，关闭 × 在 tab 上 |
| 打法公式 | 按《弹经》实测量表计算 20/30/40/50/55/60/65/70/75 度与高抛/半抛/小抛/4倍抛/反高抛；高差走源码结构弹道模型（`tools/sim` 里有可视化模拟器与校验程序） |
| 备忘录 | 挂在窗口右侧外侧的窄栏，窗口游戏区宽度不变；默认只读，点「编辑」才可写，内容自动保存；与其它工具同开时用 tab 切换 |
| 调试 | 页面标题全量日志、回合切换日志、热键注册日志（都在 `Data/`） |

![标签栏](docs/screenshots/tabs.png)

---

## 快速开始

### 直接使用

**下载**

| 版本 | 地址 |
|---|---|
| 单文件版（永远指向最新版） | https://ddt-update.orange-trees.com/latest |
| 便携包 / 历史版本 | https://github.com/NekoCasterMHB/better-ddt-desktop/releases |

> `/latest` 是固定链接，不会随版本号变化；单文件版与便携包都已内置 Flash 26 和 VC++ 运行库。

**单文件版（推荐）**

1. 打开上面的固定直链（或 Release 页附件）下载 `BetterDDTDesktop.exe`，放到任意可写目录，双击即可；
2. 首次启动会把 CEF 运行库释放到 `%LOCALAPPDATA%\BetterDDTDesktop\runtime\current\`（升级版本会原地覆盖），之后启动约 1 秒；
3. 账号、设置、备忘录存在 `%APPDATA%\BetterDDTDesktop\Data\`，缓存存在 `%LOCALAPPDATA%\BetterDDTDesktop\cefcache\`；
4. 想彻底卸载：删掉这一个 exe + 上述两个目录即可，不写注册表。

单文件版**开箱即用**：构建脚本默认内嵌 32 位 PPAPI Flash 26.0.0.151 与 VC++ 2015-2022 x86 运行库，
首次启动释放到 `%LOCALAPPDATA%\BetterDDTDesktop\runtime\current\`，无需另装任何东西。

**便携包版**

1. 下载 `BetterDDTDesktop-*-portable.zip` 并解压（已内置 Flash 与 VC++ 运行库）；
2. 运行 `DDTDesktop.exe`。便携包的所有数据都在 exe 同目录（`Data/`、`cefcache/`）。

### 依赖

| 依赖 | 说明 |
|---|---|
| .NET Framework 4.8 | 唯一需要系统自带的运行环境（Windows 10 1903+ / Windows 11 自带） |
| VC++ 2015-2022 运行库（x86） | 发行包已以应用本地部署方式内置（`msvcp140.dll` / `vcruntime140.dll`），无需安装 |
| CefSharp 87（x86） | 最后一个支持 Flash 的 Chromium（87）。`libs/managed/*.dll` + `libs/cef/x86/*` |
| PPAPI Flash 26 | `flash/pepflashplayer.dll`（32 位，26.0.0.151）。发行包已内置 |

> 为什么锁死 CEF 87：Chromium 88 起移除了 PPAPI Flash 支持，而 NW.js / Electron 无法强制放行 Flash 插件；只有 CEF 提供 `OnBeforePluginLoad → PluginPolicy.Allow`，能做到进游戏零提示。

### 从源码构建

不需要 Visual Studio，只用 .NET Framework 自带的 `csc.exe` + 两个脚本：

```powershell
# 1) 拉取依赖（CefSharp 87.1.132 + CEF 87 + VC++ x86 运行库；下载到 libs\，除 Flash 外不进仓库）
powershell -ExecutionPolicy Bypass -File tools\fetch-deps.ps1

# 2) 编译内嵌的加速模块（需要 Python：pip install ziglang）
python -m ziglang cc -target x86-windows-gnu -shared -O2 -o dist\build\speedhook32.dll src\native\speedhook.c

# 3) 编译客户端（在仓库根目录执行；build\sources.rsp 是相对路径的响应文件）
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe `
  -nologo -target:winexe -platform:x86 `
  -out:dist\build\DDTDesktop.exe "@build\sources.rsp"

# 4) 组装免安装便携包 → dist\release\BetterDDTDesktop-v<版本>-portable.zip
powershell -ExecutionPolicy Bypass -File tools\package-portable.ps1
```

新增源文件时，往 `build/sources.rsp` 里加一行即可（路径用反斜杠）。便携包内容为：`DDTDesktop.exe` + CefSharp 运行时 + CEF 87 二进制 + `flash/pepflashplayer.dll` + VC++ 运行库 + 使用说明，解压即玩。

> Flash 随仓库分发（`libs\flash\pepflashplayer.dll` 已入库），CI 不再依赖 Secret；`fetch-deps.ps1` 检测到文件已存在时不会重复下载。

### 单文件构建

```powershell
# 产物: dist\release\BetterDDTDesktop.exe（约 85 MB，内嵌 CEF/CefSharp 运行库）
powershell -ExecutionPolicy Bypass -File tools\build-single-exe.ps1
```

- 默认会把 `libs\flash\pepflashplayer.dll` 和 VC++ 运行库一起内嵌，单文件开箱即用；
- 加 `-NoFlash` 时只内嵌 CEF 运行库，Flash 需自行放到 `runtime\current\flash\`；
- 运行库固定释放到 `%LOCALAPPDATA%\BetterDDTDesktop\runtime\current`，版本升级时原地覆盖，不再残留旧版本目录。

### 自动发布（GitHub Actions）

`.github/workflows/release.yml` 已配置好，推 tag 即自动出包：

```bash
git tag v0.8.0
git push origin v0.8.0
```

流程：Windows runner 上 `fetch-deps.ps1` 装依赖 → zig 编译 `speedhook32.dll` → csc 编译 exe → `package-portable.ps1` 打 zip → `build-single-exe.ps1` 出单文件版 → 两个产物一起挂到 GitHub Release，同时在 Actions 里留一份 artifact。也可以在 Actions 页面手动触发（`workflow_dispatch`），手动运行只上传 artifact、不建 Release。

Release 说明里固定写永久下载直链：`https://ddt-update.orange-trees.com/latest`（由 `update-worker` 提供，始终指向 R2 中的最新版）。

> 版本号只改 `src/DDTDesktop/AppInfo.cs` 里的 `Version`，zip 文件名会自动跟随；tag 名建议与之一致。

```
src/DDTDesktop/    客户端源码（约 25 个文件）
  Program.cs       主窗体、窗口尺寸、热键、标签管理与右侧工具栏
  GamePanel.cs     CEF 宿主、Flash 放行、标题信号 → 回合判定、静音
  TabBar.cs        自绘标签栏、拖动换位动画、窗口按钮、工具箱菜单
  LoginPanel.cs    工作台（账号卡片 / 登录）
  MemoPanel.cs     右侧备忘录侧栏（含副本打法默认内容）
  AutoPassPanel.cs 自动过回合面板（按账号开关）
  RightTabs.cs     右侧多工具选项卡
  Settings*.cs     设置模型与设置对话框
  Protocol.cs      各渠道登录协议
build/sources.rsp  csc 响应文件（相对仓库根目录）
tools/             依赖拉取 / 便携包打包 / 图标提取
.github/workflows/ release.yml：推 tag 自动构建免安装包
docs/              协议与 Mac 移植笔记
```

---

## 工作原理（简述）

- **登录**：走各渠道的网页登录协议拿到带 `user/key` 的 `Default.aspx` 地址，再交给 CEF 加载；
- **Flash 放行**：`OnBeforePluginLoad` 返回 `PluginPolicy.Allow`，配合 `ppapi-flash-path`、`allow-outdated-plugins`、`run-all-flash-in-allow-listing` 等参数，实现零提示进入游戏；
- **回合判定**：监听页面标题，命中「轮到你出手了」滚动动画即触发（不依赖抓包，也不依赖截图）；
- **老板键 / 静音**：`RegisterHotKey` + CEF 的 `SetAudioMuted`，多开时按"最后一个活跃标签"计算静音集合。

---

## 免责声明

本项目为第三方非官方客户端，与游戏运营方无任何关联，不含任何游戏资源文件。仅供学习与个人使用，使用第三方客户端存在账号风险，请自行评估。若相关权利方有异议，请提交 issue，我会及时处理。

## 许可

本项目以 [MIT](LICENSE) 许可发布。CefSharp（BSD）、CEF（BSD）遵循其原始许可；Flash 版权归属 Adobe，发行包内置仅用于运行游戏页面。
