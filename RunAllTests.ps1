#Requires -Version 7.0
<#
.SYNOPSIS
    Builds ChromaGLS and runs the managed suite and the Unity ferrofluid regressions.

.DESCRIPTION
    ChromaGLS.Tests is a self-running net48 exe because only Unity's bundled Mono can host the game's
    MonoMod detours: net8 crashes MonoMod's self-test and desktop net48 cannot load CustomJSONData's
    default interface members. BuildAllVersions.ps1 runs once for the matrix so the tested plugin and
    embedded ferrofluid bundle always match the current sources, then the versioned ChromaGLS.Tests.exe
    hosts execute in parallel from their own configuration output directories.

    MonoBleedingEdge can crash during process teardown after results are written, so each entry's
    pass/fail comes from the freshly written TestResult.xml rather than the mono exit code.

    An unfiltered Release-1.44.1 run also launches the cube contact, landing, and surface-motion regressions in Unity.
    This uses the editor version configured by the Ferrofluid.Unity project and overlaps the managed test runs.

.PARAMETER Version
    Specific Beat Saber version to test. If omitted, all supported versions are tested except 1.44.2,
    whose current installation lacks required mod dependencies.

.PARAMETER MonoPath
    Path to a Unity editor's bundled mono executable. Defaults to the newest Unity Hub editor's
    MonoBleedingEdge runtime.

.PARAMETER UnityEditorPath
    Optional path to the Unity editor used for the ferrofluid regressions.

.PARAMETER Test
    Optional NUnitLite --test filter: a comma-separated list of fully qualified test names.

.PARAMETER FerrofluidTweaks
    Build and test the Debug configuration with the ferrofluid tweak features enabled.
