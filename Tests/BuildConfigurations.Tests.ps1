#Requires -Version 7.0
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Run the real build dispatcher with inert build/deploy boundaries.
$fixtureDirectory = Join-Path $PSScriptRoot "../../Scratch/debug-build-testing/build-dispatch-$([Guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory -Path $fixtureDirectory -Force
$fixtureScriptsDirectory = Join-Path $fixtureDirectory 'Scripts'
$fixtureBinDirectory = Join-Path $fixtureDirectory 'bin'
$dotnetRecordDirectory = Join-Path $fixtureDirectory 'dotnet-records'
$null = New-Item -ItemType Directory -Path $fixtureScriptsDirectory -Force
$null = New-Item -ItemType Directory -Path $fixtureBinDirectory -Force
$null = New-Item -ItemType Directory -Path $dotnetRecordDirectory -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '../BuildAllVersions.ps1') -Destination $fixtureDirectory
Set-Content -LiteralPath (Join-Path $fixtureScriptsDirectory 'ScriptCommon.ps1') -Value ''
Set-Content -LiteralPath (Join-Path $fixtureDirectory 'BuildFerrofluidBundle.ps1') -Value ''
Set-Content -LiteralPath (Join-Path $fixtureDirectory 'ChromaGLS.Managed.slnf') -Value ''
Set-Content -LiteralPath (Join-Path $fixtureScriptsDirectory 'BeatSaberDevelopmentPlayer.ps1') -Value @'
#Requires -Version 7.0
function Set-BeatSaberDevelopmentPlayer
{
    param($GameDirectory, $UnityEditorPath, [switch]$CheckOnly)
    $global:BuildTestPlayerCalls.Add([bool]$CheckOnly)
    $global:BuildTestPlayerDirectories.Add($GameDirectory)
}
'@

# Parallel runspaces do not inherit PowerShell functions, so the build dispatcher's dotnet invocations
# are intercepted through a PATH-resolved script that records every invocation across runspaces.
Set-Content -LiteralPath (Join-Path $fixtureBinDirectory 'dotnet.ps1') -Value @'
$record = [PSCustomObject]@{
    Arguments = @($args | ForEach-Object { [string]$_ })
}
$recordPath = Join-Path $env:CHROMAGLS_BUILD_TEST_RECORD_DIRECTORY ("dotnet-" + [guid]::NewGuid().ToString('N') + '.json')
[System.IO.File]::WriteAllText($recordPath, ($record | ConvertTo-Json -Compress))
$global:LASTEXITCODE = 0
'@
$env:CHROMAGLS_BUILD_TEST_RECORD_DIRECTORY = $dotnetRecordDirectory
$env:PATH = "$fixtureBinDirectory;$env:PATH"

function Reset-DotnetBuildRecords
{
    Remove-Item -LiteralPath $dotnetRecordDirectory -Recurse -Force
    $null = New-Item -ItemType Directory -Path $dotnetRecordDirectory -Force
}

function Get-DotnetBuildRecords
{
    return @(Get-ChildItem -LiteralPath $dotnetRecordDirectory -Filter '*.json' -File |
        Sort-Object Name |
        ForEach-Object { Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json })
}

function Get-DotnetBuildInvocations
{
    return @(Get-DotnetBuildRecords | Where-Object { $_.Arguments[0] -eq 'build' })
}

function Get-DotnetBuildArguments
{
    param([Parameter(Mandatory = $true)]$Invocation)
    return @($Invocation.Arguments | Select-Object -Skip 1)
}

