param([switch]$Stamp)
# Verifies (or with -Stamp, rewrites) every place the product version is embedded.
# The source of truth is <VersionPrefix> in Directory.Build.props; managed assemblies
# take their version from there at build time, so only these files need stamping:
# the two application manifests, the native VERSIONINFO resource and the README badge.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'Get-Version.ps1')
$version = Get-SeamlessMiceVersion -Root $root
$utf8NoBom = New-Object Text.UTF8Encoding($false)
$failures = 0

function Read-Text([string]$Relative) { [IO.File]::ReadAllText((Join-Path $root $Relative)) }
function Write-Text([string]$Relative, [string]$Text) { [IO.File]::WriteAllText((Join-Path $root $Relative), $Text, $utf8NoBom) }

function Check-Manifest([string]$Relative) {
    $text = Read-Text $Relative
    $found = [regex]::Match($text, 'assemblyIdentity version="([^"]+)"').Groups[1].Value
    if ($Stamp -and $found -ne $version.FileVersion) {
        Write-Text $Relative ([regex]::Replace($text, '(assemblyIdentity version=")[^"]+(")', ('${1}' + $version.FileVersion + '${2}'), 1))
        $found = $version.FileVersion
    }
    if ($found -eq $version.FileVersion) { Write-Host "PASS: $Relative is $($version.FileVersion)" }
    else { Write-Host "FAIL: $Relative is '$found', expected '$($version.FileVersion)' (run tools\CheckVersions.ps1 -Stamp)"; $script:failures++ }
}

function Check-NativeResource {
    $relative = 'native\engine.rc'
    $text = Read-Text $relative
    $commas = $version.FileVersion -replace '\.', ','
    $fileWide = [regex]::Match($text, 'FILEVERSION\s+([0-9,]+)').Groups[1].Value.Trim()
    $productWide = [regex]::Match($text, 'PRODUCTVERSION\s+([0-9,]+)').Groups[1].Value.Trim()
    $fileString = [regex]::Match($text, 'VALUE "FileVersion", "([^"]+)"').Groups[1].Value -replace '\\0$', ''
    $productString = [regex]::Match($text, 'VALUE "ProductVersion", "([^"]+)"').Groups[1].Value -replace '\\0$', ''
    $all = (@($fileWide, $productWide) -join ';') + '|' + (@($fileString, $productString) -join ';')
    $expected = (@($commas, $commas) -join ';') + '|' + (@($version.FileVersion, $version.FileVersion) -join ';')
    if ($all -eq $expected) { Write-Host "PASS: $relative is $($version.FileVersion)" }
    elseif ($Stamp) {
        $text = [regex]::Replace($text, '(FILEVERSION\s+)[0-9,]+', ('${1}' + $commas))
        $text = [regex]::Replace($text, '(PRODUCTVERSION\s+)[0-9,]+', ('${1}' + $commas))
        $text = [regex]::Replace($text, '(VALUE "FileVersion", ")[^"]+(")', ('${1}' + $version.FileVersion + '${2}'))
        $text = [regex]::Replace($text, '(VALUE "ProductVersion", ")[^"]+(")', ('${1}' + $version.FileVersion + '${2}'))
        Write-Text $relative $text
        Write-Host "PASS: $relative stamped to $($version.FileVersion)"
    }
    else { Write-Host "FAIL: $relative reports '$all', expected '$expected' (run tools\CheckVersions.ps1 -Stamp)"; $script:failures++ }
}

function Check-ReadmeBadge {
    $relative = 'README.md'
    $text = Read-Text $relative
    if ($text.Contains('https://img.shields.io/github/v/release/kaiizu/seamless-mice?label=Download')) {
        Write-Host "PASS: README badge tracks published GitHub releases."
        return
    }
    $found = [regex]::Match($text, 'Download-([0-9.]+)-').Groups[1].Value
    if ($found -eq $version.Prefix) { Write-Host "PASS: $relative badge is $($version.Prefix)" }
    elseif ($Stamp) {
        Write-Text $relative ([regex]::Replace($text, '(Download-)[0-9.]+(-)', ('${1}' + $version.Prefix + '${2}'), 1))
        Write-Host "PASS: $relative badge stamped to $($version.Prefix)"
    }
    else { Write-Host "FAIL: $relative badge is '$found', expected '$($version.Prefix)' (run tools\CheckVersions.ps1 -Stamp)"; $script:failures++ }
}

Check-Manifest 'src\app.manifest'
Check-Manifest 'native\engine.manifest'
Check-NativeResource
Check-ReadmeBadge
if ($failures -gt 0) { throw "Version check failed with $failures mismatch(es)." }
Write-Host "Version $($version.Prefix) (file $($version.FileVersion)) is consistent everywhere."