#>
param(
    [ValidateSet("1.29.1", "1.34.2", "1.37.1", "1.40.8", "1.42.1", "1.44.1", "1.44.2")]
    [string]$Version = $null,

    [string]$MonoPath = $null,

    [string]$Test = $null,

    # Compile only: forwards -NoDeploy to BuildAllVersions.ps1 so nothing installs into the game.
    [switch]$NoDeploy,

    [switch]$FerrofluidTweaks,

    [string]$UnityEditorPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$BuildScript = Join-Path $PSScriptRoot "BuildAllVersions.ps1"
$SupportedVersions = @("1.29.1", "1.34.2", "1.37.1", "1.40.8", "1.42.1", "1.44.1", "1.44.2")
$VersionsToTest = if ($Version) {
    @($Version)
}
else {
    $SupportedVersions | Where-Object { $_ -ne "1.44.2" }
}

if ([string]::IsNullOrWhiteSpace($MonoPath)) {
    $hubRoot = Join-Path $env:ProgramFiles "Unity\Hub\Editor"
    $MonoPath = Get-ChildItem -LiteralPath $hubRoot -Directory -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending |
        ForEach-Object { Join-Path $_.FullName "Editor\Data\MonoBleedingEdge\bin\mono.exe" } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
        Select-Object -First 1
}
if ([string]::IsNullOrWhiteSpace($MonoPath) -or -not (Test-Path -LiteralPath $MonoPath -PathType Leaf)) {
    Write-Error "No Unity Hub editor with a MonoBleedingEdge runtime found; pass -MonoPath explicitly."
    exit 1
}
Write-Host "Test host: $MonoPath" -ForegroundColor DarkGray

$SuccessfulTests = @()
$FailedTests = @()
$missingConfigurations = @()
$buildableVersions = @()

foreach ($ver in $VersionsToTest) {
    $envVarName = "BEATSABER_" + $ver.Replace(".", "_")
    $beatSaberDir = [Environment]::GetEnvironmentVariable($envVarName, "Process")
    $configuration = if ($FerrofluidTweaks) { "Debug-$ver" } else { "Release-$ver" }

    # A missing installation or dependency is a failed matrix entry rather than a silent skip.
    if ([string]::IsNullOrWhiteSpace($beatSaberDir) -or -not (Test-Path -LiteralPath $beatSaberDir -PathType Container)) {
        Write-Host "[$configuration] Missing or invalid $envVarName." -ForegroundColor Red
        $missingConfigurations += $configuration
    }
    else {
        $buildableVersions += $ver
    }
}

if ($buildableVersions.Count -eq 0) {
    $FailedTests += $missingConfigurations
}
else {
    $buildInvocations = @()
    if ($missingConfigurations.Count -eq 0) {
        $arguments = @('-NoProfile', '-File', $BuildScript)
        if ($Version) {
            $arguments += @('-Version', $Version)
        }
        $buildInvocations += ,@($arguments)
    }
    else {
        # BuildAllVersions cannot build an arbitrary subset, so only this already-invalid matrix falls back to per-version invocations.
        foreach ($ver in $buildableVersions) {
            $buildInvocations += ,@(@('-NoProfile', '-File', $BuildScript, '-Version', $ver))
        }
    }

    $buildOutputParts = @()
    $buildExitCodes = @()
    foreach ($arguments in $buildInvocations) {
        if ($FerrofluidTweaks) {
            $arguments += '-FerrofluidTweaks'
        }
        else {
            $arguments += '-Release'
        }
        if ($NoDeploy) {
            $arguments += '-NoDeploy'
            $arguments += '-SkipZip'
        }

        Write-Host ""
        Write-Host "=== Building ChromaGLS matrix ===" -ForegroundColor Cyan
        $output = & pwsh @arguments 2>&1 | Out-String
        $buildOutputParts += $output
        $buildExitCodes += $LASTEXITCODE
        Write-Host $output.TrimEnd()
    }

    $buildOutput = $buildOutputParts -join "`n"
    $failedBuildConfigurations = @()
    foreach ($match in [regex]::Matches($buildOutput, '(?m)^Failed:\s*(.+)$')) {
        $failedBuildConfigurations += $match.Groups[1].Value.Split(',') | ForEach-Object { $_.Trim() }
    }
    if (@($buildExitCodes | Where-Object { $_ -ne 0 }).Count -gt 0 -and $failedBuildConfigurations.Count -eq 0) {
        # Bundle or environment failures happen before the build summary; fail the requested configurations explicitly.
        $failedBuildConfigurations = @($buildableVersions | ForEach-Object {
            if ($FerrofluidTweaks) { "Debug-$_" } else { "Release-$_" }
        })
    }

    $unityProcess = $null
    $unityStdoutPath = $null
    $unityStderrPath = $null
    $runUnity = -not $FerrofluidTweaks -and
        $VersionsToTest -contains "1.44.1" -and
        [string]::IsNullOrWhiteSpace($Test) -and
        $failedBuildConfigurations -notcontains "Release-1.44.1" -and
        $missingConfigurations -notcontains "Release-1.44.1"
    if ($runUnity) {
        Write-Host ""
        Write-Host "=== Testing ferrofluid contact, landing, and surface motion in Unity ===" -ForegroundColor Cyan
        $validations = "FerrofluidCubeFloorSteeringValidation.RunContactResponse,FerrofluidCubeLandingValidation,FerrofluidCubeSurfaceMotionValidation"
        $unityInvocation = @(
            '-NoProfile',
            '-File', (Join-Path $PSScriptRoot "RunUnityValidation.ps1"),
            '-Validation', $validations
        )
        if (-not [string]::IsNullOrWhiteSpace($UnityEditorPath)) {
            $unityInvocation += @('-UnityEditorPath', $UnityEditorPath)
        }

        $unityStdoutPath = Join-Path $env:TEMP ("chromagls-unity-" + [guid]::NewGuid().ToString('N') + ".stdout.log")
        $unityStderrPath = Join-Path $env:TEMP ("chromagls-unity-" + [guid]::NewGuid().ToString('N') + ".stderr.log")
        $unityProcess = Start-Process `
            -FilePath "pwsh" `
            -ArgumentList $unityInvocation `
            -WorkingDirectory $PSScriptRoot `
            -RedirectStandardOutput $unityStdoutPath `
            -RedirectStandardError $unityStderrPath `
            -NoNewWindow `
            -PassThru
    }

    $runItems = @()
    foreach ($ver in $buildableVersions) {
        $configuration = if ($FerrofluidTweaks) { "Debug-$ver" } else { "Release-$ver" }
        if ($failedBuildConfigurations -contains $configuration) {
            continue
        }

        $testDir = Join-Path $PSScriptRoot "ChromaGLS.Tests\bin\$configuration\net48"
        $testExe = Join-Path $testDir "ChromaGLS.Tests.exe"
        $resultsPath = Join-Path $testDir "TestResult.xml"
        if (-not (Test-Path -LiteralPath $testExe -PathType Leaf)) {
            Write-Host "[$configuration] Test host not found at $testExe." -ForegroundColor Red
            $FailedTests += $configuration
            continue
        }

        $runItems += [PSCustomObject]@{
            Configuration = $configuration
            TestDir = $testDir
            TestExe = $testExe
            ResultsPath = $resultsPath
            MonoPath = $MonoPath
            TestFilter = $Test
        }
    }

    Write-Host ""
    Write-Host "=== Running managed tests in parallel ===" -ForegroundColor Cyan
    $testResults = @($runItems | ForEach-Object -Parallel {
        $item = $_
        $startedUtc = [DateTime]::UtcNow
        $stdoutPath = Join-Path $env:TEMP ("chromagls-" + [guid]::NewGuid().ToString('N') + ".stdout.log")
        $stderrPath = Join-Path $env:TEMP ("chromagls-" + [guid]::NewGuid().ToString('N') + ".stderr.log")
        $result = [PSCustomObject]@{
            Configuration = $item.Configuration
            StartedUtc = $startedUtc
            ElapsedSeconds = 0.0
            ExitCode = -1
            Output = ""
            ResultsFresh = $false
            Total = 0
            Passed = 0
            Failed = 0
            Skipped = 0
            XmlDuration = 0.0
            Success = $false
            FailureReason = ""
        }

        try {
            if (Test-Path -LiteralPath $item.ResultsPath -PathType Leaf) {
                Remove-Item -LiteralPath $item.ResultsPath -Force
            }

            $testArguments = @($item.TestExe)
            if (-not [string]::IsNullOrWhiteSpace($item.TestFilter)) {
                $testArguments += "--test=$($item.TestFilter)"
            }

            $process = Start-Process `
                -FilePath $item.MonoPath `
                -ArgumentList $testArguments `
                -WorkingDirectory $item.TestDir `
                -RedirectStandardOutput $stdoutPath `
                -RedirectStandardError $stderrPath `
                -NoNewWindow `
                -Wait `
                -PassThru
            $result.ExitCode = $process.ExitCode
            $result.ElapsedSeconds = ([DateTime]::UtcNow - $startedUtc).TotalSeconds

            $stdout = if (Test-Path -LiteralPath $stdoutPath -PathType Leaf) { Get-Content -LiteralPath $stdoutPath -Raw } else { "" }
            $stderr = if (Test-Path -LiteralPath $stderrPath -PathType Leaf) { Get-Content -LiteralPath $stderrPath -Raw } else { "" }
            $result.Output = (($stdout, $stderr | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }) -join "`n").TrimEnd()

            $result.ResultsFresh = (Test-Path -LiteralPath $item.ResultsPath -PathType Leaf) -and
                ((Get-Item -LiteralPath $item.ResultsPath).LastWriteTimeUtc -ge $startedUtc.AddSeconds(-5))
            if (-not $result.ResultsFresh) {
                $result.FailureReason = "NUnitLite produced no fresh TestResult.xml (mono exit $($result.ExitCode))."
                $result
                return
            }

            [xml]$resultsXml = Get-Content -LiteralPath $item.ResultsPath
            $run = $resultsXml.SelectSingleNode("/test-run")
            $result.Total = [int]$run.GetAttribute("total")
            $result.Passed = [int]$run.GetAttribute("passed")
            $result.Failed = [int]$run.GetAttribute("failed")
            $result.Skipped = [int]$run.GetAttribute("skipped")
            $result.XmlDuration = [double]$run.GetAttribute("duration")
            $result.Success = $result.Total -gt 0 -and $result.Failed -eq 0
            if (-not $result.Success) {
                $result.FailureReason = "TestResult.xml reported $($result.Failed) failure(s) out of $($result.Total) test(s)."
            }
        }
        catch {
            $result.ElapsedSeconds = ([DateTime]::UtcNow - $startedUtc).TotalSeconds
            $result.FailureReason = $_.Exception.Message
        }
        finally {
            Remove-Item -LiteralPath $stdoutPath -Force -ErrorAction SilentlyContinue
            Remove-Item -LiteralPath $stderrPath -Force -ErrorAction SilentlyContinue
        }

        $result
    } -ThrottleLimit 6)

    foreach ($ver in $VersionsToTest) {
        $configuration = if ($FerrofluidTweaks) { "Debug-$ver" } else { "Release-$ver" }
        $result = $testResults | Where-Object { $_.Configuration -eq $configuration } | Select-Object -First 1
        if ($null -eq $result) {
            continue
        }

        Write-Host ""
        Write-Host "=== Test output for $configuration ===" -ForegroundColor Cyan
        if (-not [string]::IsNullOrWhiteSpace($result.Output)) {
            Write-Host $result.Output
        }
        Write-Host "[$configuration] mono exit $($result.ExitCode); wall $($result.ElapsedSeconds.ToString('F1'))s; XML duration $($result.XmlDuration.ToString('F2'))s; total $($result.Total), passed $($result.Passed), failed $($result.Failed), skipped $($result.Skipped)." -ForegroundColor DarkGray
        if ($result.ExitCode -ne 0 -and $result.ResultsFresh) {
            Write-Host "[$configuration] mono exited $($result.ExitCode) after writing results; trusting TestResult.xml." -ForegroundColor Yellow
        }

        if ($result.Success) {
            $SuccessfulTests += $configuration
        }
        else {
            Write-Host "[$configuration] $($result.FailureReason)" -ForegroundColor Red
            $FailedTests += $configuration
        }
    }

    foreach ($configuration in $failedBuildConfigurations) {
        $FailedTests += $configuration
    }
    $FailedTests += $missingConfigurations

    if ($null -ne $unityProcess) {
        $unityProcess.WaitForExit()
        $unityExitCode = $unityProcess.ExitCode
        $unityProcess.Dispose()
        $unityStdout = if (Test-Path -LiteralPath $unityStdoutPath -PathType Leaf) { Get-Content -LiteralPath $unityStdoutPath -Raw } else { "" }
        $unityStderr = if (Test-Path -LiteralPath $unityStderrPath -PathType Leaf) { Get-Content -LiteralPath $unityStderrPath -Raw } else { "" }
        $unityOutput = (($unityStdout, $unityStderr | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }) -join "`n").TrimEnd()
        Remove-Item -LiteralPath $unityStdoutPath -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $unityStderrPath -Force -ErrorAction SilentlyContinue

        Write-Host ""
        Write-Host "=== Unity regression output ===" -ForegroundColor Cyan
        if (-not [string]::IsNullOrWhiteSpace($unityOutput)) {
            Write-Host $unityOutput
        }
        if ($unityExitCode -eq 0) {
            $SuccessfulTests += "Ferrofluid Unity regressions"
        }
        else {
            Write-Host "Ferrofluid Unity regressions exited $unityExitCode." -ForegroundColor Red
            $FailedTests += "Ferrofluid Unity regressions"
        }
    }
}

Write-Host ""
Write-Host "=== ChromaGLS test summary ===" -ForegroundColor Cyan
if ($SuccessfulTests.Count -gt 0) {
    Write-Host "Successful: $($SuccessfulTests -join ', ')" -ForegroundColor Green
}
if ($FailedTests.Count -gt 0) {
    Write-Host "Failed: $($FailedTests -join ', ')" -ForegroundColor Red
    exit 1
}

Write-Host "All configured tests passed." -ForegroundColor Green
