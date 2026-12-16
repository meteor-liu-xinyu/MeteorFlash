<#
MeteorFlash 自包含发布脚本（win-x64）
把主程序、离线工作进程（均自带 .NET 运行时）、精简版 ECDICT 词典、离线模型组装到同一个可执行目录，
并裁剪用不到的多语言资源、WPF 界面程序集与调试/链接文件，控制安装包体积。

用法：
  powershell -ExecutionPolicy Bypass -File tools\publish.ps1
  powershell -ExecutionPolicy Bypass -File tools\publish.ps1 -DictDb D:\path\stardict.db

首次执行会从 NuGet 下载 win-x64 运行时包（只影响构建机，产物在目标机无需安装任何依赖）。
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$StageDir = "",
    [string]$DictDb = ""
)

$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$pubRoot = Join-Path $root "publish"
if ([string]::IsNullOrWhiteSpace($StageDir)) { $StageDir = Join-Path $pubRoot "MeteorFlash-win-x64" }
if (-not [System.IO.Path]::IsPathRooted($StageDir)) { $StageDir = Join-Path $root $StageDir }
$StageDir = [System.IO.Path]::GetFullPath($StageDir)
if ([string]::IsNullOrWhiteSpace($DictDb)) {
    $DictDb = Join-Path $root "src\MeteorFlash.App\bin\$Configuration\net10.0-windows\dict\stardict.db"
}

if (-not (Test-Path -LiteralPath $DictDb)) {
    throw "找不到 ECDICT 词典：$DictDb`n请先运行一次 MeteorFlash 让设置页下载词典，或用 -DictDb 指定 stardict.db 路径。"
}
if (-not (Test-Path -LiteralPath (Join-Path $root "models\en-zh"))) {
    throw "找不到 models\en-zh 离线模型，无法打包。"
}

# 只允许清空仓库 publish/ 下的工作目录，避免误删
if (Test-Path -LiteralPath $StageDir) {
    if (-not $StageDir.StartsWith($pubRoot + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "StageDir 必须是 $pubRoot 下的子目录：$StageDir"
    }
    Remove-Item -LiteralPath $StageDir -Recurse -Force
}
New-Item -ItemType Directory -Path $StageDir -Force | Out-Null

function Invoke-DotnetPublish([string]$project) {
    & dotnet publish $project -c $Configuration -r win-x64 --self-contained true -o $StageDir `
        -p:DebugType=None -p:DebugSymbols=false -p:PublishReadyToRun=false --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish 失败：$project (exit $LASTEXITCODE)" }
}

Write-Host "[1/5] 发布主程序（自包含 win-x64，含 .NET 桌面运行时）..."
Invoke-DotnetPublish (Join-Path $root "src\MeteorFlash.App\MeteorFlash.App.csproj")

Write-Host "[2/5] 发布离线工作进程（自包含 win-x64，与主程序同目录共用运行时）..."
Invoke-DotnetPublish (Join-Path $root "src\MeteorFlash.OfflineHost\MeteorFlash.OfflineHost.csproj")

Write-Host "[3/5] 精简 ECDICT 词典（只保留查询列与主键索引）并复制离线模型..."
$dictDst = Join-Path $StageDir "dict"
New-Item -ItemType Directory -Path $dictDst -Force | Out-Null
& dotnet run --project (Join-Path $root "tools\DictSlimmer\DictSlimmer.csproj") -c Release -- $DictDb (Join-Path $dictDst "stardict.db")
if ($LASTEXITCODE -ne 0) { throw "词典精简失败 (exit $LASTEXITCODE)" }
$modelsDst = Join-Path $StageDir "models"
if (Test-Path -LiteralPath $modelsDst) { Remove-Item -LiteralPath $modelsDst -Recurse -Force }
Copy-Item -LiteralPath (Join-Path $root "models") -Destination $modelsDst -Recurse -Force

Write-Host "[4/5] 裁剪发布目录（多语言资源 / 非必需 WPF 程序集 / 链接与调试文件）..."
# 卫星资源只保留 zh-Hans；英文是中性资源（在主程序集内），其余语言不随包分发
$keepCultures = @("zh-Hans")
foreach ($d in (Get-ChildItem -LiteralPath $StageDir -Directory)) {
    if ($d.Name -match '^[a-z]{2}(-[A-Za-z]{2,4})?$' -and $d.Name -notin $keepCultures) {
        Remove-Item -LiteralPath $d.FullName -Recurse -Force
    }
}
# 运行时附带但本程序用不到的文件：
#  - PresentationFramework / 主题 / Reach / Ribbon / Printing / wpfgfx / D3DCompiler / PenImc：主程序只用 WinForms 与 UIAutomation，
#    UIA 实际依赖 WindowsBase、System.Xaml、PresentationCore、PresentationNative、DirectWriteForwarder 等，已保留
#  - onnxruntime*.lib：链接期导入库，运行不需要
#  - mscordaccore / mscordbi / createdump：调试与抓 dump 工具，运行不需要
$pruneFiles = @(
    "PresentationFramework.dll", "PresentationFramework.*.dll",
    "PresentationUI.dll", "ReachFramework.dll", "System.Printing.dll",
    "System.Windows.Presentation.dll", "System.Windows.Controls.Ribbon.dll",
    "D3DCompiler_47_cor3.dll", "wpfgfx_cor3.dll", "PenImc_cor3.dll",
    "onnxruntime*.lib",
    "mscordaccore*.dll", "mscordbi.dll", "createdump.exe"
)
foreach ($pat in $pruneFiles) {
    foreach ($f in (Get-ChildItem -LiteralPath $StageDir -Filter $pat -File -ErrorAction SilentlyContinue)) {
        Remove-Item -LiteralPath $f.FullName -Force
    }
}

Write-Host "[5/5] 校验产物..."
$required = @(
    "MeteorFlash.exe",
    "MeteorFlash.OfflineHost.exe",
    "coreclr.dll",
    "UIAutomationClient.dll",
    "PresentationCore.dll",
    "PresentationNative_cor3.dll",
    "dict\stardict.db",
    "models\en-zh\encoder_model_quantized.onnx",
    "models\en-zh\decoder_model_quantized.onnx",
    "models\zh-en\encoder_model_quantized.onnx",
    "models\zh-en\decoder_model_quantized.onnx"
)
foreach ($f in $required) {
    if (-not (Test-Path -LiteralPath (Join-Path $StageDir $f))) { throw "发布目录缺少文件：$f" }
}
$size = (Get-ChildItem -LiteralPath $StageDir -Recurse -File | Measure-Object Length -Sum).Sum
Write-Host ("发布完成：{0}（{1:N0} MB）" -f $StageDir, ($size / 1MB))
