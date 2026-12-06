<#
.SYNOPSIS
    Creates the kit to measure the conversion times on a Linux computer without the sources of the solution.

.DESCRIPTION
    Copies into a folder the files needed to run build/Benchmark/Measure-Conversions.ps1 on a Debian-based Linux computer, x64
    or arm64, where neither the .NET SDK nor PowerShell are needed:

    - setup.sh, run-benchmark.sh and README.md from build/Benchmark/Kit;
    - Measure-Conversions.ps1;
    - the archive oskhtmltopdf-<version>-<runtime>.tar.gz of the current version, from the artifacts of build/Publish.ps1.

    The script runs on any platform with PowerShell 7.4. The folder can be created again over an existing kit: the files of
    the kit are replaced and the archives of other versions removed, while the folders created on the target computer
    (results, tools, downloads, oskhtmltopdf) are kept. The shell scripts are written with LF line endings whatever the
    settings of Git.

    README.md of the kit describes how to copy it to the computer, prepare it and run the measures.

.PARAMETER Runtime
    Runtime of the computer that runs the measures: linux-x64 or linux-arm64.

.PARAMETER VersionSuffix
    Prerelease suffix of the version of the artifacts, as given to Publish.ps1.

.PARAMETER ArtifactsPath
    Folder of the artifacts; by default artifacts in the root of the solution.

.PARAMETER OutputPath
    Folder of the kit; by default artifacts/benchmark-kit/<runtime>.

.EXAMPLE
    ./build/Benchmark/New-BenchmarkKit.ps1 -Runtime linux-arm64

.EXAMPLE
    ./build/Benchmark/New-BenchmarkKit.ps1 -Runtime linux-x64 -OutputPath 'D:\Kits\linux-x64'

.OUTPUTS
    The path of the folder of the kit.
#>
#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('linux-x64', 'linux-arm64')]
    [string] $Runtime,
    [string] $VersionSuffix = '',
    [string] $ArtifactsPath = '',
    [string] $OutputPath = ''
)

$ErrorActionPreference = 'Stop'

$COMMANDNAME = 'oskhtmltopdf'
$KITFILES    = @('setup.sh', 'run-benchmark.sh', 'README.md')

$solutionRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)

if (-not $ArtifactsPath)
{
    $ArtifactsPath = Join-Path $solutionRoot 'artifacts'
}

if (-not $OutputPath)
{
    $OutputPath = Join-Path $ArtifactsPath "benchmark-kit/$Runtime"
}

# Version of the artifacts: the single version of the library and of the command line program
$props   = [xml](Get-Content -LiteralPath (Join-Path $solutionRoot 'src/Directory.Build.props') -Raw)
$version = ($props.Project.PropertyGroup | ForEach-Object { $_.VersionPrefix } | Where-Object { $_ } | Select-Object -First 1)

if ($VersionSuffix)
{
    $version = "$version-$VersionSuffix"
}

$archiveName = "$COMMANDNAME-$version-$Runtime.tar.gz"
$archivePath = Join-Path $ArtifactsPath $archiveName

if (-not (Test-Path -LiteralPath $archivePath))
{
    throw "Archive $archivePath not found: create the artifacts with build/Publish.ps1 first."
}

New-Item -ItemType Directory -Path $OutputPath -Force | Out-Null
$OutputPath = (Resolve-Path -LiteralPath $OutputPath).Path

# Archives of other versions: setup.sh would use the highest version, which could be an older kit
Get-ChildItem -LiteralPath $OutputPath -Filter "$COMMANDNAME-*-$Runtime.tar.gz" |
    Where-Object { $_.Name -ne $archiveName } |
    Remove-Item

foreach ($file in $KITFILES)
{
    $source = Join-Path $PSScriptRoot "Kit/$file"
    $target = Join-Path $OutputPath $file

    if ($file -like '*.sh')
    {
        # LF line endings, or bash on Linux fails on the carriage returns
        $text = [System.IO.File]::ReadAllText($source).Replace("`r`n", "`n")
        [System.IO.File]::WriteAllText($target, $text, [System.Text.UTF8Encoding]::new($false))
    }
    else
    {
        Copy-Item -LiteralPath $source -Destination $target -Force
    }
}

Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Measure-Conversions.ps1') -Destination $OutputPath -Force
Copy-Item -LiteralPath $archivePath -Destination $OutputPath -Force

Write-Host "Kit for $Runtime with $archiveName created in $OutputPath"
Write-Output $OutputPath
