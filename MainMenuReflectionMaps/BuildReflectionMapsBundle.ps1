#Requires -Version 7.0
param(
    [string]$UnityEditorPath,
    [string]$ReleaseTag = "",
    [switch]$Force,
    [switch]$VerifyOnly,
    [switch]$DeployToGame,
    [string]$GameVersion = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

if ($DeployToGame -and $VerifyOnly)
{
    throw "-DeployToGame cannot be combined with -VerifyOnly."
}

$ProjectPath = $PSScriptRoot
$RepoRoot = Split-Path -Parent $PSScriptRoot
$OutputPath = Join-Path $RepoRoot "ChromaGLS/Settings/ferrofluid-reflections-windows.bundle"
$HashManifestPath = $OutputPath + ".sources.sha256"
$ReflectionDescriptorPath = Join-Path $RepoRoot "ChromaGLS/Settings/ferrofluid-reflections-pack.json"
$DescriptorWriterPath = Join-Path $PSScriptRoot "WriteReflectionPackDescriptor.ps1"
$ReflectionPackVersionPath = Join-Path $PSScriptRoot "ReflectionPackVersion.txt"

function Deploy-ReflectionPackToGames
{
    $Descriptor = Get-Content -LiteralPath $ReflectionDescriptorPath -Raw | ConvertFrom-Json
    $Targets = @()
    if (-not [string]::IsNullOrWhiteSpace($GameVersion))
    {
        $EnvironmentName = "BEATSABER_" + ($GameVersion -replace '\.', '_')
        $BeatSaberDir = [Environment]::GetEnvironmentVariable($EnvironmentName)
        if ([string]::IsNullOrWhiteSpace($BeatSaberDir) -or -not (Test-Path -LiteralPath $BeatSaberDir -PathType Container))
        {
            throw "Beat Saber $GameVersion directory is unavailable through $EnvironmentName."
        }

        $Targets += [pscustomobject]@{ Name = $EnvironmentName; Path = $BeatSaberDir }
    }
    else
    {
        $Targets = @(Get-ChildItem Env:BEATSABER_* -ErrorAction SilentlyContinue |
            Where-Object { Test-Path -LiteralPath $_.Value -PathType Container } |
            Sort-Object -Property Name |
            ForEach-Object { [pscustomobject]@{ Name = $_.Name; Path = $_.Value } })
        if ($Targets.Count -eq 0)
        {
            throw "No BEATSABER_* environment variables point to existing Beat Saber directories."
        }
    }

    foreach ($Target in $Targets)
    {
        $InstallDirectory = Join-Path $Target.Path "UserData/ChromaGLS/Ferrofluid"
        New-Item -ItemType Directory -Path $InstallDirectory -Force | Out-Null
        $BundleDestination = Join-Path $InstallDirectory $Descriptor.assetName
        Copy-Item -LiteralPath $OutputPath -Destination $BundleDestination -Force
        $InstalledDescriptor = [ordered]@{
            schemaVersion = 1
            version = [string]$Descriptor.version
            assetName = [string]$Descriptor.assetName
            sha256 = ([string]$Descriptor.sha256).ToLowerInvariant()
            byteLength = [int64]$Descriptor.byteLength
            downloadUrl = ""
            localBuild = $true
        }
        $InstalledPath = Join-Path $InstallDirectory "installed-reflection-pack.json"
        $InstalledJson = $InstalledDescriptor | ConvertTo-Json
        [System.IO.File]::WriteAllText($InstalledPath, $InstalledJson, [System.Text.UTF8Encoding]::new($false))
        Write-Host "Deployed ferrofluid reflections to $($Target.Path): $($Descriptor.assetName)" -ForegroundColor Green
    }
}
$SourceInputs = @(
    [pscustomobject]@{ Key = "bundle-launcher"; Path = $PSCommandPath },
    [pscustomobject]@{ Key = "bundle-builder"; Path = (Join-Path $ProjectPath "Assets/Editor/BuildMainMenuReflectionMapsBundle.cs") },
    [pscustomobject]@{ Key = "descriptor-writer"; Path = $DescriptorWriterPath },
    [pscustomobject]@{ Key = "reflection-pack-version"; Path = $ReflectionPackVersionPath },
    [pscustomobject]@{ Key = "packages"; Path = (Join-Path $ProjectPath "Packages/manifest.json") },
    [pscustomobject]@{ Key = "unity-version"; Path = (Join-Path $ProjectPath "ProjectSettings/ProjectVersion.txt") },
    [pscustomobject]@{ Key = "player-settings"; Path = (Join-Path $ProjectPath "ProjectSettings/ProjectSettings.asset") },
    [pscustomobject]@{ Key = "room-reflections-metadata"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflections/capture-metadata.json") },
    [pscustomobject]@{ Key = "floor-feet-capture"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflections/floor-feet.exr") },
    [pscustomobject]@{ Key = "room-reflection-on-0"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflections/on-0-positiveX.exr") },
    [pscustomobject]@{ Key = "room-reflection-on-1"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflections/on-1-negativeX.exr") },
    [pscustomobject]@{ Key = "room-reflection-on-2"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflections/on-2-positiveY.exr") },
    [pscustomobject]@{ Key = "room-reflection-on-3"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflections/on-3-negativeY.exr") },
    [pscustomobject]@{ Key = "room-reflection-on-4"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflections/on-4-positiveZ.exr") },
    [pscustomobject]@{ Key = "room-reflection-on-5"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflections/on-5-negativeZ.exr") },
    [pscustomobject]@{ Key = "room-reflection-off-0"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflections/off-0-positiveX.exr") },
    [pscustomobject]@{ Key = "room-reflection-off-1"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflections/off-1-negativeX.exr") },
    [pscustomobject]@{ Key = "room-reflection-off-2"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflections/off-2-positiveY.exr") },
    [pscustomobject]@{ Key = "room-reflection-off-3"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflections/off-3-negativeY.exr") },
    [pscustomobject]@{ Key = "room-reflection-off-4"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflections/off-4-positiveZ.exr") },
    [pscustomobject]@{ Key = "room-reflection-off-5"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflections/off-5-negativeZ.exr") },
    [pscustomobject]@{ Key = "room-reflections-high-metadata"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflectionsHigh/capture-metadata.json") },
    [pscustomobject]@{ Key = "floor-feet-high-capture"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflectionsHigh/floor-feet.exr") },
    [pscustomobject]@{ Key = "room-reflection-high-on-0"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflectionsHigh/on-0-positiveX.exr") },
    [pscustomobject]@{ Key = "room-reflection-high-on-1"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflectionsHigh/on-1-negativeX.exr") },
    [pscustomobject]@{ Key = "room-reflection-high-on-2"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflectionsHigh/on-2-positiveY.exr") },
    [pscustomobject]@{ Key = "room-reflection-high-on-3"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflectionsHigh/on-3-negativeY.exr") },
    [pscustomobject]@{ Key = "room-reflection-high-on-4"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflectionsHigh/on-4-positiveZ.exr") },
    [pscustomobject]@{ Key = "room-reflection-high-on-5"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflectionsHigh/on-5-negativeZ.exr") },
    [pscustomobject]@{ Key = "room-reflection-high-off-0"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflectionsHigh/off-0-positiveX.exr") },
    [pscustomobject]@{ Key = "room-reflection-high-off-1"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflectionsHigh/off-1-negativeX.exr") },
    [pscustomobject]@{ Key = "room-reflection-high-off-2"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflectionsHigh/off-2-positiveY.exr") },
    [pscustomobject]@{ Key = "room-reflection-high-off-3"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflectionsHigh/off-3-negativeY.exr") },
    [pscustomobject]@{ Key = "room-reflection-high-off-4"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflectionsHigh/off-4-positiveZ.exr") },
    [pscustomobject]@{ Key = "room-reflection-high-off-5"; Path = (Join-Path $ProjectPath "SourceTextures/RoomReflectionsHigh/off-5-negativeZ.exr") }
)

$ExpectedHashes = @{}
if (Test-Path -LiteralPath $HashManifestPath -PathType Leaf)
{
    foreach ($Line in Get-Content -LiteralPath $HashManifestPath)
    {
        $Parts = $Line -split " ", 2
        if ($Parts.Count -eq 2)
        {
            $ExpectedHashes[$Parts[0]] = $Parts[1]
        }
    }
}

$CurrentHashes = @()
$MismatchReasons = @()
foreach ($SourceInput in $SourceInputs)
{
    if (-not (Test-Path -LiteralPath $SourceInput.Path -PathType Leaf))
    {
        throw "Required ferrofluid reflections source not found: $($SourceInput.Path)"
    }

    $Hash = (Get-FileHash -LiteralPath $SourceInput.Path -Algorithm SHA256).Hash
    $CurrentHashes += "$($SourceInput.Key) $Hash"
    if (-not $ExpectedHashes.ContainsKey($SourceInput.Key) -or $ExpectedHashes[$SourceInput.Key] -ne $Hash)
    {
        $MismatchReasons += "$($SourceInput.Key): source changed or has no recorded hash"
    }
}

if (-not (Test-Path -LiteralPath $OutputPath -PathType Leaf))
{
    $MismatchReasons += "reflections bundle file is missing: $OutputPath"
}
else
{
    $BundleHash = (Get-FileHash -LiteralPath $OutputPath -Algorithm SHA256).Hash
    if (-not $ExpectedHashes.ContainsKey("reflections-bundle") -or
        $ExpectedHashes["reflections-bundle"] -ne $BundleHash)
    {
        $MismatchReasons += "reflections bundle changed or has no recorded hash"
    }
}

if (-not (Test-Path -LiteralPath $ReflectionDescriptorPath -PathType Leaf))
{
    $MismatchReasons += "reflection pack descriptor is missing: $ReflectionDescriptorPath"
}
elseif (Test-Path -LiteralPath $OutputPath -PathType Leaf)
{
    $Descriptor = Get-Content -LiteralPath $ReflectionDescriptorPath -Raw | ConvertFrom-Json
    $ExpectedVersion = (Get-Content -LiteralPath $ReflectionPackVersionPath -Raw).Trim()
    $ReflectionHash = (Get-FileHash -LiteralPath $OutputPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $DescriptorVersion = $null
    if ($Descriptor.PSObject.Properties["version"] -ne $null)
    {
        $DescriptorVersion = $Descriptor.version
    }

    if ($Descriptor.schemaVersion -ne 1 -or
        $DescriptorVersion -ne $ExpectedVersion -or
        $Descriptor.sha256 -ne $ReflectionHash -or
        $Descriptor.assetName -ne "ChromaGLS-Ferrofluid-Reflections-$ReflectionHash.bundle" -or
        $Descriptor.byteLength -ne (Get-Item -LiteralPath $OutputPath).Length)
    {
        $MismatchReasons += "reflection pack descriptor does not match the bundle and version"
    }
}

if ($VerifyOnly)
{
    if ($MismatchReasons.Count -gt 0)
    {
        throw "Ferrofluid reflections bundle needs rebuilding:`n$($MismatchReasons -join "`n")`nRun pwsh ./MainMenuReflectionMaps/BuildReflectionMapsBundle.ps1 with Unity installed."
    }

    Write-Host "Ferrofluid reflections bundle verified: $OutputPath" -ForegroundColor Green
    return
}
if (-not $Force -and $MismatchReasons.Count -eq 0)
{
    & $DescriptorWriterPath -ReleaseTag $ReleaseTag
    Write-Host "Ferrofluid reflections bundle is up to date: $OutputPath" -ForegroundColor Green
    if ($DeployToGame)
    {
        Deploy-ReflectionPackToGames
    }

    return
}

if ([string]::IsNullOrWhiteSpace($UnityEditorPath))
{
    # Follow the project upgrade instead of reopening it in an older editor and reimporting its assets.
    $VersionPath = Join-Path $ProjectPath "ProjectSettings/ProjectVersion.txt"
    $VersionLine = Get-Content -LiteralPath $VersionPath | Where-Object { $_ -match '^m_EditorVersion:' } | Select-Object -First 1
    if ($VersionLine -notmatch '^m_EditorVersion:\s*(\S+)\s*$')
    {
        throw "Cannot determine the Unity editor version from $VersionPath. Pass -UnityEditorPath explicitly."
    }

    $EditorVersion = $Matches[1]
    if ($IsWindows)
    {
        $EditorRoot = Join-Path $env:ProgramFiles "Unity/Hub/Editor"
        $EditorExecutable = "Editor/Unity.exe"
    }
    elseif ($IsMacOS)
    {
        $EditorRoot = "/Applications/Unity/Hub/Editor"
        $EditorExecutable = "Unity.app/Contents/MacOS/Unity"
    }
    else
    {
        $EditorRoot = Join-Path $HOME "Unity/Hub/Editor"
        $EditorExecutable = "Editor/Unity"
    }

    $UnityEditorPath = Join-Path (Join-Path $EditorRoot $EditorVersion) $EditorExecutable
}

if (-not (Test-Path -LiteralPath $UnityEditorPath -PathType Leaf))
{
    throw "Unity editor not found: $UnityEditorPath"
}

Write-Host "Building ferrofluid reflections bundle with: $UnityEditorPath"
$LogDirectory = Join-Path $ProjectPath "Logs"
$LogPath = Join-Path $LogDirectory "mainmenu-reflection-maps-bundle-build.log"
New-Item -ItemType Directory -Path $LogDirectory -Force | Out-Null
# ArgumentList preserves paths containing spaces on both Windows and Linux, and WaitForExit waits for Unity's GUI executable too.
$StartInfo = [System.Diagnostics.ProcessStartInfo]::new()
$StartInfo.FileName = $UnityEditorPath
$StartInfo.UseShellExecute = $false
$StartInfo.CreateNoWindow = $true
foreach ($Argument in @(
    "-batchmode", "-quit", "-nographics",
    "-projectPath", $ProjectPath,
    "-buildTarget", "StandaloneWindows64",
    "-executeMethod", "ChromaGLS.MainMenuReflectionMaps.BuildMainMenuReflectionMapsBundle.BuildWindows",
    "-logFile", $LogPath))
{
    $StartInfo.ArgumentList.Add($Argument)
}

$UnityProcess = [System.Diagnostics.Process]::Start($StartInfo)
try
{
    $UnityProcess.WaitForExit()
    if ($UnityProcess.ExitCode -ne 0)
    {
        Get-Content -LiteralPath $LogPath -Tail 120 -ErrorAction SilentlyContinue
        throw "Unity failed to build the ferrofluid reflections bundle with exit code $($UnityProcess.ExitCode)."
    }
}
finally
{
    $UnityProcess.Dispose()
}

if (-not (Test-Path -LiteralPath $OutputPath -PathType Leaf))
{
    Get-Content -LiteralPath $LogPath -Tail 120
    throw "Unity exited without producing the ferrofluid reflections bundle: $OutputPath"
}

# This stamp is a local incremental-build cache. Publishing derives the release asset name directly from the bundle content hash.
$BundleHash = (Get-FileHash -LiteralPath $OutputPath -Algorithm SHA256).Hash
@($CurrentHashes; "reflections-bundle $BundleHash") | Set-Content -LiteralPath $HashManifestPath -Encoding utf8NoBOM
& $DescriptorWriterPath -ReleaseTag $ReleaseTag
Write-Host "Built ferrofluid reflections bundle: $OutputPath" -ForegroundColor Green
if ($DeployToGame)
{
    Deploy-ReflectionPackToGames
}
