param(
    [string]$Thumbprint,
    [string]$Subject,
    [string[]]$Path,
    [string]$TimestampUrl = 'http://timestamp.digicert.com',
    [switch]$VerifyOnly,
    [switch]$AllowSelfSigned
)
# Authenticode-signs shipped binaries (and optionally an MSI) with a certificate from
# the local machine/user store. Examples:
#   .\tools\Sign-Artifacts.ps1 -Thumbprint <thumbprint-from-Cert:\CurrentUser\My>
#   .\tools\Sign-Artifacts.ps1 -Subject 'CN=Seamless Mice' -AllowSelfSigned   (dev only)
# A self-signed certificate such as CN=localhost proves integrity to machines that
# explicitly trust it, but it is NOT a publicly/enterprise-trusted signature; use a
# CA-issued code-signing certificate or Azure Trusted Signing for distribution.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path $PSScriptRoot -Parent
if (-not $Path -or $Path.Count -eq 0) {
    $Path = @(
        (Join-Path $root 'bin\SeamlessMice.exe'),
        (Join-Path $root 'bin\SeamlessMice.Settings.exe'),
        (Join-Path $root 'bin\SeamlessMice.Core.dll')
    )
}
foreach ($file in $Path) {
    if (-not (Test-Path -LiteralPath $file)) { throw "Artifact to sign was not found: $file" }
}
function Find-SignTool {
    $kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
    $candidate = Get-ChildItem -LiteralPath $kits -Directory -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending |
        ForEach-Object { Join-Path $_.FullName 'x64\signtool.exe' } |
        Where-Object { Test-Path -LiteralPath $_ } |
        Select-Object -First 1
    if (-not $candidate) { throw 'signtool.exe was not found under the Windows SDK. Install the Windows 10/11 SDK signing tools.' }
    $candidate
}
$signtool = Find-SignTool
if ($VerifyOnly) {
    foreach ($file in $Path) {
        Write-Host "Verifying $file"
        & $signtool verify /pa /v $file
        if ($LASTEXITCODE -ne 0) {
            Write-Warning "Verification did not chain to a trusted root for $file (expected for self-signed certificates)."
        }
    }
    return
}
if (-not $Thumbprint -and -not $Subject) { throw 'Specify -Thumbprint or -Subject.' }
$cleanThumbprint = ($Thumbprint -replace '\s', '').ToUpperInvariant()
$certificate = Get-ChildItem 'Cert:\CurrentUser\My', 'Cert:\LocalMachine\My' -ErrorAction SilentlyContinue |
    Where-Object { ($cleanThumbprint -and $_.Thumbprint -eq $cleanThumbprint) -or ($Subject -and $_.Subject -eq $Subject) } |
    Select-Object -First 1
if (-not $certificate) { throw 'No matching code-signing certificate was found in Cert:\CurrentUser\My or Cert:\LocalMachine\My.' }
if ($certificate.Issuer -eq $certificate.Subject -and -not $AllowSelfSigned) {
    throw "Certificate '$($certificate.Subject)' is self-signed. Re-run with -AllowSelfSigned for local development only; it will not be trusted by other machines."
}
if ($certificate.Issuer -eq $certificate.Subject) {
    Write-Warning "Certificate '$($certificate.Subject)' is self-signed: signatures will not chain to a trusted root on other machines."
}
# package.ps1 requires bin\SeamlessMice.exe to be byte-identical to bin\SeamlessMice.Native.exe.
# When both are signed together, restore that invariant from the signed engine copy afterwards.
$nativeEngine = Join-Path $root 'bin\SeamlessMice.Native.exe'
$engine = Join-Path $root 'bin\SeamlessMice.exe'
$restoreNativeCopy = $false
if ((Test-Path -LiteralPath $nativeEngine) -and (Test-Path -LiteralPath $engine) -and
    $Path -contains $nativeEngine -and $Path -contains $engine -and
    (Get-FileHash -LiteralPath $nativeEngine).Hash -eq (Get-FileHash -LiteralPath $engine).Hash) {
    $restoreNativeCopy = $true
}
foreach ($file in $Path) {
    Write-Host "Signing $file with $($certificate.Subject) [$($certificate.Thumbprint)]"
    & $signtool sign /fd SHA256 /sha1 $certificate.Thumbprint /tr $TimestampUrl /td SHA256 $file
    if ($LASTEXITCODE -ne 0) { throw "signtool failed for $file with exit code $LASTEXITCODE" }
}
if ($restoreNativeCopy) { Copy-Item -LiteralPath $engine -Destination $nativeEngine -Force }
Write-Host 'Signing complete. Verify with: tools\Sign-Artifacts.ps1 -VerifyOnly'
