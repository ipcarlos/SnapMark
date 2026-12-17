# PowerShell 7. Only sign a reviewed release build from the publisher's Windows account.
param([Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$installer = Join-Path $root "dist\SnapMark-Setup-$Version.exe"
$hash = (Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash.ToLowerInvariant()
$key = [System.Security.Cryptography.CngKey]::Open('SnapMark.ReleaseSigning.v1')
try {
    $signer = [System.Security.Cryptography.ECDsaCng]::new($key)
    $source = Get-Content -Raw (Join-Path $root 'src\SnapMark\Core\AppUpdates.cs')
    if (!$source.Contains([Convert]::ToBase64String($signer.ExportSubjectPublicKeyInfo()))) {
        throw 'The Windows signing key does not match the SnapMark public key.'
    }
    $message = [Text.Encoding]::UTF8.GetBytes("SnapMark`n$Version`n$hash")
    $signature = $signer.SignData($message, [Security.Cryptography.HashAlgorithmName]::SHA256)
    [IO.File]::WriteAllBytes("$installer.sig", $signature)
    Write-Host "Signed $installer.sig"
} finally {
    if ($signer) { $signer.Dispose() }
    $key.Dispose()
}
