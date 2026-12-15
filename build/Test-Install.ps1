<#
.SYNOPSIS
    Installs the artifacts of build/Publish.ps1 from scratch and checks that they work.

.DESCRIPTION
    Uses the artifacts of the current version (VersionPrefix of src/Directory.Build.props, with -VersionSuffix) in the
    artifacts folder, the only package source besides nuget.org, which provides the dependencies.

    On Linux x64, in Docker containers removed at the end:

    1. single-file executable: image build/InstallTests (Ubuntu 24.04 without the .NET SDK, only the packages listed in the
       README, unprivileged user), archive extracted, browser installed from scratch, checks of
       build/InstallTests/Test-Commands.sh;
    2. dotnet tool and library: image build/LinuxTests (.NET SDK with the libraries of the browser), tool installed in a folder
       with the checks of Test-Commands.sh, then the project build/InstallTests/LibraryTest with net10.0.

    On Windows, with -Windows:

    3. zip of net48 extracted: first a conversion without browser in the cache, which must find a browser installed on the
       system (Chrome, Edge), then the checks of Test-Commands.sh, run with Git Bash;
    4. dotnet tool installed in a folder, with the same checks;
    5. LibraryTest with net48 and net10.0.

    The Windows checks need an empty browser cache: the cache of the user (OSKHtmlToPdf/Browsers in the local application
    data) is renamed during the test and restored at the end. The packages are restored into a new folder (NUGET_PACKAGES),
    so a package with the same version already in the global folder is not used.

    The containers run with --init (otherwise the terminated processes of the browser remain as zombies) and with
    --security-opt seccomp=unconfined (sandbox of the browser as an unprivileged user), as described in the README.

.PARAMETER VersionSuffix
    Prerelease suffix of the version of the artifacts, as given to Publish.ps1.

.PARAMETER ArtifactsPath
    Folder of the artifacts; by default artifacts in the root of the solution.

.PARAMETER Windows
    Runs also the checks on Windows (steps 3-5); they need Git Bash and a browser installed on the system (Edge is always
    present).

.PARAMETER SkipLinux
    Skips the checks on Linux (steps 1 and 2).

.EXAMPLE
    ./build/Test-Install.ps1 -Windows

.OUTPUTS
    The output of the checks. The exit code is 0 if all the checks passed.
#>
#Requires -Version 7.4
[CmdletBinding()]
param(
    [string] $VersionSuffix = '',
    [string] $ArtifactsPath = '',
    [switch] $Windows,
    [switch] $SkipLinux
)

$ErrorActionPreference = 'Stop'

$COMMANDNAME     = 'oskhtmltopdf'
$TOOLPACKAGE     = 'OSKSoft.OSKHtmlToPdf.Cli'
$INSTALLIMAGE    = 'oskhtmltopdf-install-tests'
$SDKIMAGE        = 'oskhtmltopdf-linux-tests'
$LINUXRUNTIME    = 'linux-x64'
$CHECKSCRIPT     = 'Test-Commands.sh'
$LIBRARYPROJECT  = 'LibraryTest'
$CACHEFOLDER     = 'OSKHtmlToPdf\Browsers'
$BROWSERPROCESS  = 'chrome-headless-shell'
$NUGETORG        = 'https://api.nuget.org/v3/index.json'
$GITBASH         = 'C:\Program Files\Git\bin\bash.exe'
$DOCKEROPTIONS   = @('--rm', '--init', '--security-opt', 'seccomp=unconfined')

$solutionRoot = Split-Path -Parent $PSScriptRoot
$testsFolder  = Join-Path $PSScriptRoot 'InstallTests'
$failures     = [System.Collections.Generic.List[string]]::new()

if (-not $ArtifactsPath)
{
    $ArtifactsPath = Join-Path $solutionRoot 'artifacts'
}

$ArtifactsPath = (Resolve-Path -LiteralPath $ArtifactsPath).Path

#region Functions

