# Dot-source this file:  . .\tools\Get-Version.ps1
# Get-SeamlessMiceVersion reads the single version source of truth
# (<VersionPrefix> in Directory.Build.props) used by the build, the packaging
# scripts and tools\CheckVersions.ps1.
function Get-SeamlessMiceVersion {
    param([Parameter(Mandatory = $true)][string]$Root)
    $propsPath = Join-Path $Root 'Directory.Build.props'
    $text = [IO.File]::ReadAllText($propsPath)
    $match = [regex]::Match($text, '<VersionPrefix>([^<]+)</VersionPrefix>')
    if (-not $match.Success) { throw "VersionPrefix was not found in $propsPath" }
    $prefix = $match.Groups[1].Value.Trim()
    if ($prefix -notmatch '^\d+(\.\d+){1,3}$') { throw "VersionPrefix '$prefix' is not a numeric version." }
    $fileVersion = if (($prefix -split '\.').Count -eq 3) { $prefix + '.0' } else { $prefix }
    [pscustomobject]@{ Prefix = $prefix; FileVersion = $fileVersion }
}
