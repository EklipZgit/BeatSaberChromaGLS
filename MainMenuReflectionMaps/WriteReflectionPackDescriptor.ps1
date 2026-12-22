#Requires -Version 7.0
param(
    [string]$Version = "",
    [string]$ReleaseTag = "",
    [string]$BundlePath = (Join-Path (Split-Path -Parent $PSScriptRoot) "ChromaGLS/Settings/ferrofluid-reflections-windows.bundle"),
    [string]$OutputPath = (Join-Path (Split-Path -Parent $PSScriptRoot) "ChromaGLS/Settings/ferrofluid-reflections-pack.json"),
    [string]$VersionPath = (Join-Path $PSScriptRoot "ReflectionPackVersion.txt")
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($Version))
{
    if (-not (Test-Path -LiteralPath $VersionPath -PathType Leaf))
    {
        throw "Reflection pack version file not found: $VersionPath"
    }

    $Version = (Get-Content -LiteralPath $VersionPath -Raw).Trim()
}

if ([string]::IsNullOrWhiteSpace($Version) -or $Version -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$')
{
    throw "Reflection pack version must be a semantic major.minor.patch version; got '$Version'."
}

$Bundle = Get-Item -LiteralPath $BundlePath
$Hash = (Get-FileHash -LiteralPath $Bundle.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
$AssetName = "ChromaGLS-Ferrofluid-Reflections-$Hash.bundle"
$DownloadUrl = ""
if (-not [string]::IsNullOrWhiteSpace($ReleaseTag))
{
    $EncodedTag = [Uri]::EscapeDataString($ReleaseTag)
    $DownloadUrl = "https://github.com/EklipZgit/BeatSaberChromaGLS/releases/download/$EncodedTag/$AssetName"
}

# Local builds have no published asset URL. Tagged standalone reflection pack releases
# use immutable content-hash asset names rather than a moving "latest" URL.
$Descriptor = [ordered]@{
    schemaVersion = "1.0.1"
    version = $Version
    assetName = $AssetName
    sha256 = $Hash
    byteLength = $Bundle.Length
    downloadUrl = $DownloadUrl
}
$Descriptor | ConvertTo-Json | Set-Content -LiteralPath $OutputPath -Encoding utf8NoBOM
Write-Host "Reflection pack descriptor: $OutputPath"
