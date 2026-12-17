<#
MeteorFlash 代码签名脚本（Authenticode / SHA-256）
支持两种证书来源（二选一，优先使用 PFX）：
  1) PFX 文件：-PfxPath / 环境变量 METEORFLASH_SIGN_PFX，密码 -PfxPassword / METEORFLASH_SIGN_PFX_PASSWORD
  2) 当前用户证书存储：-Thumbprint / 环境变量 METEORFLASH_SIGN_THUMBPRINT

用法：
  pwsh -File tools\sign.ps1 -Paths dist\MeteorFlash-Setup-0.2.0.exe
  $env:METEORFLASH_SIGN_PFX = "C:\secure\codesign.pfx"
  $env:METEORFLASH_SIGN_PFX_PASSWORD = "..."
  pwsh -File tools\build-installer.ps1 -Variant all -Sign

说明：
  - 时间戳默认使用 http://timestamp.digicert.com；可通过 METEORFLASH_TIMESTAMP_URL 覆盖。
  - 公开可信证书（OV / EV）需要向 CA（如 DigiCert、Sectigo、SSL.com）购买；自签名证书只能用于本机测试，不能消除 SmartScreen 警告。
  - CI 中请将 PFX 的 Base64 存入 GitHub Secret，不要提交证书与密码到仓库。
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string[]]$Paths,
    [string]$PfxPath = $env:METEORFLASH_SIGN_PFX,
    [string]$PfxPassword = $env:METEORFLASH_SIGN_PFX_PASSWORD,
    [string]$Thumbprint = $env:METEORFLASH_SIGN_THUMBPRINT,
    [string]$TimestampUrl = $env:METEORFLASH_TIMESTAMP_URL,
    [ValidateSet("SHA256", "SHA384", "SHA512")]
    [string]$HashAlgorithm = "SHA256"
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($TimestampUrl)) { $TimestampUrl = "http://timestamp.digicert.com" }

$cert = $null
try {
    if (-not [string]::IsNullOrWhiteSpace($PfxPath)) {
        if (-not (Test-Path -LiteralPath $PfxPath)) { throw "找不到签名证书 PFX：$PfxPath" }
        $secure = if ([string]::IsNullOrEmpty($PfxPassword)) {
            [System.Security.SecureString]::new()
        } else {
            ConvertTo-SecureString -String $PfxPassword -AsPlainText -Force
        }
        $cert = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new(
            $PfxPath, $secure, [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::EphemeralKeySet)
    }
    elseif (-not [string]::IsNullOrWhiteSpace($Thumbprint)) {
        $cert = Get-ChildItem -LiteralPath Cert:\CurrentUser\My -CodeSigningCert -ErrorAction SilentlyContinue |
            Where-Object { $_.Thumbprint -eq $Thumbprint } | Select-Object -First 1
        if (-not $cert) { throw "当前用户证书存储中找不到代码签名证书：$Thumbprint" }
    }
    else {
        throw "未配置签名证书。请设置 METEORFLASH_SIGN_PFX（可选 METEORFLASH_SIGN_PFX_PASSWORD），或设置 METEORFLASH_SIGN_THUMBPRINT。"
    }
    if (-not $cert.HasPrivateKey) { throw "签名证书没有私钥：$($cert.Subject)" }

    foreach ($raw in $Paths) {
        if ([string]::IsNullOrWhiteSpace($raw)) { continue }
        $path = (Resolve-Path -LiteralPath $raw).Path
        Write-Host "签名：$path"
        $sig = Set-AuthenticodeSignature -FilePath $path -Certificate $cert -TimestampServer $TimestampUrl -HashAlgorithm $HashAlgorithm
        if ($sig.Status -in @(
                [System.Management.Automation.SignatureStatus]::HashMismatch,
                [System.Management.Automation.SignatureStatus]::NotSigned,
                [System.Management.Automation.SignatureStatus]::NotSupportedFileFormat)) {
            throw "签名失败：$path（$($sig.Status)：$($sig.StatusMessage)）"
        }
        if ($sig.Status -ne [System.Management.Automation.SignatureStatus]::Valid) {
            Write-Warning "签名已写入，但当前机器不完全信任证书链：$path（$($sig.Status)）。公开分发请使用受信任 CA 签发的证书。"
            continue
        }
        Write-Host "已签名：$path（$($sig.SignerCertificate.Subject)）"
    }
}
finally {
    if ($cert) { $cert.Dispose() }
}
