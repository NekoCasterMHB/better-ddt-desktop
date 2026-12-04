# 打包成单文件 exe：CEF/CefSharp/Flash/VC++ 运行库全部内嵌，首次启动释放到 %LOCALAPPDATA%
# 用法: powershell -ExecutionPolicy Bypass -File tools\build-single-exe.ps1 [-NoFlash] [-OutName 文件名] [-OutDir 目录]
#   -OutDir 为空时输出到 dist\release；正在运行的旧 exe 会锁住同名文件，
#   发版脚本用 -OutDir 输出到临时目录再改名，避免锁文件。
param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path,
    [switch]$NoFlash,
    [string]$OutName = "BetterDDTDesktop.exe",
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"
Push-Location $Root
try {
    $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $distBuild = Join-Path $Root "dist\build"
    $distRelease = Join-Path $Root "dist\release"
    New-Item -ItemType Directory -Force -Path $distBuild, $distRelease | Out-Null

    # 1) 依赖（CefSharp 87 + CEF 87）
    if (-not (Test-Path (Join-Path $Root "libs\cef\x86\libcef.dll"))) {
        Write-Host "缺少依赖，先拉取…"
        & (Join-Path $Root "tools\fetch-deps.ps1")
    }

    # 2) 内嵌的加速模块
    $hook = Join-Path $distBuild "speedhook32.dll"
    if (-not (Test-Path $hook)) {
        Write-Host "编译 speedhook32.dll …"
        python -m ziglang cc -target x86-windows-gnu -shared -O2 -o $hook (Join-Path $Root "src\native\speedhook.c")
    }

    # 3) 组装运行库 zip
    $stage = Join-Path $distBuild "runtime-stage"
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $stage | Out-Null
    Copy-Item (Join-Path $Root "libs\cef\x86\*") $stage -Recurse -Force
    Copy-Item (Join-Path $Root "libs\runtime\x86\*") $stage -Force
    Copy-Item (Join-Path $Root "libs\managed\*") $stage -Force
    if (-not $NoFlash) {
        $flashSrc = Join-Path $Root "libs\flash\pepflashplayer.dll"
        if (-not (Test-Path $flashSrc)) { throw "缺少 libs\flash\pepflashplayer.dll（不想内嵌 Flash 就用 -NoFlash）" }
        $flashDst = Join-Path $stage "flash"
        New-Item -ItemType Directory -Force -Path $flashDst | Out-Null
        Copy-Item $flashSrc $flashDst -Force
    }

    $zip = Join-Path $distBuild "runtime.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
    Remove-Item $stage -Recurse -Force
    $zipMB = [math]::Round((Get-Item $zip).Length / 1MB, 1)
    Write-Host "运行库已压缩: $zipMB MB"

    # 4) 编译单文件 exe（sources.rsp 里是相对路径，必须在本目录执行）
    #    文件名决定程序集名：固定用 BetterDDTDesktop.exe，发版时再复制成带版本号的文件。
    if (-not $OutDir) { $OutDir = $distRelease }
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    $out = Join-Path $OutDir $OutName
    if (Test-Path $out) { Remove-Item $out -Force }
    & $csc -nologo -target:winexe -platform:x86 -out:$out "-resource:$zip,runtime.zip" "@build\sources.rsp"
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $out)) { throw "csc 编译失败" }

    $exeMB = [math]::Round((Get-Item $out).Length / 1MB, 1)
    Write-Host ""
    Write-Host "单文件已生成: $out ($exeMB MB)"
    if ($NoFlash) { Write-Host "（未内嵌 Flash，需要手动放到 %LOCALAPPDATA%\BetterDDTDesktop\runtime\current\flash\）" }
}
finally {
    Pop-Location
}
