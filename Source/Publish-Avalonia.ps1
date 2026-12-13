#Requires -Version 5.1

<#
.SYNOPSIS
Publishes the Avalonia edition for one target or all supported targets.

.DESCRIPTION
Uses dotnet publish to select native assets for the requested runtime identifier.
Creates a new output directory for each run. The published application uses the
target machine's .NET 8 runtime. The Windows package includes the existing
PS3Dec.exe companion. The Linux package expects a separately installed backend.

.PARAMETER Runtime
The target runtime identifier. The default is win-x64.

.PARAMETER All
Publishes Windows x64, x86 and Arm64, and Linux x64 and Arm64 in one run.

.PARAMETER SingleFile
Bundles the application and its native dependencies. Companion files stay in the
publish directory. Bundled native libraries are extracted when the app starts.

.PARAMETER NoPause
Exits immediately, for use from build automation.

.EXAMPLE
.\Publish-Avalonia.ps1 -Runtime win-x64 -SingleFile

.EXAMPLE
.\Publish-Avalonia.ps1 -Runtime linux-x64 -NoPause

.EXAMPLE
.\Publish-Avalonia.ps1 -All -SingleFile
#>
[CmdletBinding(DefaultParameterSetName = 'OneRuntime')]
param(
    [Parameter(ParameterSetName = 'OneRuntime')]
    [ValidateSet('win-x64', 'win-x86', 'win-arm64', 'linux-x64', 'linux-arm64')]
    [string] $Runtime = 'win-x64',
    [Parameter(Mandatory = $true, ParameterSetName = 'AllRuntimes')]
    [switch] $All,
    [switch] $SingleFile,
    [switch] $NoPause
)

$ErrorActionPreference = 'Stop'
$publishExitCode = 0

try {
    $project = Join-Path -Path $PSScriptRoot -ChildPath 'PS3QuickDiscDecryptor (Cross-Platform)/PS3QuickDiscDecryptor (Cross-Platform).csproj'
    if (-not (Test-Path -LiteralPath $project -PathType Leaf)) {
        throw "The Avalonia project was not found: $project"
    }

    $dotnet = (Get-Command -Name dotnet -CommandType Application -ErrorAction Stop).Source
    $mode = if ($SingleFile) { 'single-file' } else { 'folder' }
    $runId = [Guid]::NewGuid().ToString('N')
    $runtimes = if ($All) { @('win-x64', 'win-x86', 'win-arm64', 'linux-x64', 'linux-arm64') } else { @($Runtime) }
    $batchOutput = Join-Path -Path $PSScriptRoot -ChildPath "publish/$mode-$runId"

    foreach ($targetRuntime in $runtimes) {
        $output = if ($All) { Join-Path -Path $batchOutput -ChildPath $targetRuntime } else {
            Join-Path -Path $PSScriptRoot -ChildPath "publish/$targetRuntime-$mode-$runId"
        }
        $publishArguments = @(
            'publish', $project, '--configuration', 'Release', '--runtime', $targetRuntime,
            '--self-contained', 'false', '--output', $output,
            '-p:PublishTrimmed=false', '-p:DebugType=none', '-p:DebugSymbols=false'
        )

        if ($SingleFile) {
            $publishArguments += @('-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true')
        }

        Write-Host "Publishing $targetRuntime..."
        & $dotnet @publishArguments
        if ($LASTEXITCODE -ne 0) {
            Write-Host "dotnet publish failed for $targetRuntime with exit code $LASTEXITCODE." -ForegroundColor Red
            $publishExitCode = 1
            continue
        }

        Write-Host "Release files: $output"
    }
}
catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
    $publishExitCode = 1
}
finally {
    if (-not $NoPause) {
        PAUSE
    }
}

exit $publishExitCode
