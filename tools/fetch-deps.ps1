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

    Write-Host "依赖就绪："
    Write-Host "  libs\managed       (编译引用)"
    Write-Host "  libs\runtime\x86   (CefSharp 运行时)"
    Write-Host "  libs\cef\x86       (CEF 87 二进制)"
}
finally {
    if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}