# Writes the result of a step and remembers the failures
function Write-StepResult([string] $step, [int] $exitCode)
{
    if ($exitCode -eq 0)
    {
        Write-Host "PASSED: $step" -ForegroundColor Green
    }
    else
    {
        Write-Host "FAILED: $step (exit code $exitCode)" -ForegroundColor Red
        $failures.Add($step)
    }
}

# Writes a nuget.config with the artifacts and nuget.org as the only package sources
function Write-NuGetConfig([string] $folder, [string] $feed)
{
    $content = @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="artifacts" value="$feed" />
    <add key="nuget.org" value="$NUGETORG" />
  </packageSources>
</configuration>
"@

    Set-Content -LiteralPath (Join-Path $folder 'nuget.config') -Value $content
}

# Copies the check script with LF line endings, whatever the line endings of the working copy
function Copy-CheckScript([string] $folder)
{
    $text = (Get-Content -LiteralPath (Join-Path $testsFolder $CHECKSCRIPT) -Raw) -replace "`r`n", "`n"
    $path = Join-Path $folder $CHECKSCRIPT

    [System.IO.File]::WriteAllText($path, $text)

    return $path
}

# Runs the check script with Git Bash on a Windows command
function Invoke-WindowsChecks([string] $command, [string] $workFolder)
{
    $script = Copy-CheckScript $workFolder

    # The output goes to the host, so the function returns only the exit code
    & $GITBASH $script $command | Out-Host

    return $LASTEXITCODE
}

#endregion

