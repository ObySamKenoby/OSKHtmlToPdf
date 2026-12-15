<#
.SYNOPSIS
    Runs the tests of the solution on Linux x64 (net10.0) in a Docker container.

.DESCRIPTION
    Builds the image in build/LinuxTests (SDK of .NET 10 on Ubuntu 24.04, system libraries of chrome-headless-shell,
    fontconfig-config, fonts-liberation, qpdf, unprivileged user), then in a new container:

    1. extracts a copy of the sources: the tracked and the new files not ignored by Git. The working copy is not mounted, so
       bin and obj are not shared with Windows;
    2. installs the pinned build of the browser from scratch with the command install-browser of the CLI;
    3. runs the tests of OSKHtmlToPdf.Tests and OSKHtmlToPdf.Cli.Tests with net10.0, as the unprivileged user and with the
       sandbox of the browser active.

    The sandbox of Chromium needs system calls blocked by the default seccomp profile of Docker, so the container runs with
    --security-opt seccomp=unconfined. The container is removed at the end.

.PARAMETER Filter
    Filter of the tests passed to dotnet test (e.g. "TestCategory!=Integration"); empty for all the tests. The tests of the
    category Download are always excluded by test.runsettings.

.EXAMPLE
    ./build/Test-Linux.ps1

.EXAMPLE
    ./build/Test-Linux.ps1 -Filter "FullyQualifiedName~PdfConverterTests"

.OUTPUTS
    Output of the container. The exit code is 0 if all the tests passed.
#>
[CmdletBinding()]
param(
    [string] $Filter = ''
)

$ErrorActionPreference = 'Stop'

$IMAGENAME = 'oskhtmltopdf-linux-tests'

$solutionRoot = Split-Path -Parent $PSScriptRoot
$workFolder   = Join-Path ([System.IO.Path]::GetTempPath()) ('oskhtmltopdf-linux-' + [System.Guid]::NewGuid().ToString('N'))
$archivePath  = Join-Path $workFolder 'source.tar'
$listPath     = Join-Path $workFolder 'files.txt'
$exitCode     = 1

# The tar of Windows (bsdtar) reads the list of the files with --null -T; on the other systems tar is in the path
$tarCommand = if ($IsWindows -or $env:OS -eq 'Windows_NT') { Join-Path $env:SystemRoot 'System32\tar.exe' } else { 'tar' }

try
{
    New-Item -ItemType Directory -Path $workFolder | Out-Null

    # Image: the layers are cached, so after the first run the build takes a few seconds
    docker build --tag $IMAGENAME (Join-Path $PSScriptRoot 'LinuxTests')
    if ($LASTEXITCODE -eq 0)
    {
        # Tracked and new files not ignored by Git, without the tracked files deleted in the working copy
        $files = git -C $solutionRoot -c core.quotepath=off ls-files --cached --others --exclude-standard |
            Where-Object { Test-Path -LiteralPath (Join-Path $solutionRoot $_) -PathType Leaf }

        [System.IO.File]::WriteAllText($listPath, (($files | Sort-Object -Unique) -join "`0"))
        & $tarCommand -cf $archivePath -C $solutionRoot --null -T $listPath

        if ($LASTEXITCODE -eq 0)
        {
            $filterArgument = if ($Filter) { " --filter '" + $Filter.Replace("'", "'\''") + "'" } else { '' }

            # Commands in the container: both the test projects run even if the first fails
            $script = 'set -o pipefail; mkdir src && tar -xf /source.tar -C src && cd src' `
                + ' && dotnet run --project src/OSKHtmlToPdf.Cli -f net10.0 -- install-browser' `
                + ' && { dotnet test tests/OSKHtmlToPdf.Tests -f net10.0' + $filterArgument + '; library=$?;' `
                + ' dotnet test tests/OSKHtmlToPdf.Cli.Tests -f net10.0' + $filterArgument + '; cli=$?;' `
                + ' [ $library -eq 0 ] && [ $cli -eq 0 ]; }'

            docker run --rm --security-opt seccomp=unconfined --volume "${archivePath}:/source.tar:ro" $IMAGENAME bash -c $script
        }
    }

    # Exit code of the last command run: build of the image, archive or container
    $exitCode = $LASTEXITCODE
}
finally
{
    Remove-Item -LiteralPath $workFolder -Recurse -Force -ErrorAction SilentlyContinue
}

exit $exitCode
