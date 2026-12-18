<#
  Builds SnapMark.
    .\build.ps1                 -> publish\SnapMark.exe (self-contained, single file) + installer if Inno Setup is installed
    .\build.ps1 -SelfContained  -> bundles the .NET runtime (bigger, no runtime needed on the target PC)
#>
param([switch]$SelfContained = $true, [string]$Version = "1.4.2", [switch]$SignUpdate, [string]$InnoCompiler)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = "C:\Program Files\dotnet\dotnet.exe" }

Remove-Item "$root\publish" -Recurse -Force -ErrorAction SilentlyContinue
$sc = if ($SelfContained) { "true" } else { "false" }
& $dotnet publish "$root\src\SnapMark\SnapMark.csproj" -c Release -r win-x64 --self-contained $sc `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:Version=$Version -o "$root\publish"
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }
Write-Host "Published: $root\publish\SnapMark.exe ($([math]::Round((Get-Item "$root\publish\SnapMark.exe").Length / 1KB)) KB)"

$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if ($InnoCompiler) { $iscc = (Resolve-Path -LiteralPath $InnoCompiler).Path }
if ($iscc) {
    & "$root\tools\installer-art.ps1"
    & $iscc "/DBundleRuntime=$sc" "/DAppVersion=$Version" "$root\installer\SnapMark.iss"
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed" }
    Get-FileHash "$root\dist\SnapMark-Setup-$Version.exe" | ForEach-Object Hash | Set-Content "$root\dist\SnapMark-Setup-$Version.exe.sha256" -Encoding ascii
    if ($SignUpdate) { & "$root\tools\Sign-Update.ps1" -Version $Version }
    Write-Host "Installer: $root\dist\SnapMark-Setup-$Version.exe"
} elseif ($SignUpdate) {
    throw "Signing an update requires Inno Setup."
} else {
    Write-Warning "Inno Setup 6 not found: skipping installer. Install it with: winget install JRSoftware.InnoSetup"
}
