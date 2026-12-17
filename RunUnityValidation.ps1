#Requires -Version 7.0
param(
    [string[]]$Validation,
    [string]$UnityEditorPath,
    [int]$TimeoutSeconds = 180,
    [string]$LogDir = (Join-Path (Split-Path $PSScriptRoot -Parent) "Scratch/unity-validation"),
    [switch]$List
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$ProjectPath = Join-Path $PSScriptRoot "Ferrofluid.Unity"
$EditorPath = Join-Path $ProjectPath "Assets/Editor"

if ($List)
{
    Get-ChildItem -LiteralPath $EditorPath -Filter "*Validation.cs" |
        ForEach-Object { $_.BaseName } |
        Sort-Object |
        ForEach-Object { Write-Output $_ }
    exit 0
}

# Command-line invocation passes comma-separated entries as one string; split them either way.
$Validation = @($Validation | ForEach-Object { $_ -split "," | ForEach-Object { $_.Trim() } } | Where-Object { $_ })
if (-not $Validation -or $Validation.Count -eq 0)
{
    throw "Pass -Validation <Name>[,<Name>...] or -List. Example: pwsh ./RunUnityValidation.ps1 -Validation FerrofluidMagnetBulgeValidation"
}

if ([string]::IsNullOrWhiteSpace($UnityEditorPath))
{
    $VersionPath = Join-Path $ProjectPath "ProjectSettings/ProjectVersion.txt"
    $VersionLine = Get-Content -LiteralPath $VersionPath | Where-Object { $_ -match '^m_EditorVersion:' } | Select-Object -First 1
    if ($VersionLine -notmatch '^m_EditorVersion:\s*(\S+)\s*$')
    {
        throw "Cannot determine the Unity editor version from $VersionPath. Pass -UnityEditorPath explicitly."
    }

    $EditorVersion = $Matches[1]
    if ($IsWindows)
    {
        $UnityEditorPath = Join-Path $env:ProgramFiles "Unity/Hub/Editor/$EditorVersion/Editor/Unity.exe"
    }
    elseif ($IsMacOS)
    {
        $UnityEditorPath = "/Applications/Unity/Hub/Editor/$EditorVersion/Unity.app/Contents/MacOS/Unity"
    }
    else
    {
        $UnityEditorPath = Join-Path $HOME "Unity/Hub/Editor/$EditorVersion/Editor/Unity"
    }
}

if (-not (Test-Path -LiteralPath $UnityEditorPath -PathType Leaf))
{
    throw "Unity editor not found at $UnityEditorPath. Pass -UnityEditorPath explicitly."
}

New-Item -ItemType Directory -Force -Path $LogDir | Out-Null

function Resolve-ExecuteMethod([string]$Entry)
{
    if ($Entry.StartsWith("ChromaGLS."))
    {
        return $Entry
    }

    if ($Entry.Contains("."))
    {
        return "ChromaGLS.FerrofluidBundle.$Entry"
    }

    return "ChromaGLS.FerrofluidBundle.$Entry.Run"
}

$Stopwatch = [System.Diagnostics.Stopwatch]::new()
foreach ($Entry in $Validation)
{
    $Method = Resolve-ExecuteMethod $Entry
    $LogPath = Join-Path $LogDir ($Entry.Replace(".", "-") + ".log")
    if (Test-Path -LiteralPath $LogPath)
    {
        Remove-Item -LiteralPath $LogPath -Force
    }

    # Every validation exits batchmode itself through FerrofluidValidationRunner, so -quit is
    # never passed: for PlayMode runners it would exit Unity before the checks even start.
    $Arguments = @(
        "-batchmode",
        "-force-d3d11",
        "-projectPath", $ProjectPath,
        "-executeMethod", $Method,
        "-logFile", $LogPath
    )
    $Process = Start-Process -FilePath $UnityEditorPath -ArgumentList $Arguments -PassThru
    $Stopwatch.Restart()
    $TimedOut = $false
    $IdleSuspected = $false
    while (-not $Process.HasExited)
    {
        Start-Sleep -Seconds 2
        $Process.Refresh()
        if ($Process.HasExited)
        {
            break
        }

        if ($Stopwatch.Elapsed.TotalSeconds -ge $TimeoutSeconds)
        {
            $TimedOut = $true
            break
        }

        # A batchmode process that finished its entry point without exiting idles in the editor
        # loop; repeated USB device scans in the log are the telltale heartbeat of that state.
        if ($Stopwatch.Elapsed.TotalSeconds -gt 20 -and (Test-Path -LiteralPath $LogPath))
        {
            $UsbScans = ([regex]::Matches((Get-Content -LiteralPath $LogPath -Raw -ErrorAction SilentlyContinue), [regex]::Escape("Scanning for USB devices"))).Count
            if ($UsbScans -ge 2)
            {
                $IdleSuspected = $true
                break
            }
        }
    }

    if ($TimedOut -or $IdleSuspected)
    {
        if (-not $Process.HasExited)
        {
            Stop-Process -Id $Process.Id -Force -ErrorAction SilentlyContinue
        }

        $Tail = ""
        if (Test-Path -LiteralPath $LogPath)
        {
            $Tail = (Get-Content -LiteralPath $LogPath -Tail 60) -join "`n"
        }

        $Reason = if ($TimedOut) { "timed out after $TimeoutSeconds seconds" } else { "idled in batchmode without exiting (repeated USB device scans)" }
        throw "$Entry $Reason. The validation must exit batchmode itself through FerrofluidValidationRunner. Log tail:`n$Tail"
    }

    $ExitCode = $Process.ExitCode
    $Elapsed = $Stopwatch.Elapsed.TotalSeconds
    if ($ExitCode -ne 0)
    {
        $Tail = ""
        if (Test-Path -LiteralPath $LogPath)
        {
            $Tail = (Get-Content -LiteralPath $LogPath -Tail 60) -join "`n"
        }

        throw "$Entry failed with exit code $ExitCode after $([math]::Round($Elapsed, 1))s. Log tail:`n$Tail"
    }

    $PassLine = ""
    if (Test-Path -LiteralPath $LogPath)
    {
        $PassLine = (Get-Content -LiteralPath $LogPath | Where-Object { $_ -match "\] PASS" } | Select-Object -First 1)
    }

    Write-Output "$Entry exit=0 in $([math]::Round($Elapsed, 1))s$(if ($PassLine) { " — $PassLine" })"
}
