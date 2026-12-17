<#
MeteorFlash 自包含发布脚本（win-x64）
把主程序、离线工作进程（均自带 .NET 运行时）组装到同一个可执行目录；
完整离线版还附带精简版 ECDICT 词典与离线模型，轻量在线版不包含这些离线资源。
并裁剪用不到的多语言资源、WPF 界面程序集与调试/链接文件，控制安装包体积。

用法：
  powershell -ExecutionPolicy Bypass -File tools\publish.ps1
  powershell -ExecutionPolicy Bypass -File tools\publish.ps1 -Variant lite
  powershell -ExecutionPolicy Bypass -File tools\publish.ps1 -DictDb D:\path\stardict.db

首次执行会从 NuGet 下载 win-x64 运行时包（只影响构建机，产物在目标机无需安装任何依赖）。
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$StageDir = "",
    [string]$DictDb = "",
    [ValidateSet("full", "lite")]
    [string]$Variant = "full"
)

$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$pubRoot = Join-Path $root "publish"
$isLite = $Variant -eq "lite"
if ([string]::IsNullOrWhiteSpace($StageDir)) {
    $StageDir = Join-Path $pubRoot $(if ($isLite) { "MeteorFlash-lite-win-x64" } else { "MeteorFlash-win-x64" })
}
if (-not [System.IO.Path]::IsPathRooted($StageDir)) { $StageDir = Join-Path $root $StageDir }
$StageDir = [System.IO.Path]::GetFullPath($StageDir)
if ([string]::IsNullOrWhiteSpace($DictDb)) {
    $DictDb = Join-Path $root "src\MeteorFlash.App\bin\$Configuration\net10.0-windows\dict\stardict.db"
}

if (-not $isLite -and -not (Test-Path -LiteralPath $DictDb)) {
    throw "找不到 ECDICT 词典：$DictDb`n请先运行一次 MeteorFlash 让设置页下载词典，或用 -DictDb 指定 stardict.db 路径。"
}
if (-not $isLite -and -not (Test-Path -LiteralPath (Join-Path $root "models\en-zh"))) {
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

foreach ($doc in @("LICENSE", "THIRD_PARTY_NOTICES.md")) {
    $src = Join-Path $root $doc
    if (-not (Test-Path -LiteralPath $src)) { throw "缺少发布文档：$src" }
    Copy-Item -LiteralPath $src -Destination (Join-Path $StageDir $doc) -Force
}

if ($isLite) {
    Write-Host "[3/5] 轻量在线版：跳过 ECDICT 词典与离线模型..."
    foreach ($name in @("dict", "models")) {
        $p = Join-Path $StageDir $name
        if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force }
    }
    Set-Content -LiteralPath (Join-Path $StageDir "variant.txt") -Value "lite" -Encoding UTF8
} else {
    Write-Host "[3/5] 精简 ECDICT 词典（只保留查询列与主键索引）并复制离线模型..."
    $dictDst = Join-Path $StageDir "dict"
    New-Item -ItemType Directory -Path $dictDst -Force | Out-Null
    & dotnet run --project (Join-Path $root "tools\DictSlimmer\DictSlimmer.csproj") -c Release -- $DictDb (Join-Path $dictDst "stardict.db")
    if ($LASTEXITCODE -ne 0) { throw "词典精简失败 (exit $LASTEXITCODE)" }
    $modelsDst = Join-Path $StageDir "models"
    if (Test-Path -LiteralPath $modelsDst) { Remove-Item -LiteralPath $modelsDst -Recurse -Force }
    New-Item -ItemType Directory -Path $modelsDst -Force | Out-Null
    foreach ($dir in @("en-zh", "zh-en")) {
        $src = Join-Path $root "models\$dir"
        $dst = Join-Path $modelsDst $dir
        New-Item -ItemType Directory -Path $dst -Force | Out-Null
        foreach ($f in @("encoder_model_quantized.onnx", "tokenizer.json", "config.json", "generation_config.json", "tokenizer_config.json")) {
            $p = Join-Path $src $f
            if (-not (Test-Path -LiteralPath $p)) { throw "离线模型缺少文件：$p" }
            Copy-Item -LiteralPath $p -Destination (Join-Path $dst $f) -Force
        }
        # 完整离线版只带 KV-cache merged decoder（引擎优先使用）；旧版非缓存 decoder 不随包分发，减小体积
        $merged = Join-Path $src "decoder_model_merged_quantized.onnx"
        $legacy = Join-Path $src "decoder_model_quantized.onnx"
        if (Test-Path -LiteralPath $merged) { Copy-Item -LiteralPath $merged -Destination (Join-Path $dst "decoder_model_merged_quantized.onnx") -Force }
        elseif (Test-Path -LiteralPath $legacy) { Copy-Item -LiteralPath $legacy -Destination (Join-Path $dst "decoder_model_quantized.onnx") -Force }
        else { throw "离线模型缺少 decoder：$dir" }
    }
    Set-Content -LiteralPath (Join-Path $StageDir "variant.txt") -Value "full" -Encoding UTF8
}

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
    "LICENSE",
    "THIRD_PARTY_NOTICES.md",
    "variant.txt"
)
if (-not $isLite) {
    $required += @(
        "dict\stardict.db",
        "models\en-zh\encoder_model_quantized.onnx",
        "models\en-zh\decoder_model_merged_quantized.onnx",
        "models\zh-en\encoder_model_quantized.onnx",
        "models\zh-en\decoder_model_merged_quantized.onnx",
        "models\en-zh\tokenizer.json",
        "models\zh-en\tokenizer.json"
    )
}
foreach ($f in $required) {
    if (-not (Test-Path -LiteralPath (Join-Path $StageDir $f))) { throw "发布目录缺少文件：$f" }
}
if ($isLite) {
    foreach ($name in @("dict", "models")) {
        if (Test-Path -LiteralPath (Join-Path $StageDir $name)) { throw "轻量在线版发布目录不应包含 $name：$StageDir" }
    }
}
$size = (Get-ChildItem -LiteralPath $StageDir -Recurse -File | Measure-Object Length -Sum).Sum
Write-Host ("发布完成（{0}）：{1}（{2:N0} MB）" -f $Variant, $StageDir, ($size / 1MB))
