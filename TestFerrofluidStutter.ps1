#Requires -Version 7.0
<#
.SYNOPSIS
    Run the repeatable dynamic ferrofluid stutter & worst-case frame-time benchmark in Beat Saber 1.44.1 FPFC.

.DESCRIPTION
    Exercises seven repeatable dynamic interaction scenarios (cold first grab of sphere and cube,
    wall-bounce-to-camera sweeps for ferro and plain spheres, high-speed 22 m/s cylinder wall ride,
    16 RPS spinning cube wall ride, and simultaneous all-4 close-up chaos) and prints per-scenario
    frame-time, GPU, CPU, physics, and GC allocation summaries (with optional baseline diff).
#>
param(
    [string]$GameDirectory = $env:BEATSABER_1_44_1,
    [string]$OutputDirectory = '',
    [string]$BaselinePath = '',
    [switch]$SkipBuild,
    [int]$TimeoutSeconds = 180
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($GameDirectory))
{
    throw 'GameDirectory is empty and BEATSABER_1_44_1 is not set; pass -GameDirectory explicitly.'
}

$gameDir = (Resolve-Path -LiteralPath $GameDirectory).Path
$gameExe = Join-Path $gameDir 'Beat Saber.exe'
if (-not (Test-Path -LiteralPath $gameExe -PathType Leaf))
{
    throw "Beat Saber executable not found at '$gameExe'."
}

$existing = Get-Process -Name 'Beat Saber' -ErrorAction SilentlyContinue
if ($existing)
{
    throw 'Beat Saber is already running. Close it before running the stutter benchmark.'
}

$competing = @(Get-Process -Name 'ChroMapper', 'Unity', 'qrenderdoc' -ErrorAction SilentlyContinue)
if ($competing.Count -gt 0)
{
    $names = ($competing | ForEach-Object { "$($_.Name) (PID $($_.Id))" }) -join ', '
    Write-Warning "GPU/CPU-heavy process(es) currently running: $names. Frame timings and spikes may reflect background contention; close them for clean benchmark numbers."
}

if ([string]::IsNullOrWhiteSpace($OutputDirectory))
{
    $stamp = Get-Date -Format 'yyyy-MM-ddTHH-mm-ss'
    $OutputDirectory = Join-Path $PSScriptRoot "TestResults/stutter/$stamp"
}

New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$OutputDirectory = (Resolve-Path -LiteralPath $OutputDirectory).Path

if (-not $SkipBuild)
{
    & (Join-Path $PSScriptRoot 'BuildAllVersions.ps1') -Version 1.44.1 -FerrofluidTweaks
}

$pluginDll = Join-Path $gameDir 'Plugins/ChromaGLS.dll'
if (-not (Test-Path -LiteralPath $pluginDll -PathType Leaf))
{
    throw "Deployed plugin not found at '$pluginDll'. Run without -SkipBuild to build and deploy a -FerrofluidTweaks build."
}

$dllText = [System.Text.Encoding]::ASCII.GetString([System.IO.File]::ReadAllBytes($pluginDll))
if (-not $dllText.Contains('FerrofluidStutterProfiler'))
{
    throw "Deployed '$pluginDll' was built without -FerrofluidTweaks (missing FerrofluidStutterProfiler). Rebuild with 'pwsh ./BuildAllVersions.ps1 -Version 1.44.1 -FerrofluidTweaks' or omit -SkipBuild."
}

foreach ($stale in @('stutter-done.txt', 'stutter-ready.txt', 'stutter-hold.txt'))
{
    $p = Join-Path $OutputDirectory $stale
    if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force }
}

$startInfo = [System.Diagnostics.ProcessStartInfo]::new()
$startInfo.FileName = $gameExe
$startInfo.WorkingDirectory = $gameDir
$startInfo.UseShellExecute = $false
foreach ($arg in @('--no-yeet', '-vrmode', 'oculus', 'fpfc'))
{
    $startInfo.ArgumentList.Add($arg)
}

$startInfo.Environment['SteamAppId'] = '620980'
$startInfo.Environment['SteamOverlayGameId'] = '620980'
$startInfo.Environment['SteamGameId'] = '620980'
$startInfo.Environment['CHROMAGLS_STUTTER_OUTPUT'] = $OutputDirectory

Write-Host "Running ferrofluid dynamic stutter suite -> $OutputDirectory"
$proc = [System.Diagnostics.Process]::Start($startInfo)
if (-not $proc.WaitForExit($TimeoutSeconds * 1000))
{
    throw "Beat Saber stutter run exceeded ${TimeoutSeconds}s timeout. Close Beat Saber and inspect Logs/_latest.log."
}

$profilePath = Join-Path $OutputDirectory 'stutter-profile.json'
if (-not (Test-Path -LiteralPath $profilePath -PathType Leaf))
{
    throw "Expected stutter profile not found at '$profilePath'."
}