$buildScript = Join-Path $fixtureDirectory 'BuildAllVersions.ps1'
$scenarios = @(
    @{ Arguments = @{}; Configuration = 'Debug'; Deploy = $true; Tweaks = $false },
    @{ Arguments = @{ Debug = $true }; Configuration = 'Debug'; Deploy = $true; Tweaks = $false },
    @{ Arguments = @{ Release = $true }; Configuration = 'Release'; Deploy = $false; Tweaks = $false },
    @{ Arguments = @{ FerrofluidTweaks = $true }; Configuration = 'Debug'; Deploy = $true; Tweaks = $true },
    @{ Arguments = @{ Release = $true; FerrofluidTweaks = $true }; Configuration = 'Debug'; Deploy = $true; Tweaks = $true },
    @{ Arguments = @{ Debug = $true; NoDeploy = $true }; Configuration = 'Debug'; Deploy = $false; Tweaks = $false }
)
foreach ($gameVersion in @('1.29.1', '1.34.2', '1.37.1', '1.40.8', '1.42.1', '1.44.1'))
{
    foreach ($scenario in $scenarios)
    {
        Reset-DotnetBuildRecords
        $global:BuildTestPlayerCalls = [Collections.Generic.List[bool]]::new()
        $global:BuildTestPlayerDirectories = [Collections.Generic.List[string]]::new()
        $parameters = $scenario.Arguments
        & $buildScript -Version $gameVersion @parameters
        $records = Get-DotnetBuildRecords
        $buildInvocations = Get-DotnetBuildInvocations
        if (@($records | Where-Object { $_.Arguments[0] -eq 'restore' }).Count -ne 1 -or $buildInvocations.Count -ne 1)
        {
            throw "Expected one restore and one build for $($parameters | ConvertTo-Json -Compress)."
        }

        $buildArguments = Get-DotnetBuildArguments -Invocation $buildInvocations[0]
        $configurationIndex = [Array]::IndexOf($buildArguments, '-c')
        if ($configurationIndex -lt 0 -or $buildArguments[$configurationIndex + 1] -ne "$($scenario.Configuration)-$gameVersion")
        {
            throw "Wrong configuration for $($parameters | ConvertTo-Json -Compress)."
        }

        if (($buildArguments -contains '-p:FerrofluidTweaks=true') -ne $scenario.Tweaks)
        {
            throw 'The debug flag changed the ferrofluid tweak controls.'
        }

        if ($buildArguments -contains '-p:UseSharedCompilation=false')
        {
            throw 'A single-version build must retain the warm shared compiler.'
        }

        if ($scenario.Deploy -and $gameVersion -eq '1.44.1')
        {
            if (($global:BuildTestPlayerCalls -join ',') -ne 'True,False')
            {
                throw 'Debug deployment must preflight and install its Development Player.'
            }
        }
        elseif ($global:BuildTestPlayerCalls.Count -ne 0)
        {
            throw "The $gameVersion build unexpectedly changed the native player."
        }
    }
}

$global:BuildTestPlayerCalls.Clear()
$global:BuildTestPlayerDirectories.Clear()
Reset-DotnetBuildRecords
& $buildScript -FerrofluidTweaks
$matrixBuildInvocations = Get-DotnetBuildInvocations
$matrixConfigurations = @($matrixBuildInvocations | ForEach-Object {
    $buildArguments = Get-DotnetBuildArguments -Invocation $_
    $configurationIndex = [Array]::IndexOf($buildArguments, '-c')
    $buildArguments[$configurationIndex + 1]
})
if ($matrixConfigurations.Count -ne 6)
{
    throw 'The ferrofluid build did not retain the full default plugin matrix.'
}

$missingParallelCompiler = @($matrixBuildInvocations | Where-Object {
    (Get-DotnetBuildArguments -Invocation $_) -notcontains '-p:UseSharedCompilation=false'
})
if ($missingParallelCompiler.Count -ne 0)
{
    throw 'Parallel matrix builds must not serialize behind the shared compiler server.'
}

if (($global:BuildTestPlayerCalls -join ',') -ne 'True,False' -or
    @($global:BuildTestPlayerDirectories | Where-Object { $_ -ne $env:BEATSABER_1_44_1 }).Count -ne 0)
{
    throw 'The default matrix must preflight and install only the 1.44.1 Development Player.'
}

Reset-DotnetBuildRecords
& $buildScript -Version '1.44.1' -NoDeploy -SkipZip
$skipZipArguments = Get-DotnetBuildArguments -Invocation (Get-DotnetBuildInvocations)[0]
if ($skipZipArguments -notcontains '-p:DisableZipRelease=true')
{
    throw 'SkipZip must suppress release packaging for direct binary test runs.'
}

Reset-DotnetBuildRecords
& $buildScript -Version '1.44.1' -NoDeploy
$packagedArguments = Get-DotnetBuildArguments -Invocation (Get-DotnetBuildInvocations)[0]
if ($packagedArguments -contains '-p:DisableZipRelease=true')
{
    throw 'NoDeploy alone must retain the release artifact packaging contract.'
}

Reset-DotnetBuildRecords
$rejected = $false
try
{
    & $buildScript -Version '1.44.1' -Debug -Release -NoDeploy
}
catch
{
    $rejected = $_.Exception.Message -like '*Choose either -Debug or -Release*'
}
if (-not $rejected -or @(Get-DotnetBuildRecords).Count -ne 0)
{
    throw 'Conflicting build flags were not rejected before building.'
}

Write-Host 'All CGLS build configuration tests passed.'
