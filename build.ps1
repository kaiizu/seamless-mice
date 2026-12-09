param([switch]$SkipTests, [switch]$SkipEditorChecks)
# Builds the managed editor, shared core, test harnesses and the managed baseline engine
# with the .NET SDK pinned in global.json (projects target net48, so the shipped
# binaries still run on the inbox .NET Framework: no runtime footprint change).
# Run build-native.cmd to build the shipped native engine and place it in bin\SeamlessMice.exe.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = $PSScriptRoot
$output = Join-Path $root 'bin'
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'The .NET SDK was not found. Install the version pinned in global.json.' }
function Invoke-Native([string]$FilePath, [string[]]$ArgumentList) {
    & $FilePath @ArgumentList
    if ($LASTEXITCODE -ne 0) { throw "$FilePath failed with exit code $LASTEXITCODE" }
}
function Build-Project([string]$Project) {
    Invoke-Native 'dotnet' @('build', $Project, '-c', 'Release', '--nologo')
}
# Assets are generated deterministically from assets\logo-source.png before they are embedded.
Build-Project (Join-Path $root 'tools\SeamlessMice.DrawAssets.csproj')
Invoke-Native (Join-Path $output 'SeamlessMice.DrawAssets.exe') @((Join-Path $root 'assets'))
# Managed solution filter excludes the native C++ projects (dotnet/MSBuild cannot build them).
Invoke-Native 'dotnet' @('build', (Join-Path $root 'SeamlessMice.Managed.slnf'), '-c', 'Release', '--nologo')
if (-not $SkipTests) {
    Invoke-Native 'dotnet' @('test', (Join-Path $root 'tests\SeamlessMice.Tests\SeamlessMice.Tests.csproj'), '-c', 'Release', '--nologo')
    if (-not $SkipEditorChecks) {
        $editor = Start-Process -FilePath (Join-Path $output 'SeamlessMice.Settings.exe') -ArgumentList '--editor-checks' -Wait -PassThru
        if ($editor.ExitCode -ne 0) { throw "Editor checks failed with exit code $($editor.ExitCode)" }
        Write-Host 'PASS: editor interaction checks.'
    }
}
Get-ChildItem -LiteralPath $output -File | Where-Object { $_.Extension -in '.exe','.dll' } | Select-Object Name,Length
