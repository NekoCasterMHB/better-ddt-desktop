# 拉取构建依赖：CefSharp 87.1.132 (x86) 托管 DLL + CEF 87 运行时
# 依赖不进仓库（体积大、含第三方二进制），本地和 CI 都跑这一个脚本。
# 用法: powershell -ExecutionPolicy Bypass -File tools\fetch-deps.ps1
param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
)

$ErrorActionPreference = "Stop"

# 版本钉死：CefSharp 87.1.132 = 最后一个带 PPAPI Flash 支持的正式版
$packages = @(
    @{ Id = "cefsharp.common";  Version = "87.1.132" },
    @{ Id = "cefsharp.winforms"; Version = "87.1.132" },
    @{ Id = "cef.redist.x86";   Version = "87.1.13"  }
)

$tmp = Join-Path ([System.IO.Path]::GetTempPath()) ("ddt-deps-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tmp | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem

try {
    foreach ($p in $packages) {
        $nupkg = Join-Path $tmp ("{0}.{1}.nupkg" -f $p.Id, $p.Version)
        $dir = Join-Path $tmp $p.Id
        $url = "https://api.nuget.org/v3-flatcontainer/{0}/{1}/{0}.{1}.nupkg" -f $p.Id, $p.Version
        Write-Host "下载 $($p.Id) $($p.Version)"
        Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $nupkg
        [System.IO.Compression.ZipFile]::ExtractToDirectory($nupkg, $dir)
    }

    $common   = Join-Path $tmp "cefsharp.common"
    $winforms = Join-Path $tmp "cefsharp.winforms"
    $redist   = Join-Path $tmp "cef.redist.x86"

    $managed = Join-Path $Root "libs\managed"
    $runtime = Join-Path $Root "libs\runtime\x86"
    $cef     = Join-Path $Root "libs\cef\x86"
    New-Item -ItemType Directory -Force -Path $managed, $runtime, $cef | Out-Null

    # 编译期引用
    Copy-Item (Join-Path $common   "lib\net452\CefSharp.dll")         $managed -Force
    Copy-Item (Join-Path $common   "lib\net452\CefSharp.Core.dll")    $managed -Force
    Copy-Item (Join-Path $winforms "lib\net452\CefSharp.WinForms.dll") $managed -Force

    # 运行期：CefSharp 87 把原生包装拆到了 CefSharp/x86
    Copy-Item (Join-Path $common "CefSharp\x86\CefSharp.Core.Runtime.dll")         $runtime -Force
    Copy-Item (Join-Path $common "CefSharp\x86\CefSharp.BrowserSubprocess.Core.dll") $runtime -Force
    Copy-Item (Join-Path $common "CefSharp\x86\CefSharp.BrowserSubprocess.exe")    $runtime -Force

    # CEF 本体（libcef.dll / *.pak / locales / swiftshader …）
    Copy-Item (Join-Path $redist "CEF\*") $cef -Recurse -Force

    # VC++ 2015-2022 x86 运行库：应用本地部署，发行包免安装
    # 优先用 Visual Studio 的 Redist 目录；没装 VS 时退回系统 SysWOW64（版本更新、向前兼容）
    $crtCandidates = @()
    $vswhere = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
    if (Test-Path $vswhere) {
        foreach ($i in @(& $vswhere -products * -property installationPath 2>$null)) {
            if ($i) { $crtCandidates += Get-ChildItem (Join-Path $i "VC\Redist\MSVC") -Directory -ErrorAction SilentlyContinue }
        }
    }
    $crtCandidates += Get-ChildItem "C:\Program Files\Microsoft Visual Studio\2022\*\VC\Redist\MSVC" -Directory -ErrorAction SilentlyContinue
    $crtCandidates += Get-ChildItem "C:\Program Files (x86)\Microsoft Visual Studio\2019\*\VC\Redist\MSVC" -Directory -ErrorAction SilentlyContinue
    $crtCandidates += Get-ChildItem "C:\Program Files (x86)\Microsoft Visual Studio\2017\*\VC\Redist\MSVC" -Directory -ErrorAction SilentlyContinue

    $crtDir = $null
    foreach ($c in ($crtCandidates | Sort-Object Name -Descending)) {
        $d = Get-ChildItem (Join-Path $c.FullName "x86\Microsoft.VC*.CRT") -Directory -ErrorAction SilentlyContinue |
             Select-Object -First 1
        if ($d) { $crtDir = $d; break }
    }
    if (-not $crtDir) {
        $sys = Join-Path $env:WINDIR "SysWOW64"
        if (Test-Path (Join-Path $sys "msvcp140.dll")) { $crtDir = Get-Item $sys }
    }
    if (-not $crtDir) { throw "找不到 VC++ x86 运行库（msvcp140.dll / vcruntime140.dll）" }

    foreach ($f in @("msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll")) {
        $src = Join-Path $crtDir.FullName $f
        if (Test-Path $src) { Copy-Item $src $runtime -Force }
    }

    # Flash（32 位 PPAPI 26.0.0.151）：仓库不含；本地放 libs\flash\，CI 可用 DDT_FLASH_URL 下载
    $flashDir = Join-Path $Root "libs\flash"
    $flash = Join-Path $flashDir "pepflashplayer.dll"
    if (-not (Test-Path $flash) -and $env:DDT_FLASH_URL) {
        New-Item -ItemType Directory -Force -Path $flashDir | Out-Null
        Write-Host "下载 Flash（DDT_FLASH_URL）"
        Invoke-WebRequest -UseBasicParsing -Uri $env:DDT_FLASH_URL -OutFile $flash
    }
    if (Test-Path $flash) {
        $fv = (Get-Item $flash).VersionInfo.FileVersion
        if (($fv -replace '[^\d]', '') -ne "2600151") { Write-Warning "Flash 版本 $fv，期望 26.0.0.151" }
    }
    else {
        Write-Warning "缺少 libs\flash\pepflashplayer.dll：便携包将打包失败；设置 DDT_FLASH_URL 可自动下载"
    }

    Write-Host "依赖就绪："
    Write-Host "  libs\managed       (编译引用)"
    Write-Host "  libs\runtime\x86   (CefSharp 运行时 + VC++ 运行库)"
    Write-Host "  libs\cef\x86       (CEF 87 二进制)"
    if (Test-Path $flash) { Write-Host "  libs\flash         (PPAPI Flash 26)" }
}
finally {
    if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}