function Get-Percentile([double[]]$Values, [double]$Fraction)
{
    if ($Values.Length -eq 0) { return [double]::NaN }
    $sorted = [double[]]$Values.Clone()
    [Array]::Sort($sorted)
    $index = [Math]::Max(0, [Math]::Min($sorted.Length - 1, [int][Math]::Ceiling($Fraction * $sorted.Length) - 1))
    return $sorted[$index]
}

function Summarize-Report([string]$Path)
{
    $doc = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
    $map = [ordered]@{}
    foreach ($sc in $doc.scenarios)
    {
        $frames = @($sc.frames)
        $dts = [double[]]@($frames | ForEach-Object { [double]$_.dt })
        $gpus = [double[]]@($frames | Where-Object { [double]$_.gpu -gt 0 } | ForEach-Object { [double]$_.gpu })
        $mains = [double[]]@($frames | Where-Object { [double]$_.main -ge 0 } | ForEach-Object { [double]$_.main })
        $physs = [double[]]@($frames | ForEach-Object { [double]$_.phys })
        $physxs = [double[]]@($frames | ForEach-Object { [double]$_.physx })
        $subs = [int[]]@($frames | ForEach-Object { [int]$_.psub })
        $gcbs = [double[]]@($frames | ForEach-Object { [double]$_.gcb })
        $gc0 = 0
        foreach ($f in $frames) { $gc0 += [int]$f.gc[0] }
        $map[$sc.name] = [pscustomobject]@{
            Name = $sc.name
            Frames = $frames.Count
            DtMed = Get-Percentile $dts 0.50
            DtP99 = Get-Percentile $dts 0.99
            DtMax = ($dts | Measure-Object -Maximum).Maximum
            GpuMed = Get-Percentile $gpus 0.50
            GpuP95 = Get-Percentile $gpus 0.95
            GpuMax = ($gpus | Measure-Object -Maximum).Maximum
            MainMax = ($mains | Measure-Object -Maximum).Maximum
            PhysMax = ($physs | Measure-Object -Maximum).Maximum
            PhysXMax = ($physxs | Measure-Object -Maximum).Maximum
            SubMax = ($subs | Measure-Object -Maximum).Maximum
            Gc0 = $gc0
            GcbMed = Get-Percentile $gcbs 0.50
        }
    }

    return $map
}

$current = Summarize-Report $profilePath
$baseline = $null
if (-not [string]::IsNullOrWhiteSpace($BaselinePath) -and (Test-Path -LiteralPath $BaselinePath -PathType Leaf))
{
    $baseline = Summarize-Report $BaselinePath
}

Write-Host ''
if ($baseline)
{
    Write-Host ("{0,-38} {1,7} {2,7} {3,7} {4,7} {5,7} {6,7} {7,7}" -f 'Scenario', 'GpuMed', 'dMed', 'GpuMax', 'dMax', 'PhysMx', 'dPhys', 'DtP99')
    foreach ($name in $current.Keys)
    {
        $c = $current[$name]
        if ($baseline.Contains($name))
        {
            $b = $baseline[$name]
            Write-Host ("{0,-38} {1,7:F2} {2,7:+0.00;-0.00;0.00} {3,7:F2} {4,7:+0.00;-0.00;0.00} {5,7:F2} {6,7:+0.00;-0.00;0.00} {7,7:F2}" -f `
                $name, $c.GpuMed, ($c.GpuMed - $b.GpuMed), $c.GpuMax, ($c.GpuMax - $b.GpuMax), $c.PhysMax, ($c.PhysMax - $b.PhysMax), $c.DtP99)
        }
        else
        {
            Write-Host ("{0,-38} {1,7:F2} {2,7} {3,7:F2} {4,7} {5,7:F2} {6,7} {7,7:F2}" -f `
                $name, $c.GpuMed, '-', $c.GpuMax, '-', $c.PhysMax, '-', $c.DtP99)
        }
    }
}
else
{
    Write-Host ("{0,-38} {1,6} {2,6} {3,6} {4,6} {5,6} {6,6} {7,6} {8,4} {9,7}" -f 'Scenario', 'DtMed', 'DtP99', 'DtMax', 'GpuMd', 'Gpu95', 'GpuMx', 'PhyMx', 'Sub', 'GcbMed')
    foreach ($name in $current.Keys)
    {
        $c = $current[$name]
        Write-Host ("{0,-38} {1,6:F2} {2,6:F2} {3,6:F2} {4,6:F2} {5,6:F2} {6,6:F2} {7,6:F2} {8,4} {9,7:F0}" -f `
            $name, $c.DtMed, $c.DtP99, $c.DtMax, $c.GpuMed, $c.GpuP95, $c.GpuMax, $c.PhysMax, $c.SubMax, $c.GcbMed)
    }
}

Write-Host ''
Write-Host "Profile saved: $profilePath"
