# Better DDT Desktop 一键发版
#   编译 → 便携包 → 单文件 exe（桌面）→ 提交 main + 打 tag（CI 出 Release）→ 上传更新服务 → 校验
#
# 用法（在仓库根目录或任意目录）：
#   powershell -ExecutionPolicy Bypass -File tools\release.ps1 -Notes "本次更新说明"
#   powershell ... tools\release.ps1 -Version 0.11.34 -Notes "..."
#     可选：-DryRun（只构建不提交/不发版）、-NoWait（不等 CI，直接用本地产物建 Release）、
#           -IncludeWorker（连同 update-worker 一起提交）、-SkipDesktop（不复制到桌面）、-WaitMinutes 20
#
# 约定：
#   · 默认流程：push tag 后等 CI 构建并发布 Release（附件由 CI 产出），脚本再上传更新服务、更新桌面。
#     **不要**在 tag 刚推上去时本地 gh release create：草稿 + 大文件上传失败会把 CI 刚发布的 Release 删掉。
#   · 版本号只改 src\DDTDesktop\AppInfo.cs；打包脚本、Worker、更新检测都从这里取。
#   · 提交时逐个路径 add（src / build / docs / tools / README ...），默认不包含 update-worker 与 tools\tmp。
#   · 单文件 exe 固定以 BetterDDTDesktop.exe 编译（程序集名稳定），再复制成带版本号的文件。
#   · 正在运行的旧 exe 会锁住 dist\release\BetterDDTDesktop.exe，所以构建输出到临时目录。

param(
    [string]$Version = "",
    [string]$Notes = "",
    [string]$NotesFile = "",
    [switch]$DryRun,
    [switch]$NoWait,
    [switch]$IncludeWorker,
    [switch]$SkipDesktop,
    [switch]$SkipHashCheck,
    [switch]$Resume,
    [int]$WaitMinutes = 20
)

$ErrorActionPreference = "Stop"
$Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Set-Location $Root

$UpdateHost = "https://ddt-update.orange-trees.com"
$AppInfoPath = Join-Path $Root "src\DDTDesktop\AppInfo.cs"

function Step([string]$text) { Write-Host ""; Write-Host "==> $text" -ForegroundColor Cyan }
function Info([string]$text) { Write-Host "    $text" }
function Fail([string]$text) { throw $text }