$version = dotnet msbuild (Join-Path $solutionRoot 'src/OSKHtmlToPdf/OSKHtmlToPdf.csproj') -getProperty:Version `
    "-p:VersionSuffix=$VersionSuffix"
$version = $version.Trim()

Write-Host "Version: $version, artifacts: $ArtifactsPath"

$workFolder = Join-Path ([System.IO.Path]::GetTempPath()) ('oskhtmltopdf-install-' + [System.Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $workFolder | Out-Null

$cachePath   = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) $CACHEFOLDER
$cacheBackup = "$cachePath.install-test-backup"

try
{
    #region Linux

    if (-not $SkipLinux)
    {
        # 1. Single-file executable on Ubuntu without SDK
        $archive = "$COMMANDNAME-$version-$LINUXRUNTIME.tar.gz"
        $folder  = "$COMMANDNAME-$version-$LINUXRUNTIME"
        $script  = Copy-CheckScript $workFolder

        docker build --tag $INSTALLIMAGE $testsFolder
        if ($LASTEXITCODE -eq 0)
        {
            docker run @DOCKEROPTIONS --volume "${ArtifactsPath}:/artifacts:ro" --volume "${script}:/tests/${CHECKSCRIPT}:ro" `
                $INSTALLIMAGE bash -c "tar -xzf /artifacts/$archive && bash /tests/$CHECKSCRIPT `$HOME/$folder/$COMMANDNAME"
        }

        Write-StepResult 'Linux, single-file executable' $LASTEXITCODE

        # 2. dotnet tool and library in the container of the SDK
        $libraryFolder = Join-Path $workFolder 'linux-library'
        Copy-Item -LiteralPath (Join-Path $testsFolder $LIBRARYPROJECT) -Destination $libraryFolder -Recurse
        Write-NuGetConfig $libraryFolder '/artifacts'

        docker build --tag $SDKIMAGE (Join-Path $PSScriptRoot 'LinuxTests')
        if ($LASTEXITCODE -eq 0)
        {
            # The check script is in the work folder (step 1), the project of the library with its nuget.config in /library
            $commands = 'set -e' `
                + "; dotnet tool install $TOOLPACKAGE --version $version --tool-path `$HOME/tools --configfile /library/nuget.config" `
                + "; bash /tests/$CHECKSCRIPT `$HOME/tools/$COMMANDNAME" `
                + '; cp -r /library library && cd library' `
                + "; dotnet run -f net10.0 -p:OSKHtmlToPdfVersion=$version -- `$HOME"

            docker run @DOCKEROPTIONS --volume "${ArtifactsPath}:/artifacts:ro" --volume "${workFolder}:/tests:ro" `
                --volume "${libraryFolder}:/library:ro" $SDKIMAGE bash -c $commands
        }

        Write-StepResult 'Linux, dotnet tool and library (net10.0)' $LASTEXITCODE
    }

    #endregion

    #region Windows

    if ($Windows)
    {
        if (Test-Path -LiteralPath $cachePath)
        {
            Write-Host "Browser cache renamed during the test: $cachePath"
            Move-Item -LiteralPath $cachePath -Destination $cacheBackup
        }

        $env:NUGET_PACKAGES = Join-Path $workFolder 'packages'

        # 3. Zip of net48: first an installed browser (Edge), then the checks with the browser in the cache
        $zipFolder = Join-Path $workFolder 'zip'
        Expand-Archive -LiteralPath (Join-Path $ArtifactsPath "$COMMANDNAME-$version-win-net48.zip") -DestinationPath $zipFolder
        $executable = Join-Path $zipFolder "$COMMANDNAME-$version-win-net48\$COMMANDNAME.exe"

        $page = Join-Path $workFolder 'page.html'
        Set-Content -LiteralPath $page -Value '<!DOCTYPE html><html><head><title>Page</title></head><body><h1>Page</h1></body></html>'
        $messages = & $executable --language en pdf $page (Join-Path $workFolder 'edge.pdf') 2>&1 | ForEach-Object { "$_" }
        $exitCode = $LASTEXITCODE
        $messages | Select-String '^Browser:' | ForEach-Object { Write-Host $_ }

        if ($exitCode -eq 0 -and -not ($messages -match '^Browser:.*\(installed on the system\)'))
        {
            $exitCode = 1
        }

        Write-StepResult 'Windows, zip net48 with a browser installed on the system' $exitCode
        Write-StepResult 'Windows, zip net48' (Invoke-WindowsChecks $executable $workFolder)

        # 4. dotnet tool
        $toolFolder = Join-Path $workFolder 'tool'
        Write-NuGetConfig $workFolder $ArtifactsPath
        dotnet tool install $TOOLPACKAGE --version $version --tool-path $toolFolder --configfile (Join-Path $workFolder 'nuget.config')
        $exitCode = $LASTEXITCODE

        if ($exitCode -eq 0)
        {
            $exitCode = Invoke-WindowsChecks (Join-Path $toolFolder "$COMMANDNAME.exe") $workFolder
        }

        Write-StepResult 'Windows, dotnet tool' $exitCode

        # 5. Library with net48 and net10.0
        $libraryFolder = Join-Path $workFolder 'windows-library'
        Copy-Item -LiteralPath (Join-Path $testsFolder $LIBRARYPROJECT) -Destination $libraryFolder -Recurse
        Write-NuGetConfig $libraryFolder $ArtifactsPath

        foreach ($framework in @('net48', 'net10.0'))
        {
            dotnet run --project (Join-Path $libraryFolder "$LIBRARYPROJECT.csproj") -f $framework `
                "-p:OSKHtmlToPdfVersion=$version" -- $workFolder
            Write-StepResult "Windows, library ($framework)" $LASTEXITCODE
        }

        $processes = @(Get-Process -Name $BROWSERPROCESS -ErrorAction SilentlyContinue)
        Write-StepResult 'Windows, no browser process left' $processes.Count
    }

    #endregion
}
finally
{
    if (Test-Path -LiteralPath $cacheBackup)
    {
        Remove-Item -LiteralPath $cachePath -Recurse -Force -ErrorAction SilentlyContinue
        Move-Item -LiteralPath $cacheBackup -Destination $cachePath
        Write-Host "Browser cache restored: $cachePath"
    }

    Remove-Item Env:\NUGET_PACKAGES -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $workFolder -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failures.Count -eq 0)
{
    Write-Host 'ALL THE INSTALLATION CHECKS PASSED' -ForegroundColor Green
}
else
{
    Write-Host "FAILED CHECKS: $($failures -join '; ')" -ForegroundColor Red
}

exit $failures.Count
