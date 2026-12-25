#Requires -Version 7.4
[CmdletBinding()]
param(
    [string]$GameDirectory = $env:BEATSABER_1_44_1,
    [string]$OutputDirectory,
    [ValidateRange(30, 900)][int]$TimeoutSeconds = 150,
    [switch]$UseInstalledPlugin,
    [switch]$BuildOnly,
    [switch]$InstallMenu,
    [switch]$MenuSmoke
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$GameDirectory) {
    throw 'Set BEATSABER_1_44_1 or pass -GameDirectory.'
}
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$exe = Join-Path $game 'Beat Saber.exe'
$installed = Join-Path $game 'Plugins/ChromaGLS.dll'
$addon = Join-Path $game 'Plugins/ChromaGLS.LiveTests.dll'
if (!(Test-Path -LiteralPath $exe -PathType Leaf) -or !(Test-Path -LiteralPath $installed -PathType Leaf)) {
    throw 'The 1.44.1 executable and its ChromaGLS installation are required.'
}

function Restore-PluginFile([string]$Backup, [string]$Destination) {
    Copy-Item -LiteralPath $Backup -Destination $Destination -Force
    if ((Get-FileHash -LiteralPath $Backup).Hash -ne (Get-FileHash -LiteralPath $Destination).Hash) {
        throw "Original plugin restore verification failed. Backup is $Backup."
    }
    Remove-Item -LiteralPath $Backup
}

function Remove-LiveTestCompanion([string]$GameRoot) {
    foreach ($relativeDirectory in @('Plugins', 'IPA/Pending/Plugins')) {
        $directory = Join-Path $GameRoot $relativeDirectory
        if (!(Test-Path -LiteralPath $directory -PathType Container)) {
            continue
        }
        foreach ($file in @(Get-ChildItem -LiteralPath $directory -Filter 'ChromaGLS.LiveTests.*' -File -ErrorAction SilentlyContinue)) {
            Remove-Item -LiteralPath $file.FullName -Force
        }
    }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    $plugin = $installed
    if (!$UseInstalledPlugin) {
        & pwsh -NoProfile ./BuildAllVersions.ps1 -Version 1.44.1 -Release -NoDeploy
        if ($LASTEXITCODE -ne 0) {
            throw "Release-1.44.1 build failed ($LASTEXITCODE)."
        }
        $plugin = (Resolve-Path -LiteralPath 'ChromaGLS/bin/Release-1.44.1/net48/ChromaGLS.dll').Path
    }
    & dotnet build ./ChromaGLS.LiveTests/ChromaGLS.LiveTests.csproj -c Release "-p:BeatSaberDir=$game" "-p:ChromaGLSDll=$plugin"
    if ($LASTEXITCODE -ne 0) {
        throw "Live test companion build failed ($LASTEXITCODE)."
    }
    if ($BuildOnly) {
        return
    }

    if (Get-Process -Name 'Beat Saber' -ErrorAction SilentlyContinue) {
        throw 'Close the current Beat Saber session before launching live tests.'
    }
    if ($InstallMenu) {
        Remove-LiveTestCompanion $game
        Copy-Item -LiteralPath './ChromaGLS.LiveTests/bin/Release/net48/ChromaGLS.LiveTests.dll' -Destination $addon -Force
        Write-Host 'Installed the Ferrofluid scenarios mod-menu button. Start Beat Saber to use it.'
        return
    }
    if (!$OutputDirectory) {
        $OutputDirectory = Join-Path (Split-Path -Parent $PSScriptRoot) "Scratch/ferrofluid-live/$(Get-Date -AsUTC -Format 'yyyyMMddTHHmmssfffZ')"
    }
    if (Test-Path -LiteralPath $OutputDirectory) {
        throw "Choose a new output directory. $OutputDirectory already exists."
    }
    $output = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
    $result = Join-Path $output 'result.tsv'
    $backup = Join-Path $output 'original-ChromaGLS.dll'
    $gameProcess = $null
    $restorePlugin = $false
    try {
        if (!$UseInstalledPlugin) {
            Copy-Item -LiteralPath $installed -Destination $backup
            $restorePlugin = $true
            Copy-Item -LiteralPath $plugin -Destination $installed -Force
        }
        Remove-LiveTestCompanion $game
        Copy-Item -LiteralPath './ChromaGLS.LiveTests/bin/Release/net48/ChromaGLS.LiveTests.dll' -Destination $addon -Force
        Write-Host "Live results directory $output"
        $launch = @{
            FilePath = $exe
            WorkingDirectory = $game
            PassThru = $true
            WindowStyle = 'Hidden'
            ArgumentList = ('--no-yeet -vrmode oculus fpfc -logFile "{0}"' -f (Join-Path $output 'player.log'))
            Environment = @{
                SteamAppId = '620980'
                SteamGameId = '620980'
                SteamOverlayGameId = '620980'
                CHROMAGLS_LIVE_TESTS = $output
                CHROMAGLS_LIVE_MENU_SMOKE = $(if ($MenuSmoke) { '1' } else { '0' })
            }
        }
        $gameProcess = Start-Process @launch
        if (!$gameProcess.WaitForExit($TimeoutSeconds * 1000)) {
            throw "Timed out after $TimeoutSeconds seconds. See $output."
        }
        if (!(Test-Path -LiteralPath $result -PathType Leaf)) {
            throw "The test companion produced no result. See $output."
        }
        $rows = @(Import-Csv -LiteralPath $result -Delimiter ([char]9))
        $rows | Format-Table -AutoSize
        $expectedRows = 26
        if ($MenuSmoke) {
            $expectedRows = 2
            if (!(Test-Path -LiteralPath (Join-Path $output 'menu-smoke.txt') -PathType Leaf)) {
                throw "The menu smoke check did not reach the bound scenario button. See $output."
            }
        }
        if ($gameProcess.ExitCode -ne 0 -or $rows.Count -ne $expectedRows -or @($rows | Where-Object Status -ne 'PASS').Count) {
            throw "Live ferrofluid suite failed. See $output."
        }
    }
    finally {
        if ($null -ne $gameProcess -and !$gameProcess.HasExited) {
            $gameProcess.Kill()
            $gameProcess.WaitForExit()
        }
        try {
            Remove-LiveTestCompanion $game
        }
        finally {
            if ($restorePlugin) {
                Restore-PluginFile $backup $installed
            }
        }
    }
}
finally {
    Pop-Location
}
