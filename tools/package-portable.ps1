# 组装免安装便携包：dist\release\BetterDDTDesktop-v<版本>-portable.zip
# 内容 = 编译产物 + CefSharp 运行时 + CEF 87 二进制（不含 Flash，见包内说明）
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

# 4) Flash 目录占位（Adobe 版权，不随包分发）
$flashDir = Join-Path $stage "flash"
New-Item -ItemType Directory -Force -Path $flashDir | Out-Null
Set-Content -Path (Join-Path $flashDir "放这里.txt") -Encoding UTF8 -Value @"
把 32 位 PPAPI Flash 插件重命名为 pepflashplayer.dll，放到本目录：

  flash\pepflashplayer.dll

版本要求：26.0.0.151（PPAPI，32 位）。版权归属 Adobe，故不随本包分发。
没有这个文件时游戏页会黑屏 / 提示缺少 Flash。
"@

# 5) 使用说明 + 许可
$readme = @"
$name
====================

免安装版：解压到任意目录（不要放在 C:\Program Files 这类需要管理员权限的路径），
双击 DDTDesktop.exe 即可运行。首次启动会在同目录生成 Data\（账号配置）和 cefcache\（缓存）。

启用游戏前必做
  1) 获取 32 位 PPAPI Flash 26.0.0.151，重命名为 pepflashplayer.dll，放到 flash\ 目录
  2) 需要 .NET Framework 4.8（Windows 10/11 自带）
  3) 需要 Microsoft Visual C++ 2015-2022 Redistributable (x86)
     https://aka.ms/vs/17/release/vc_redist.x86.exe

说明
  · 本软件为第三方非官方客户端，与游戏运营方无关，不含任何游戏资源。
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