Push-Location $Root
try {
    # ---------- 0) 环境检查 ----------
    Step "环境检查"
    $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (-not (Test-Path $csc)) { Fail "找不到 csc.exe：$csc" }
    foreach ($cmd in @("git", "gh", "curl.exe")) {
        if (-not (Get-Command $cmd -ErrorAction SilentlyContinue)) { Fail "缺少命令：$cmd" }
    }
    if (-not $DryRun) {
        & gh auth status 2>&1 | Out-Null
        if ($LASTEXITCODE -ne 0) { Fail "gh 未登录：先执行 gh auth login" }
    }
    $tokenPath = Join-Path $Root "update-worker\upload_token.txt"
    if (-not $DryRun -and -not (Test-Path $tokenPath)) { Fail "缺少 update-worker\upload_token.txt（Worker 上传 token）" }

    # ---------- 1) 版本号 ----------
    Step "版本号"
    $appInfo = [IO.File]::ReadAllText($AppInfoPath)
    if ($Version) {
        if ($Version -notmatch '^\d+\.\d+\.\d+$') { Fail "版本号格式应为 x.y.z：$Version" }
        $appInfo = [regex]::Replace($appInfo,
            '(public const string Version\s*=\s*")[^"]+(")',
            ('${1}' + $Version + '${2}'))
        [IO.File]::WriteAllText($AppInfoPath, $appInfo, (New-Object System.Text.UTF8Encoding($true)))
        Info "已写入 AppInfo.cs：$Version"
    }
    $m = [regex]::Match($appInfo, 'public const string Version\s*=\s*"([^"]+)"')
    if (-not $m.Success) { Fail "AppInfo.cs 里读不到 Version" }
    $ver = $m.Groups[1].Value
    Info "发版版本：v$ver"

    if ($NotesFile) {
        if (-not (Test-Path $NotesFile)) { Fail "找不到说明文件：$NotesFile" }
        $Notes = [IO.File]::ReadAllText((Resolve-Path $NotesFile).Path, [Text.Encoding]::UTF8)
    }
    if ($Notes -notmatch '\S') { $Notes = "常规更新与修复" }
    $short = ($Notes -split "`r?`n")[0].Trim()
    if ($short.Length -gt 100) { $short = $short.Substring(0, 100) + "…" }

    $branch = (& git rev-parse --abbrev-ref HEAD).Trim()
    if (-not $DryRun -and $branch -ne "main") { Fail "当前分支是 $branch，请在 main 上发版" }
    $tagExists = @(& git tag -l "v$ver").Count -gt 0
    $remoteTag = @(& git ls-remote --tags origin "refs/tags/v$ver").Count -gt 0
    if (-not $DryRun -and -not $Resume -and ($tagExists -or $remoteTag)) { Fail "tag v$ver 已存在（本地=$tagExists 远端=$remoteTag）；要接着上次失败的步骤跑，加 -Resume" }

    # ---------- 2) 构建 ----------
    Step "编译客户端"
    $buildExe = Join-Path $Root "dist\build\DDTDesktop.exe"
    & $csc -nologo -target:winexe -platform:x86 -out:$buildExe "@build\sources.rsp"
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $buildExe)) { Fail "csc 编译失败" }
    Info "dist\build\DDTDesktop.exe"

    Step "组装便携包"
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $Root "tools\package-portable.ps1")
    if ($LASTEXITCODE -ne 0) { Fail "package-portable.ps1 失败" }
    $zip = Join-Path $Root "dist\release\BetterDDTDesktop-v$ver-portable.zip"
    if (-not (Test-Path $zip)) { Fail "没有生成便携包：$zip" }
    Info $zip

    Step "构建单文件 exe"
    $tempOut = Join-Path $env:TEMP ("ddt-release-" + [guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Force -Path $tempOut | Out-Null
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $Root "tools\build-single-exe.ps1") -OutDir $tempOut
    if ($LASTEXITCODE -ne 0) { Fail "build-single-exe.ps1 失败" }
    $builtExe = Join-Path $tempOut "BetterDDTDesktop.exe"
    if (-not (Test-Path $builtExe)) { Fail "没有生成单文件 exe" }
    $exe = Join-Path $Root "dist\release\BetterDDTDesktop-v$ver.exe"
    Copy-Item -LiteralPath $builtExe -Destination $exe -Force
    Remove-Item -LiteralPath $tempOut -Recurse -Force -ErrorAction SilentlyContinue
    Info $exe

    $exeHash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    $zipHash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash
    $exeLen = (Get-Item -LiteralPath $exe).Length
    Info ("exe  {0:N1} MB  SHA256 {1}" -f ($exeLen / 1MB), $exeHash)
    Info ("zip  {0:N1} MB  SHA256 {1}" -f ((Get-Item $zip).Length / 1MB), $zipHash)
    if ($exeLen -gt 100MB) { Write-Warning "单文件 exe 超过 100MB，Worker /upload 可能被 Cloudflare 拒绝" }

    if ($DryRun) {
        Write-Host ""
        Write-Host "DryRun：构建完成，未提交、未发版。" -ForegroundColor Yellow
        return
    }

    # ---------- 3) 提交 + 打 tag ----------
    Step "提交源码"
    $paths = @(
        "src",
        "build/sources.rsp",
        "docs",
        ".github",
        "tools/package-portable.ps1",
        "tools/build-single-exe.ps1",
        "tools/release.ps1",
        "README.md",
        "assets",
        "LICENSE"
    )
    if ($IncludeWorker) { $paths += "update-worker/src/index.js" }
    & git add -A -- $paths
    if ($LASTEXITCODE -ne 0) { Fail "git add 失败" }
    $staged = @(& git diff --cached --name-only).Count -gt 0
    if (-not $staged -and -not $Resume) { Fail "没有可提交的改动（版本号和构建脚本都没变？）" }
    $left = @(& git status --porcelain | Where-Object { $_ -notmatch 'tools/tmp' })
    if ($left.Count -gt 0) {
        Write-Host "    以下改动不纳入本次提交：" -ForegroundColor Yellow
        $left | ForEach-Object { Write-Host "      $_" -ForegroundColor Yellow }
    }

    if ($staged) {
        # 提交说明写文件再 -F：Windows PowerShell 把中文参数传给原生 exe 时可能变成 ANSI/乱码
        $msgFile = Join-Path $env:TEMP "ddt-commit-msg-$ver.txt"
        [IO.File]::WriteAllText($msgFile, "v$ver：$short", (New-Object System.Text.UTF8Encoding($false)))
        & git commit -F $msgFile
        if ($LASTEXITCODE -ne 0) { Fail "git commit 失败" }
    }
    else { Info "没有新改动，跳过提交" }
    & git push origin HEAD:main
    if ($LASTEXITCODE -ne 0) { Fail "git push main 失败" }
    Info "main 已推送"

    if ($tagExists -or $remoteTag) {
        Info "tag v$ver 已存在，跳过创建"   # -Resume 断点续跑
    }
    else {
        $tagMsgFile = Join-Path $env:TEMP "ddt-tag-msg-$ver.txt"
        [IO.File]::WriteAllText($tagMsgFile, "v$ver：$short", (New-Object System.Text.UTF8Encoding($false)))
        & git tag -a "v$ver" -F $tagMsgFile
        if ($LASTEXITCODE -ne 0) { Fail "git tag 失败" }
        & git push origin "refs/tags/v$ver"
        if ($LASTEXITCODE -ne 0) { Fail "git push tag 失败" }
        Info "tag v$ver 已推送（CI 会同时构建便携包 + 单文件 exe）"
    }

    # ---------- 4) GitHub Release ----------
    # 默认**等 CI** 创建（tag 触发 release.yml，约 3~8 分钟）。不要在 tag 刚推上去就本地
    # `gh release create` 抢跑：gh 先建草稿、大文件上传很慢；CI 同时把同一个 release 发布后，
    # 本地 gh 上传失败会清理自己的草稿，把 CI 刚发布的 Release 一起删掉（v0.11.34/35 踩过）。
    # -NoWait 才走本地创建（CI 不可用/失败时的兜底）。
    Step "准备 Release 正文"
    $body = @"
## v$ver

$Notes

## 下载（开箱即用）

- 单文件版：本页附件 ``BetterDDTDesktop-v$ver.exe``，双击即用
- 免安装便携包：本页附件 ``BetterDDTDesktop-v$ver-portable.zip``，解压后双击 ``DDTDesktop.exe``
- **永久最新版直链**：https://ddt-update.orange-trees.com/latest

已内置 32 位 PPAPI Flash 26.0.0.151 与 VC++ 2015-2022 x86 运行库，仅需 .NET Framework 4.8（Windows 10 1903+ / Windows 11 自带）。

第三方非官方客户端，与游戏运营方无关，使用有账号风险，请自行评估。
"@
    $notesFile = Join-Path $env:TEMP "ddt-release-notes-$ver.md"
    [IO.File]::WriteAllText($notesFile, $body, (New-Object System.Text.UTF8Encoding($false)))

    if ($NoWait) {
        Step "创建 GitHub Release（本地构建，不等 CI）"
        # 注意：$ErrorActionPreference=Stop 时，原生命令往 stderr 写一行（如 gh 的 "release not found"）
        # 会变成终止性错误。这里临时把 stderr 丢掉并降级错误处理，只看退出码。
        $releaseExists = $false
        $prevEap = $ErrorActionPreference
        $ErrorActionPreference = "Continue"
        try {
            & gh release view "v$ver" --json tagName 2>$null | Out-Null
            $releaseExists = ($LASTEXITCODE -eq 0)
        }
        catch { $releaseExists = $false }
        finally { $ErrorActionPreference = $prevEap }
        if ($releaseExists) {
            Info "Release 已存在，改为上传/覆盖附件"
            & gh release upload "v$ver" $zip $exe --clobber
        }
        else {
            & gh release create "v$ver" --verify-tag --title "v$ver" --notes-file $notesFile $zip $exe
        }
        if ($LASTEXITCODE -ne 0) { Fail "创建/更新 GitHub Release 失败" }
        Info "Release v$ver 已发布（本地）"
    }
    else {
        Step "等待 CI 创建 Release（最多 $WaitMinutes 分钟）"
        $deadline = (Get-Date).AddMinutes($WaitMinutes)
        $ready = $false
        $lastState = ""
        while ((Get-Date) -lt $deadline) {
            Start-Sleep -Seconds 15
            $prevEap = $ErrorActionPreference
            $ErrorActionPreference = "Continue"
            try {
                $json = & gh release view "v$ver" --json assets,isDraft 2>$null
                if ($LASTEXITCODE -eq 0 -and $json) {
                    $rel = $json | ConvertFrom-Json
                    $n = @($rel.assets).Count
                    if ($n -ge 2 -and -not $rel.isDraft) { $ready = $true; break }
                    $st = "assets=$n draft=" + $rel.isDraft
                    if ($st -ne $lastState) { Info "Release 状态：$st"; $lastState = $st }
                }
            }
            catch { }
            finally { $ErrorActionPreference = $prevEap }
        }
        if (-not $ready) {
            Fail "等待 CI 超时：Release v$ver 还没就绪。可到 Actions 页面查看，或用 -NoWait 本地创建"
        }
        # 用带更新说明的正文覆盖 CI 的默认模板（附件保持 CI 产物）
        & gh release edit "v$ver" --notes-file $notesFile
        if ($LASTEXITCODE -ne 0) { Write-Warning "更新 Release 正文失败（不影响附件）" }
        Info "Release v$ver 已发布（CI）"
    }

    # ---------- 5) 上传更新服务 ----------
    Step "上传更新服务"
    $token = ([IO.File]::ReadAllText($tokenPath)).Trim()
    $flatNotes = (($Notes -replace "`r?`n", " ") -replace "\s+", " ").Trim()
    if ($flatNotes.Length -gt 400) { $flatNotes = $flatNotes.Substring(0, 400) }
    $q = [Uri]::EscapeDataString($flatNotes)
    $resp = & curl.exe -sS -X PUT "$UpdateHost/upload?v=$ver&notes=$q" -H "X-Upload-Token: $token" --data-binary "@$exe"
    if ($LASTEXITCODE -ne 0) { Fail "上传失败（curl 退出码 $LASTEXITCODE）" }
    # $resp 是逐行数组：直接 -notmatch 会返回"不匹配的行"（非空即真），必须先拼成字符串
    $respText = ($resp -join "`n")
    if ($respText -notmatch '"ok"\s*:\s*true') { Fail "上传被拒绝：$respText" }
    Info "Worker 已更新（$ver）"

    # ---------- 6) 校验 ----------
    Step "校验线上版本"
    $meta = Invoke-RestMethod -Uri "$UpdateHost/version" -TimeoutSec 30
    if ($meta.version -ne $ver) { Fail "线上版本是 $($meta.version)，不是 $ver" }
    Info "/version = $($meta.version)"

    # Worker 不支持 Range 透传，只能整包下载校验 /latest（约 90MB；-SkipHashCheck 可跳过）
    if (-not $SkipHashCheck) {
        $tmp = Join-Path $env:TEMP ("ddt-latest-" + [guid]::NewGuid().ToString("N") + ".exe")
        try {
            & curl.exe -sS -L --max-time 600 -o $tmp "$UpdateHost/latest"
            if ($LASTEXITCODE -ne 0 -or -not (Test-Path $tmp)) { Fail "/latest 下载失败" }
            $latestLen = (Get-Item -LiteralPath $tmp).Length
            if ($latestLen -ne $exeLen) { Fail "/latest 大小 $latestLen ≠ 本地 $exeLen" }
            $latestHash = (Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash
            if ($latestHash -ne $exeHash) { Fail "/latest SHA256 与本地 exe 不一致" }
            Info "/latest OK（$latestLen 字节，SHA256 一致）"
        }
        finally {
            Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue
        }
    }

    # ---------- 7) 部署到桌面 ----------
    if (-not $SkipDesktop) {
        Step "复制到桌面"
        $desktop = [Environment]::GetFolderPath("Desktop")
        $target = Join-Path $desktop "BetterDDTDesktop.exe"
        # 桌面上的旧 exe 可能正在运行：先复制成临时文件，再用 MoveFileEx(MOVEFILE_REPLACE_EXISTING)
        # 重命名覆盖（Windows 允许重命名运行中的 exe；PowerShell 的 Move-Item -Force 会报占用）。
        $tmpCopy = Join-Path $desktop ("_ddt_new_" + $ver + ".exe")
        Copy-Item -LiteralPath $exe -Destination $tmpCopy -Force
        $moved = $false
        try {
            if (-not ("DDTRelease.MoveFile" -as [type])) {
                Add-Type -Namespace DDTRelease -Name MoveFile -MemberDefinition '[DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)] public static extern bool MoveFileEx(string lpExistingFileName, string lpNewFileName, uint dwFlags);'
            }
            $moved = [DDTRelease.MoveFile]::MoveFileEx($tmpCopy, $target, 1)   # 1 = MOVEFILE_REPLACE_EXISTING
        }
        catch { $moved = $false }
        if (-not $moved) {
            Remove-Item -LiteralPath $tmpCopy -Force -ErrorAction SilentlyContinue
            $target = Join-Path $desktop "BetterDDTDesktop-v$ver.exe"
            Write-Warning "桌面同名 exe 无法覆盖，改为 $target"
            Copy-Item -LiteralPath $exe -Destination $target -Force
        }
        $targetHash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
        if ($targetHash -ne $exeHash) { Fail "桌面副本 SHA256 不一致" }
        Info $target
        Info "SHA256 $targetHash（与 Release 附件一致）"
    }

    # ---------- 8) CI 状态 ----------
    if (-not $NoWait) {
        Step "等待 CI（最多 $WaitMinutes 分钟，可选 -NoWait 跳过）"
        $deadline = (Get-Date).AddMinutes($WaitMinutes)
        $done = $false
        while ((Get-Date) -lt $deadline) {
            Start-Sleep -Seconds 20
            $run = $null
            try {
                $runs = & gh run list --workflow=release.yml --limit 10 --json status,conclusion,headBranch 2>$null | ConvertFrom-Json
                $run = $runs | Where-Object { $_.headBranch -eq "v$ver" } | Select-Object -First 1
            } catch { }
            if ($run) {
                if ($run.status -eq "completed") {
                    if ($run.conclusion -eq "success") { Info "CI 构建成功（Release 附件已由 CI 刷新）" }
                    else { Write-Warning "CI 结束但结论是 $($run.conclusion)，请到 Actions 页面查看" }
                    $done = $true
                    break
                }
                Info "CI 进行中：$($run.status)"
            }
        }
        if (-not $done) { Write-Warning "等待 CI 超时，可稍后到 Actions 页面查看" }
    }

    Write-Host ""
    Write-Host "发版完成：v$ver" -ForegroundColor Green
    Write-Host "  Release : https://github.com/NekoCasterMHB/better-ddt-desktop/releases/tag/v$ver"
    Write-Host "  更新服务: $UpdateHost/version"
    Write-Host "  桌面 exe: $([Environment]::GetFolderPath('Desktop'))\BetterDDTDesktop.exe"
}
finally {
    Pop-Location
}
