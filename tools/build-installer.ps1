<#
MeteorFlash 安装包构建脚本（Inno Setup 6，按用户安装）
先调用 publish.ps1 组装自包含目录，再用 ISCC 编译 tools\installer.iss，产物输出到 dist\。

前提（仅构建机）：
  - 已安装 Inno Setup 6.3+（https://jrsoftware.org/isdl.php 或 winget install JRSoftware.InnoSetup）
  - 首次发布需要网络下载 win-x64 运行时包

用法：
  powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1
  powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1 -SkipPublish    # 复用已有 publish 目录
  powershell -ExecutionPolicy Bypass -File tools\build-installer.ps1 -Iscc "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$StageDir = "",
    [string]$DictDb = "",
    [string]$Iscc = "",
    [switch]$SkipPublish
)

$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
if ([string]::IsNullOrWhiteSpace($StageDir)) { $StageDir = Join-Path $root "publish\MeteorFlash-win-x64" }
if (-not [System.IO.Path]::IsPathRooted($StageDir)) { $StageDir = Join-Path $root $StageDir }
$StageDir = [System.IO.Path]::GetFullPath($StageDir)

if (-not $SkipPublish) {
    & (Join-Path $PSScriptRoot "publish.ps1") -Configuration $Configuration -StageDir $StageDir -DictDb $DictDb
    if (-not (Test-Path -LiteralPath (Join-Path $StageDir "MeteorFlash.exe"))) {
        throw "发布步骤未产出有效目录：$StageDir"
    }
} elseif (-not (Test-Path -LiteralPath (Join-Path $StageDir "MeteorFlash.exe"))) {
    throw "发布目录不存在或未发布：$StageDir（去掉 -SkipPublish 重新发布）"
}

if ([string]::IsNullOrWhiteSpace($Iscc)) {
    $candidates = @()
    # 1) 注册表卸载项：覆盖 Inno Setup 6/7 及任意自定义安装目录（如 D:\Apps\Install\Inno Setup 7）
    $uninstallRoots = @(
        "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall",
        "HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall",
        "HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    )
    foreach ($k in $uninstallRoots) {
        if (-not (Test-Path -LiteralPath $k)) { continue }
        foreach ($sub in (Get-ChildItem -LiteralPath $k -ErrorAction SilentlyContinue)) {
            $props = Get-ItemProperty -LiteralPath $sub.PSPath -ErrorAction SilentlyContinue
            if (-not $props -or $props.DisplayName -notlike "Inno Setup*") { continue }
            if ($props.InstallLocation) { $candidates += (Join-Path $props.InstallLocation "ISCC.exe") }
            if ($props.DisplayIcon) {
                $icon = ([string]$props.DisplayIcon).Trim('"')
                if ($icon -match '\.exe$') { $candidates += (Join-Path (Split-Path $icon) "ISCC.exe") }
            }
            if ($props.UninstallString) {
                $un = (([string]$props.UninstallString) -replace '"', '').Trim()
                if ($un -match '^(.*\\)unins\d+\.exe$') { $candidates += (Join-Path $Matches[1] "ISCC.exe") }
            }
        }
    }
    # 2) 常见默认安装位置
    foreach ($base in @(${env:ProgramFiles(x86)}, $env:ProgramFiles, $env:LOCALAPPDATA)) {
        if (-not $base) { continue }
        foreach ($v in @("Inno Setup 7", "Inno Setup 6")) {
            $candidates += (Join-Path $base "$v\ISCC.exe")
            $candidates += (Join-Path $base "Programs\$v\ISCC.exe")
        }
    }
    # 3) PATH
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) { $candidates += $cmd.Source }

    $Iscc = $candidates | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
}
if ([string]::IsNullOrWhiteSpace($Iscc) -or -not (Test-Path -LiteralPath $Iscc)) {
    throw "未找到 Inno Setup 的 ISCC.exe。请先安装 Inno Setup 6.3+ 或 7（winget install JRSoftware.InnoSetup），或用 -Iscc 指定 ISCC.exe 路径。"
}

# 从主程序 csproj 读取版本号
$csprojPath = Join-Path $root "src\MeteorFlash.App\MeteorFlash.App.csproj"
[xml]$csproj = Get-Content -LiteralPath $csprojPath -Encoding UTF8
$ver = "0.1.0"
foreach ($pg in $csproj.Project.PropertyGroup) {
    if ($pg.Version) { $ver = [string]$pg.Version; break }
}
$ver4 = $ver
if ($ver -match '^\d+\.\d+\.\d+$') { $ver4 = "$ver.0" }

$isl = Join-Path (Split-Path $Iscc) "Languages\ChineseSimplified.isl"
$defines = @("/dMyAppVersion=$ver", "/dMyAppVersion4=$ver4", "/dStageDir=$StageDir")
if (Test-Path -LiteralPath $isl) { $defines += "/dHasChinese=1" }
else { Write-Host "提示：未找到 ChineseSimplified.isl，安装向导将使用英文界面。" }

Write-Host "编译安装包（Inno Setup：$Iscc，版本 $ver）..."
& $Iscc @defines (Join-Path $PSScriptRoot "installer.iss")
if ($LASTEXITCODE -ne 0) { throw "ISCC 编译失败 (exit $LASTEXITCODE)" }

$out = Join-Path $root "dist\MeteorFlash-Setup-$ver.exe"
if (-not (Test-Path -LiteralPath $out)) { throw "未找到预期输出：$out" }
$mb = [math]::Round((Get-Item -LiteralPath $out).Length / 1MB, 1)
Write-Host "安装包已生成：$out（$mb MB）"
