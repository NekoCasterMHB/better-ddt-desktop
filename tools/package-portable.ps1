# 组装免安装便携包：dist\release\BetterDDTDesktop-v<版本>-portable.zip
# 内容 = 编译产物 + CefSharp 运行时 + CEF 87 二进制 + PPAPI Flash 26 + VC++ 运行库（开箱即用）
# 用法: powershell -ExecutionPolicy Bypass -File tools\package-portable.ps1
param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
)

$ErrorActionPreference = "Stop"

function Assert-Path([string]$p, [string]$hint) {
    if (-not (Test-Path $p)) { throw "缺少 $p（$hint）" }
}

$exe = Join-Path $Root "dist\build\DDTDesktop.exe"
Assert-Path $exe "先编译客户端"

$managed = Join-Path $Root "libs\managed"
$runtime = Join-Path $Root "libs\runtime\x86"
$cef     = Join-Path $Root "libs\cef\x86"
Assert-Path $managed "先运行 tools\fetch-deps.ps1"
Assert-Path $runtime "先运行 tools\fetch-deps.ps1"
Assert-Path $cef     "先运行 tools\fetch-deps.ps1"
# 应用本地 VC++ 运行库（随包附带，干净系统免安装）
Assert-Path (Join-Path $runtime "msvcp140.dll")    "运行库缺少 msvcp140.dll，先重新运行 tools\fetch-deps.ps1"
Assert-Path (Join-Path $runtime "vcruntime140.dll") "运行库缺少 vcruntime140.dll，先重新运行 tools\fetch-deps.ps1"

# 版本号直接从源码读，避免两处不一致
$appInfo = Get-Content (Join-Path $Root "src\DDTDesktop\AppInfo.cs") -Raw
if ($appInfo -notmatch 'Version\s*=\s*"([^"]+)"') { throw "AppInfo.cs 里读不到 Version" }
$ver = $Matches[1]

$name  = "BetterDDTDesktop-v$ver-portable"
$stage = Join-Path $Root "dist\release\$name"
$zip   = Join-Path $Root "dist\release\$name.zip"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
if (Test-Path $zip)   { Remove-Item $zip -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null

# 1) 主程序
Copy-Item $exe $stage

# 2) CefSharp 托管 + 运行时（必须与 exe 同目录）
Copy-Item (Join-Path $managed "*") $stage -Force
Copy-Item (Join-Path $runtime "*") $stage -Force

# 3) CEF 本体
Copy-Item (Join-Path $cef "*") $stage -Recurse -Force

# 4) Flash（32 位 PPAPI 26.0.0.151）：随包分发，进游戏零提示
$flash = Join-Path $Root "libs\flash\pepflashplayer.dll"
Assert-Path $flash "需要 libs\flash\pepflashplayer.dll（可设置 DDT_FLASH_URL 后运行 tools\fetch-deps.ps1 下载）"
$flashFileVer = (Get-Item $flash).VersionInfo.FileVersion
if (($flashFileVer -replace '[^\d]', '') -ne "2600151") {
    Write-Warning "Flash 版本是 $flashFileVer，期望 26.0.0.151"
}
$flashDir = Join-Path $stage "flash"
New-Item -ItemType Directory -Force -Path $flashDir | Out-Null
Copy-Item $flash $flashDir -Force

# 4.1) 可选：随包附带微软 VC++ 安装器，供运行库检测兜底时静默修复
$redist = Join-Path $Root "libs\vcredist\vc_redist.x86.exe"
if (Test-Path $redist) { Copy-Item $redist $stage -Force }

# 5) 使用说明 + 许可
$readme = @"
$name
====================

免安装版：解压到任意目录（不要放在 C:\Program Files 这类需要管理员权限的路径），
双击 DDTDesktop.exe 即可运行。首次启动会在同目录生成 Data\（账号配置）和 cefcache\（缓存）。

开箱即用
  · 已内置 32 位 PPAPI Flash 26.0.0.151（flash\pepflashplayer.dll）
  · 已内置 VC++ 2015-2022 x86 运行库（应用本地部署，无需另外安装）
  · 需要 .NET Framework 4.8（Windows 10 1903+ / Windows 11 自带）
  · 最新版固定下载直链：https://ddt-update.orange-trees.com/latest

说明
  · 本软件为第三方非官方客户端，与游戏运营方无关，不含任何游戏资源。
  · Flash 版权归属 Adobe，随本包仅用于运行游戏页面。
  · 账号信息保存在 Data\ 目录，请勿把整个目录连同 Data\ 一起分享给别人。
  · 卸载：直接删除整个文件夹（不含系统任何安装痕迹）。

许可：MIT，详见 LICENSE。
"@
[System.IO.File]::WriteAllText((Join-Path $stage "使用说明.txt"), $readme, (New-Object System.Text.UTF8Encoding($true)))
Copy-Item (Join-Path $Root "LICENSE") $stage -Force

# 6) 打包
Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zip -CompressionLevel Optimal

$sizeMB = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "便携包就绪: $zip ($sizeMB MB)"
Write-Host "目录预览: $stage"
