#Requires -Version 7.0
<#
.SYNOPSIS
    Installs or restores the matching Unity player for a Beat Saber installation.

.DESCRIPTION
    Installs the exact-version Unity Development Player for native engine diagnostics, or restores
    the saved production player files from a previous Development Player installation. The game
    directory is resolved from the matching BEATSABER_<version> environment variable unless
    -GameDirectory is supplied.

.PARAMETER Player
    Selects whether to install the Development player or restore the Production player.

.PARAMETER Version
    Beat Saber version whose BEATSABER_<version> environment variable supplies the installation root.
    Defaults to 1.44.1.

.PARAMETER GameDirectory
    Explicit Beat Saber installation root. Overrides the versioned environment variable lookup.

.PARAMETER UnityEditorPath
    Optional exact-version Unity.exe path used when installing the Development player.

.PARAMETER CheckOnly
    Validates the Development player installation inputs without changing the installation.

.EXAMPLE
    pwsh ./Change-BeatSaberUnityPlayer.ps1 -Player Development

    Installs the Development Player into the Beat Saber 1.44.1 installation resolved from
    BEATSABER_1_44_1.

.EXAMPLE
    pwsh ./Change-BeatSaberUnityPlayer.ps1 -Player Production -Version 1.40.8

    Restores the saved production player for the Beat Saber 1.40.8 installation resolved from
    BEATSABER_1_40_8.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory, Position = 0)]
    [ValidateSet('Production', 'Development')]
    [string]$Player,

    [ValidateSet('1.29.1', '1.34.2', '1.37.1', '1.40.8', '1.42.1', '1.44.1', '1.44.2')]
    [string]$Version = '1.44.1',

    [string]$GameDirectory,

    [string]$UnityEditorPath,

    [switch]$CheckOnly
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'Scripts/BeatSaberDevelopmentPlayer.ps1')
Invoke-BeatSaberUnityPlayerChange `
    -Player $Player `
    -Version $Version `
    -GameDirectory $GameDirectory `
    -UnityEditorPath $UnityEditorPath `
    -CheckOnly:$CheckOnly
