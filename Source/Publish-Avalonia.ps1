#Requires -Version 5.1

<#
.SYNOPSIS
Publishes the Avalonia edition for one target or all supported targets.

.DESCRIPTION
Uses dotnet publish to select native assets for the requested runtime identifier.
Creates a new output directory for each run. The published application uses the
target machine's .NET 8 runtime. Both Windows and Linux packages include PS3Dec.
On a matching Linux host the script builds the Linux companion when needed.

.PARAMETER Runtime
The target runtime identifier. The default is win-x64.

.PARAMETER All
Publishes Windows x64, x86 and Arm64, and Linux x64 and Arm64 in one run.

.PARAMETER SingleFile
Bundles the application and its native dependencies. Companion files stay in the
publish directory. Bundled native libraries are extracted when the app starts.

.PARAMETER LinuxBackendDirectory
Optional directory containing the prebuilt Linux companions. Place each result
from Build-Linux-PS3Dec.sh in a separate linux-x64 or linux-arm64 subfolder.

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
    [string] $LinuxBackendDirectory,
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
    $buildBackend = Join-Path -Path $PSScriptRoot -ChildPath 'Build-Linux-PS3Dec.sh'
    $hostRuntime = if ($IsLinux) {
        switch ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture) {
            'X64' { 'linux-x64' }
            'Arm64' { 'linux-arm64' }
        }
    }
    $nativeBuildRoot = $null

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

        if ($targetRuntime.StartsWith('linux-')) {
            if ($LinuxBackendDirectory) {
                $backend = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath(
                    (Join-Path -Path $LinuxBackendDirectory -ChildPath $targetRuntime))
            }
            elseif ($targetRuntime -eq $hostRuntime) {
                if (-not $nativeBuildRoot) {
                    $nativeBuildRoot = Join-Path -Path ([System.IO.Path]::GetTempPath()) -ChildPath "PS3QDD-$runId"
                }
                $backend = Join-Path -Path $nativeBuildRoot -ChildPath $targetRuntime
                & bash $buildBackend $targetRuntime $backend
                if ($LASTEXITCODE -ne 0) {
                    Write-Host "PS3Dec build failed for $targetRuntime." -ForegroundColor Red
                    $publishExitCode = 1
                    continue
                }
            }
            else {
                Write-Host "Build $targetRuntime on matching Linux or supply -LinuxBackendDirectory." -ForegroundColor Red
                $publishExitCode = 1
                continue
            }
            $publishArguments += "-p:LinuxPS3DecDirectory=$backend"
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
    if ($nativeBuildRoot -and (Test-Path -LiteralPath $nativeBuildRoot -PathType Container)) {
        Remove-Item -LiteralPath $nativeBuildRoot -Recurse -Force -ErrorAction Continue
    }
    if (-not $NoPause) {
        PAUSE
    }
}

exit $publishExitCode
