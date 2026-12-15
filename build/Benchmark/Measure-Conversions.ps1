<#
.SYNOPSIS
    Measures the conversion times of oskhtmltopdf and wkhtmltopdf on the same documents.

.DESCRIPTION
    Generates a fixed set of test documents (no network, no random values) in a new folder under artifacts/benchmark, then
    converts each case with each program: one warm-up run, not counted, and -Runs measured runs.

    Cases:

    C1  one local HTML page with text, an image and a table (the time is dominated by the start of the program);
    C2  200 pages of text with the text footer "[page] / [topage]";
    C3  200 pages with an HTML header;
    C4  cover, table of contents and 20 objects with outline;
    C5  20 documents like C1 converted with --read-args-from-stdin (a single start of the program);
    C6  a page with flex and grid layouts: converted once, only to compare the PDFs by eye.

    Every program receives the same options: A4, the same margins, --enable-local-file-access (wkhtmltopdf 0.12.6 blocks local
    files by default) and --quiet. For each run the script records the time from the start to the end of the process, two
    peaks of memory of the process tree (the program and the browser processes started by it), the size and the number of
    pages of the PDF. A failed run is recorded as an error and does not stop the others.

    The memory is sampled every few milliseconds, so the peaks are approximations:

    - peak memory: sum of the working sets (resident sets on Linux), sampled every 25 ms; it counts the memory shared by the
      processes (code of the browser, libraries, shared memory) more than once;
    - net peak memory: sampled every 100 ms, it counts the shared memory once. On Linux it is the sum of the proportional set
      sizes (PSS, from /proc/<pid>/smaps_rollup: each shared page divided among the processes that share it), the closest
      value to the memory actually used; on Windows the sum of the private working sets, which exclude every shareable page,
      the code of the programs and of their libraries included, so they are less than the real use (for wkhtmltopdf, a
      single process, a few MB instead of about 30) and not comparable with the values of Linux.

    On Linux the tree is read from /proc (all the descendants of the program), because the names of the browser processes are
    not reliable there; on Windows the browser processes are found by name.

    The results are written to the work folder:

    - results.csv: all the runs;
    - results.md: system, versions and a table with the medians, ready for the documentation;
    - the PDFs of the last run of each case and program, and of C6, to compare them.

    wkhtmltopdf is not downloaded by the script: its path is a parameter (-WkHtmlToPdf). The oskhtmltopdf programs are by
    default the artifacts of the current version (build/Publish.ps1): on Windows the zip of net48 and the dotnet tool (net10.0),
    on Linux the single-file executable of the architecture of the system (linux-x64 or linux-arm64). The browser is the one
    found by oskhtmltopdf: run install-browser first to measure the tested build.

    The script is not part of the tests nor of the publication: it is run by hand, when the numbers need to be updated.

.PARAMETER WkHtmlToPdf
    Path of the wkhtmltopdf executable.

.PARAMETER OskHtmlToPdf
    Executables of oskhtmltopdf to measure, as "Label=Path" or only "Path" (the label is then the name of the folder); by
    default the artifacts of the current version.

.PARAMETER InstallBrowser
    Runs install-browser with each oskhtmltopdf program before the measures, so the tested build of the browser is used even
    in a new environment (e.g. a container).

.PARAMETER Runs
    Measured runs of each case and program, after the warm-up run; 5 by default.

.PARAMETER Cases
    Cases to run, e.g. C1,C5; all by default.

.PARAMETER VersionSuffix
    Prerelease suffix of the version of the artifacts, as given to Publish.ps1.

.PARAMETER ArtifactsPath
    Folder of the artifacts; by default artifacts in the root of the solution.

.PARAMETER OutputPath
    Folder in which the work folder is created; by default artifacts/benchmark.

.EXAMPLE
    ./build/Benchmark/Measure-Conversions.ps1 -WkHtmlToPdf 'C:\Tools\wkhtmltopdf\bin\wkhtmltopdf.exe'

.EXAMPLE
    # Linux x64: image of the tests (.NET SDK with PowerShell), started as root to install the official package of
    # wkhtmltopdf with its dependencies; the script then runs as the user of the tests, with the browser installed from scratch
    docker build --tag oskhtmltopdf-linux-tests build/LinuxTests
    docker run --rm -it --init --security-opt seccomp=unconfined --user root --volume "${PWD}:/solution" oskhtmltopdf-linux-tests bash

    # In the container
    curl -sSLo /tmp/wkhtmltox.deb https://github.com/wkhtmltopdf/packaging/releases/download/0.12.6.1-3/wkhtmltox_0.12.6.1-3.jammy_amd64.deb
    apt-get update && apt-get install -y /tmp/wkhtmltox.deb
    runuser -u tester -- pwsh /solution/build/Benchmark/Measure-Conversions.ps1 -WkHtmlToPdf /usr/local/bin/wkhtmltopdf -InstallBrowser

.EXAMPLE
    # A Linux computer without the sources (e.g. a Raspberry Pi): kit created by New-BenchmarkKit.ps1, see its README.md
    ./build/Benchmark/New-BenchmarkKit.ps1 -Runtime linux-arm64

    # On the computer, in the folder of the kit
    bash setup.sh
    bash run-benchmark.sh

.OUTPUTS
    The path of the work folder. The exit code is 0 if all the runs succeeded.
#>
#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $WkHtmlToPdf,
    [string[]] $OskHtmlToPdf = @(),
    [switch] $InstallBrowser,
    [ValidateRange(1, 100)]
    [int] $Runs = 5,
    [string[]] $Cases = @(),
    [string] $VersionSuffix = '',
    [string] $ArtifactsPath = '',
    [string] $OutputPath = ''
)

$ErrorActionPreference = 'Stop'

# Numbers with the dot as decimal separator in the results, whatever the culture of the system
[System.Globalization.CultureInfo]::CurrentCulture = [System.Globalization.CultureInfo]::InvariantCulture

$COMMANDNAME       = 'oskhtmltopdf'
$TOOLPACKAGE       = 'OSKSoft.OSKHtmlToPdf.Cli'
$NUGETORG          = 'https://api.nuget.org/v3/index.json'
$SAMPLEINTERVAL    = 25
$NETSAMPLEEVERY    = 4
$BIGDOCUMENTPAGES  = 200
$CHAPTERS          = 20
$BATCHDOCUMENTS    = 20
$MAXVARIATION      = 10
$COMMONOPTIONS     = @('--quiet', '--page-size', 'A4', '--margin-top', '20', '--margin-bottom', '20', '--margin-left', '15',
                       '--margin-right', '15', '--enable-local-file-access')

# Image of the test documents: a fixed PNG of 240 x 160 pixels (checkerboard with a circle)
$IMAGEBASE64 = @(
    'iVBORw0KGgoAAAANSUhEUgAAAPAAAACgCAIAAAC9uXYyAAADSklEQVR42u3d3U1CURCFUSrxmSKsxOp8thIrsQ4fTAxBRLz8zD4z',
    'KzkNfO6VELnA2T29vJacj7d9ydHbu3dnYL1AG1gv0AbWC7SB9QJtYKANrBdoA+sF2sB6gTawXqANDLSB9QJtYL1AG1gv0AbWCzTQ',
    'QBtYL9AG1gu0gfUCbWC9QAMNtIH1Am1gvUAbWC/QBtYLtF6gDawXaAPrBdrAeoE2sF6g9QJt4D/P+/552wEa6JSBNyN+DG6ggS5A',
    'fD/cQAMdQflWrIEGOojy9ayBBjqO8jWsgQY6lPI21kADHU35v6yBBnoNzReaHgfaE6yjs5Dmr+MJ5eEBemHKl7AGeijopTWfMQ30',
    'RNANNP9mGuhxoNtoPmka6Fmgm2n+aRroQaBbaj4yDfQU0I01H5oGegTo9pq/TQPdH/QQzff+LgzQQAMNdPw3ppgGuix4oOYq00DT',
    '3Mo00EADDTTNqaaBBhpooGlONQ000EADTXOqaaCBBhpomlNNAw000EDTnGoaaKCBBhpooIF2gF4vGNla00ADDTTQQAMNtAP0lPsC',
    'mQYaaKCBBhpooIEGGmgHaKCBBhpooIEGGmiggQb6DOiWFzOSepM7Dt0kCzTQQAMNNNBAAw20AzTQQAMNNNBAAw000EADDbQD9HrB',
    'sBZqBhpooIEGGmigHaBXDUa2SjPQQAMNNNBAA+0AvXAwuCWagQYaaKCZTtUMNNBAA810qmaggQYaaKZTNQMNNNBAM52qGWiggQaa',
    '6VTNQDPdSjPQD/0ZX5qBBhpooFNBzzFd+MPjQD/65oAhv84P9BTQvU2XXw0BdM3dLu1vTgF6Fuh+pkMu7wG68vatxrdaAT0RdA/T',
    'UderAV1/P2LLGwfHgW558eY1f+hmj06m7Qv02qZXfCUEuuClsM1jbaCBXoD10v+rAF38z8rSHzYCGuhQ1m3eTQI66O2k5T4CCjTQ',
    'Qaxbvt8PdPQb/uEfyQca6ALco57IAm1gvUAbGGgD6wXawHqBNrBeoA2sF2iggTawXqANrBdoA+sF2sB6gQYaaAPrBdrAeoE2sF6g',
    'DawXaKCBNrBeoA2sF2gD6wXawHqB1gu0gfUCbWC9QBtYL9AG1gu0XqANrBdoA+sF2sB6N5xPddPS2jKO2PMAAAAASUVORK5CYII='
) -join ''

# Sentences of the text of the documents, combined in a fixed order
$SENTENCES = @(
    'The quick brown fox jumps over the lazy dog while the clock on the wall strikes nine.',
    'Every report starts with a short summary, followed by the details that support its conclusions.',
    'Tables, images and lists are laid out by the browser exactly as they appear on the screen.',
    'A careful reader checks the numbers twice before signing the final version of the document.',
    'The margins of the page leave enough room for the header, the footer and the binding.',
    'Long paragraphs flow from one page to the next without losing a single line of text.',
    'Each chapter of the manual explains one feature, with examples and the expected results.',
    'The warehouse ships the orders received before noon on the same day, except on holidays.'
)

$solutionRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)

if (-not $ArtifactsPath)
{
    $ArtifactsPath = Join-Path $solutionRoot 'artifacts'
}

if (-not $OutputPath)
{
    $OutputPath = Join-Path $ArtifactsPath 'benchmark'
}

# Windows: private working set of a process (PrivateWorkingSetSize of PROCESS_MEMORY_COUNTERS_EX2, Windows 10 1709 and later),
# which System.Diagnostics.Process does not expose
if ($IsWindows -and -not ('Benchmark.ProcessMemory' -as [type]))
{
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

namespace Benchmark
{
    public static class ProcessMemory
    {
        private const uint PROCESSQUERYLIMITEDINFORMATION = 0x1000;
        private const uint PROCESSVMREAD                  = 0x0010;

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryCounters
        {
            public uint    Size;
            public uint    PageFaultCount;
            public UIntPtr PeakWorkingSetSize;
            public UIntPtr WorkingSetSize;
            public UIntPtr QuotaPeakPagedPoolUsage;
            public UIntPtr QuotaPagedPoolUsage;
            public UIntPtr QuotaPeakNonPagedPoolUsage;
            public UIntPtr QuotaNonPagedPoolUsage;
            public UIntPtr PagefileUsage;
            public UIntPtr PeakPagefileUsage;
            public UIntPtr PrivateUsage;
            public UIntPtr PrivateWorkingSetSize;
            public ulong   SharedCommitUsage;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo", SetLastError = true)]
        private static extern bool GetProcessMemoryInfo(IntPtr process, out MemoryCounters counters, uint size);

        // Private working set in bytes, or -1 if the process cannot be opened or read
        public static long GetPrivateWorkingSet(int processId)
        {
            long   result = -1;
            IntPtr handle = OpenProcess(PROCESSQUERYLIMITEDINFORMATION | PROCESSVMREAD, false, processId);

            if (handle != IntPtr.Zero)
            {
                MemoryCounters counters;

                if (GetProcessMemoryInfo(handle, out counters, (uint)Marshal.SizeOf(typeof(MemoryCounters))))
                {
                    result = (long)counters.PrivateWorkingSetSize.ToUInt64();
                }

                CloseHandle(handle);
            }

            return result;
        }
    }
}
'@
}

#region Functions

# Paragraph of fixed text: the sentences from the given index, wrapping around the list
function Get-Paragraph([int] $index, [int] $count = 5)
{
    $text = for ($i = 0; $i -lt $count; $i++)
    {
        $SENTENCES[($index + $i) % $SENTENCES.Count]
    }

    return '<p>' + ($text -join ' ') + '</p>'
}

# Complete HTML document with the given title, style and body
function Get-Document([string] $title, [string] $body, [string] $style = '')
{
    $defaultStyle = 'body { font-family: Arial, Helvetica, sans-serif; font-size: 12pt; line-height: 1.4; } ' `
        + 'table { border-collapse: collapse; } th, td { border: 1px solid #666; padding: 2pt 6pt; } ' `
        + 'th { background: #ddd; } .break { page-break-after: always; }'

    return "<!DOCTYPE html>`n<html><head><meta charset=`"utf-8`"><title>$title</title><style>$defaultStyle $style</style>" `
        + "</head>`n<body>`n$body`n</body></html>`n"
}

# Writes a text file as UTF-8 without byte order mark and with LF line endings, on every system
function Write-TextFile([string] $path, [string] $text)
{
    [System.IO.File]::WriteAllText($path, $text.Replace("`r`n", "`n"), [System.Text.UTF8Encoding]::new($false))
}

# Generates the documents of all the cases in the given folder
function New-TestDocuments([string] $folder)
{
    [System.IO.File]::WriteAllBytes((Join-Path $folder 'image.png'), [System.Convert]::FromBase64String($IMAGEBASE64))

    # C1: text, image and table
    $rows = for ($row = 1; $row -le 20; $row++)
    {
        "<tr><td>$row</td><td>Item $row</td><td>$($row * 3)</td><td>$('{0:0.00}' -f ($row * 12.5))</td><td>$('{0:0.00}' -f ($row * 37.5))</td></tr>"
    }

    $body = '<h1>Single page</h1>' + (Get-Paragraph 0) + (Get-Paragraph 3) `
        + '<p><img src="image.png" width="240" height="160" alt="Image"></p>' `
        + '<table><tr><th>N.</th><th>Description</th><th>Quantity</th><th>Price</th><th>Amount</th></tr>' `
        + ($rows -join "`n") + '</table>' + (Get-Paragraph 5)
    Write-TextFile (Join-Path $folder 'page.html') (Get-Document 'Single page' $body)

    # C2 and C3: one section per page, each closed by a page break
    $sections = for ($section = 1; $section -le $BIGDOCUMENTPAGES; $section++)
    {
        $class = if ($section -lt $BIGDOCUMENTPAGES) { ' class="break"' } else { '' }
        "<div$class><h2>Section $section</h2>" + (Get-Paragraph $section) + (Get-Paragraph ($section + 2)) `
            + (Get-Paragraph ($section + 4)) + '</div>'
    }

    Write-TextFile (Join-Path $folder 'long.html') (Get-Document 'Long document' ($sections -join "`n"))

    # C3: HTML header; the script fills the variables of wkhtmltopdf (query string), oskhtmltopdf fills them by class
    $header = @'
<!DOCTYPE html>
<html><head><meta charset="utf-8">
<script>
function fill() {
    var pairs = document.location.search.substring(1).split('&');
    for (var i = 0; i < pairs.length; i++) {
        var pair = pairs[i].split('=', 2);
        var elements = document.getElementsByClassName(pair[0]);
        for (var j = 0; j < elements.length; j++) {
            elements[j].textContent = decodeURIComponent(pair[1] || '');
        }
    }
}
</script>
<style>body { margin: 0; font-family: Arial, Helvetica, sans-serif; font-size: 9pt; border-bottom: 1px solid #666; }
table { width: 100%; } td.right { text-align: right; }</style>
</head><body onload="fill()">
<table><tr>
<td><b>Benchmark</b> - <span class="title"></span></td>
<td class="right">Page <span class="page"></span> of <span class="topage"></span></td>
</tr></table>
</body></html>
'@
    Write-TextFile (Join-Path $folder 'header.html') $header

    # C4: cover and chapters with headings on two levels
    Write-TextFile (Join-Path $folder 'cover.html') (Get-Document 'Cover' `
        '<div style="text-align: center; margin-top: 100mm;"><h1>Benchmark book</h1><p>Cover of the document</p></div>')

    for ($chapter = 1; $chapter -le $CHAPTERS; $chapter++)
    {
        $parts = for ($part = 1; $part -le 3; $part++)
        {
            "<h2>Part $chapter.$part</h2>" + (Get-Paragraph ($chapter + $part)) + (Get-Paragraph ($chapter + $part + 1)) `
                + (Get-Paragraph ($chapter + $part + 2))
        }

        $name = 'chapter{0:00}.html' -f $chapter
        Write-TextFile (Join-Path $folder $name) (Get-Document "Chapter $chapter" ("<h1>Chapter $chapter</h1>" + ($parts -join "`n")))
    }

    # C5: lines of the batch, all on the page of C1
    $lines = for ($document = 1; $document -le $BATCHDOCUMENTS; $document++)
    {
        'page.html batch{0:00}.pdf' -f $document
    }

    Write-TextFile (Join-Path $folder 'batch.txt') (($lines -join "`n") + "`n")

    # C6: flex and grid, unknown to WebKit of 2012
    $style = '.flex { display: flex; justify-content: space-between; gap: 10px; } ' `
        + '.flex div, .grid div { background: #1e5aa0; color: white; padding: 10px; } ' `
        + '.grid { display: grid; grid-template-columns: 1fr 2fr 1fr; gap: 10px; margin-top: 20px; } ' `
        + '.grid .wide { grid-column: span 2; background: #e6aa28; color: black; } ' `
        + ':root { --accent: #c8283c; } .variable { color: var(--accent); font-weight: bold; }'
    $body = '<h1>Flex and grid</h1><div class="flex"><div>Flex 1</div><div>Flex 2</div><div>Flex 3</div></div>' `
        + '<div class="grid"><div>Grid 1</div><div>Grid 2</div><div>Grid 3</div><div class="wide">Grid 4 (two columns)</div>' `
        + '<div>Grid 5</div></div><p class="variable">Text colored with a CSS variable.</p>' + (Get-Paragraph 1)
    Write-TextFile (Join-Path $folder 'layout.html') (Get-Document 'Flex and grid' $body $style)
}

# Arguments of each case, after the common options; Outputs are the PDFs produced, Input the file for the standard input
function Get-CaseDefinitions
{
    $chapterFiles = for ($chapter = 1; $chapter -le $CHAPTERS; $chapter++)
    {
        'chapter{0:00}.html' -f $chapter
    }

    $batchOutputs = for ($document = 1; $document -le $BATCHDOCUMENTS; $document++)
    {
        'batch{0:00}.pdf' -f $document
    }

    return @(
        [pscustomobject]@{ Name = 'C1'; Timed = $true; Input = '';
            Arguments = @('page.html', 'c1.pdf'); Outputs = @('c1.pdf')
            Description = 'One page with text, image and table' }
        [pscustomobject]@{ Name = 'C2'; Timed = $true; Input = '';
            Arguments = @('--footer-center', '[page] / [topage]', 'long.html', 'c2.pdf'); Outputs = @('c2.pdf')
            Description = "$BIGDOCUMENTPAGES pages with a text footer" }
        [pscustomobject]@{ Name = 'C3'; Timed = $true; Input = '';
            Arguments = @('--header-html', 'header.html', '--header-spacing', '5', 'long.html', 'c3.pdf'); Outputs = @('c3.pdf')
            Description = "$BIGDOCUMENTPAGES pages with an HTML header" }
        [pscustomobject]@{ Name = 'C4'; Timed = $true; Input = '';
            Arguments = @('--outline', 'cover', 'cover.html', 'toc') + $chapterFiles + @('c4.pdf'); Outputs = @('c4.pdf')
            Description = "Cover, table of contents and $CHAPTERS objects with outline" }
        [pscustomobject]@{ Name = 'C5'; Timed = $true; Input = 'batch.txt';
            Arguments = @('--read-args-from-stdin'); Outputs = $batchOutputs
            Description = "$BATCHDOCUMENTS documents like C1 with --read-args-from-stdin" }
        [pscustomobject]@{ Name = 'C6'; Timed = $false; Input = '';
            Arguments = @('layout.html', 'c6.pdf'); Outputs = @('c6.pdf')
            Description = 'Flex and grid (only to compare the PDFs)' }
    )
}

# Programs to measure: wkhtmltopdf and oskhtmltopdf, with the arguments that precede the common options
function Get-Programs([string] $workFolder)
{
    $programs = [System.Collections.Generic.List[object]]::new()
    $wkPath   = (Resolve-Path -LiteralPath $WkHtmlToPdf).Path

    $programs.Add([pscustomobject]@{ Label = 'wkhtmltopdf'; Path = $wkPath; Prefix = @();
        Version = ((& $wkPath --version) -join ' ').Trim(); Browser = ''; BrowserProcess = '' })

    $oskPaths = $OskHtmlToPdf

    if ($oskPaths.Count -eq 0)
    {
        $oskPaths = Get-DefaultOskPrograms $workFolder
    }

    foreach ($entry in $oskPaths)
    {
        $separator = $entry.IndexOf('=')

        if ($separator -gt 0)
        {
            $label = $entry.Substring(0, $separator)
            $path  = $entry.Substring($separator + 1)
        }
        else
        {
            $path  = $entry
            $label = "$COMMANDNAME ($(Split-Path -Leaf (Split-Path -Parent $entry)))"
        }

        $path = (Resolve-Path -LiteralPath $path).Path

        if ($InstallBrowser)
        {
            & $path --language en install-browser | Out-Host

            if ($LASTEXITCODE -ne 0)
            {
                throw "install-browser of $path failed."
            }
        }

        $browser = Get-OskBrowser $path $workFolder

        $programs.Add([pscustomobject]@{ Label = $label; Path = $path; Prefix = @('--language', 'en', 'pdf');
            Version = ((& $path --language en --version) -join ' ').Trim(); Browser = $browser;
            BrowserProcess = (Get-BrowserProcessName $browser) })
    }

    return $programs
}

# Artifacts of the current version: zip of net48 and dotnet tool on Windows, single-file executable on Linux
function Get-DefaultOskPrograms([string] $workFolder)
{
    $props   = [xml](Get-Content -LiteralPath (Join-Path $solutionRoot 'src/Directory.Build.props') -Raw)
    $version = ($props.Project.PropertyGroup | ForEach-Object { $_.VersionPrefix } | Where-Object { $_ } | Select-Object -First 1)

    if ($VersionSuffix)
    {
        $version = "$version-$VersionSuffix"
    }

    $programsFolder = Join-Path $workFolder 'programs'
    $result         = @()

    if ($IsWindows)
    {
        $zipFolder = Join-Path $programsFolder 'net48'
        Expand-Archive -LiteralPath (Join-Path $ArtifactsPath "$COMMANDNAME-$version-win-net48.zip") -DestinationPath $zipFolder
        $result += "$COMMANDNAME net48=$(Join-Path $zipFolder "$COMMANDNAME-$version-win-net48\$COMMANDNAME.exe")"

        # The packages are restored into a new folder, so a package with the same version in the global folder is not used
        $toolFolder = Join-Path $programsFolder 'net10.0'
        $configPath = Join-Path $programsFolder 'nuget.config'
        Write-TextFile $configPath (@"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="artifacts" value="$ArtifactsPath" />
    <add key="nuget.org" value="$NUGETORG" />
  </packageSources>
</configuration>
"@)
        $env:NUGET_PACKAGES = Join-Path $programsFolder 'packages'

        try
        {
            dotnet tool install $TOOLPACKAGE --version $version --tool-path $toolFolder --configfile $configPath | Out-Host

            if ($LASTEXITCODE -ne 0)
            {
                throw "Installation of the dotnet tool $TOOLPACKAGE $version failed."
            }
        }
        finally
        {
            Remove-Item Env:\NUGET_PACKAGES -ErrorAction SilentlyContinue
        }

        $result += "$COMMANDNAME net10.0=$(Join-Path $toolFolder "$COMMANDNAME.exe")"
    }
    else
    {
        # Runtime of the system: linux-x64 or linux-arm64
        $runtime       = 'linux-' + [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
        $archiveFolder = Join-Path $programsFolder $runtime
        New-Item -ItemType Directory -Path $archiveFolder | Out-Null
        tar -xzf (Join-Path $ArtifactsPath "$COMMANDNAME-$version-$runtime.tar.gz") -C $archiveFolder

        if ($LASTEXITCODE -ne 0)
        {
            throw "Extraction of the archive $runtime $version failed."
        }

        $result += "$COMMANDNAME $runtime=$(Join-Path $archiveFolder "$COMMANDNAME-$version-$runtime/$COMMANDNAME")"
    }

    return $result
}

# Browser used by oskhtmltopdf: the line "Browser:" of a conversion without --quiet
function Get-OskBrowser([string] $path, [string] $workFolder)
{
    $page = Join-Path $workFolder 'documents/page.html'
    $pdf  = Join-Path $workFolder 'browser-check.pdf'
    # The whole output is collected first: stopping the pipeline at the first line would not wait for the conversion
    $messages = @(& $path --language en pdf --enable-local-file-access $page $pdf 2>&1 | ForEach-Object { "$_" })
    $line     = $messages | Where-Object { $_ -like 'Browser:*' } | Select-Object -First 1

    Remove-Item -LiteralPath $pdf -ErrorAction SilentlyContinue

    return "$line".Replace('Browser:', '').Trim()
}

# Browser without the path of the executable, which can contain the name of the user: version and origin
function Get-BrowserSummary([string] $browser)
{
    return ($browser -replace ', .+ \(', ' (')
}

# Name of the browser processes, from the line "Browser:" (version, path and origin of the executable); used only on Windows
function Get-BrowserProcessName([string] $browser)
{
    $result = ''

    if ($browser -match ', (.+) \(')
    {
        $result = [System.IO.Path]::GetFileNameWithoutExtension($Matches[1])
    }

    return $result
}

# Memory of the process tree, in bytes. Total: sum of the working sets (resident sets on Linux), which counts the memory shared
# by the processes more than once. Net, only if requested (otherwise -1), counts the shared memory once: proportional set size
# (PSS) on Linux, private working set on Windows; -1 also when it cannot be read for a process of the tree
function Get-TreeMemory([System.Diagnostics.Process] $process, [string] $browserProcess, [bool] $includeNet)
{
    $result = $null

    if ($IsLinux)
    {
        $result = Get-LinuxTreeMemory $process.Id $includeNet
    }
    else
    {
        $result = Get-NamedTreeMemory $process $browserProcess $includeNet
    }

    return $result
}

# Linux: memory of the process and of all its descendants, from /proc. The names of the browser processes are not reliable on
# Linux: the kernel truncates them to 15 characters and Chrome rewrites its command line, which .NET uses to rebuild the full
# name
function Get-LinuxTreeMemory([int] $rootId, [bool] $includeNet)
{
    $children = @{}
    $resident = @{}

    foreach ($directory in [System.IO.Directory]::EnumerateDirectories('/proc'))
    {
        $name = [System.IO.Path]::GetFileName($directory)

        if ($name -match '^\d+$')
        {
            try
            {
                # The name of the process, in parentheses, can contain spaces: the fields are counted after the last ')',
                # from the state (field 3): the parent is field 4, the resident set in pages field 24
                $stat   = [System.IO.File]::ReadAllText("$directory/stat")
                $fields = $stat.Substring($stat.LastIndexOf(')') + 2).Split(' ')
                $id     = [int]$name
                $parent = [int]$fields[1]

                $resident[$id] = [long]$fields[21] * [Environment]::SystemPageSize

                if (-not $children.ContainsKey($parent))
                {
                    $children[$parent] = [System.Collections.Generic.List[int]]::new()
                }

                $children[$parent].Add($id)
            }
            catch
            {
                # Process just ended: no memory to add
            }
        }
    }

    # Visit of the tree from the measured process
    $total   = 0L
    $tree    = [System.Collections.Generic.List[int]]::new()
    $pending = [System.Collections.Generic.Queue[int]]::new()
    $pending.Enqueue($rootId)

    while ($pending.Count -gt 0)
    {
        $id = $pending.Dequeue()

        if ($resident.ContainsKey($id))
        {
            $total += $resident[$id]
            $tree.Add($id)
        }

        if ($children.ContainsKey($id))
        {
            foreach ($child in $children[$id])
            {
                $pending.Enqueue($child)
            }
        }
    }

    # PSS: each page shared by N processes counts 1/N in each of them. The kernel walks the pages of the process to compute it,
    # so it is read only for the processes of the tree and only when requested
    $net = -1L

    if ($includeNet)
    {
        $net = 0L

        foreach ($id in $tree)
        {
            try
            {
                $rollup = [System.IO.File]::ReadAllText("/proc/$id/smaps_rollup")

                if ($rollup -match '(?m)^Pss:\s+(\d+) kB')
                {
                    $net += [long]$Matches[1] * 1KB
                }
            }
            catch
            {
                # Process just ended: no memory to add
            }
        }
    }

    return [pscustomobject]@{ Total = $total; Net = $net }
}

# Windows: memory of the process and of the browser processes descending from it; only the processes with the name of the
# browser are examined, so the sampling stays short
function Get-NamedTreeMemory([System.Diagnostics.Process] $process, [string] $browserProcess, [bool] $includeNet)
{
    $tree = [System.Collections.Generic.List[System.Diagnostics.Process]]::new()
    $tree.Add($process)

    $candidates = @()

    if ($browserProcess)
    {
        $candidates = @(Get-Process -Name $browserProcess -ErrorAction SilentlyContinue)
    }

    if ($candidates.Count -gt 0)
    {
        $parents = @{}

        foreach ($candidate in $candidates)
        {
            try
            {
                $parents[$candidate.Id] = $candidate.Parent.Id
            }
            catch
            {
                $parents[$candidate.Id] = 0
            }
        }

        foreach ($candidate in $candidates)
        {
            # Walks up the parents among the browser processes, until the measured process or an unrelated one
            $current = $parents[$candidate.Id]
            $depth   = 0

            while ($current -and $current -ne $process.Id -and $parents.ContainsKey($current) -and $depth -lt 10)
            {
                $current = $parents[$current]
                $depth++
            }

            if ($current -eq $process.Id)
            {
                $tree.Add($candidate)
            }
        }
    }

    $total = 0L
    $net   = if ($includeNet) { 0L } else { -1L }

    foreach ($member in $tree)
    {
        try
        {
            if ($member -eq $process)
            {
                $member.Refresh()
            }

            $total += $member.WorkingSet64

            if ($net -ge 0)
            {
                # -1 if the private working set cannot be read: the whole sample of the net memory is discarded
                $private = [Benchmark.ProcessMemory]::GetPrivateWorkingSet($member.Id)
                $net     = if ($private -ge 0) { $net + $private } else { -1L }
            }
        }
        catch
        {
            # Process just ended: no memory to add
        }
    }

    return [pscustomobject]@{ Total = $total; Net = $net }
}

# Number of pages of a PDF: the largest /Count of the objects of type /Pages (PDFs without object streams)
function Get-PdfPages([string] $path)
{
    $text  = [System.Text.Encoding]::Latin1.GetString([System.IO.File]::ReadAllBytes($path))
    $pages = 0

    foreach ($object in ($text -split 'endobj'))
    {
        if ($object -match '/Type\s*/Pages(?![A-Za-z])' -and $object -match '/Count\s+(\d+)')
        {
            $pages = [Math]::Max($pages, [int]$Matches[1])
        }
    }

    return $pages
}

# Runs a program once and measures time, peak memory, size and pages of the outputs
function Invoke-Conversion($program, $case, [string] $folder)
{
    foreach ($output in $case.Outputs)
    {
        Remove-Item -LiteralPath (Join-Path $folder $output) -ErrorAction SilentlyContinue
    }

    $startInfo = [System.Diagnostics.ProcessStartInfo]::new($program.Path)
    $startInfo.WorkingDirectory       = $folder
    $startInfo.UseShellExecute        = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError  = $true
    $startInfo.RedirectStandardInput  = [bool]$case.Input

    foreach ($argument in ($program.Prefix + $COMMONOPTIONS + $case.Arguments))
    {
        $startInfo.ArgumentList.Add($argument)
    }

    $peak      = 0L
    $netPeak   = -1L
    $sample    = 0
    $stopwatch = [System.Diagnostics.Stopwatch]::StartNew()
    $process   = [System.Diagnostics.Process]::Start($startInfo)

    # Both the streams are read asynchronously, so a full pipe never blocks the program
    $outputTask = $process.StandardOutput.ReadToEndAsync()
    $errorTask  = $process.StandardError.ReadToEndAsync()

    if ($case.Input)
    {
        $process.StandardInput.Write([System.IO.File]::ReadAllText((Join-Path $folder $case.Input)))
        $process.StandardInput.Close()
    }

    # The net memory is read every few samples, because the PSS of Linux is expensive to compute (the first sample included)
    while (-not $process.WaitForExit($SAMPLEINTERVAL))
    {
        $memory  = Get-TreeMemory $process $program.BrowserProcess (($sample % $NETSAMPLEEVERY) -eq 0)
        $peak    = [Math]::Max($peak, $memory.Total)
        $netPeak = [Math]::Max($netPeak, $memory.Net)
        $sample++
    }

    $process.WaitForExit()
    $stopwatch.Stop()

    $errorText = $errorTask.Result.Trim()
    $null      = $outputTask.Result
    $bytes     = 0L
    $pages     = 0
    $missing   = @()

    foreach ($output in $case.Outputs)
    {
        $path = Join-Path $folder $output

        if (Test-Path -LiteralPath $path)
        {
            $bytes += (Get-Item -LiteralPath $path).Length
            $pages += Get-PdfPages $path
        }
        else
        {
            $missing += $output
        }
    }

    $message = ''

    if ($process.ExitCode -ne 0 -or $missing.Count -gt 0)
    {
        $message = "Exit code $($process.ExitCode)"

        if ($missing.Count -gt 0)
        {
            $message += ", missing $($missing -join ' ')"
        }

        if ($errorText)
        {
            $message += ": $(($errorText -split "`n" | Select-Object -First 3) -join ' / ')"
        }
    }

    return [pscustomobject]@{
        Seconds  = $stopwatch.Elapsed.TotalSeconds
        PeakMB   = [Math]::Round($peak / 1MB, 1)
        NetMB    = if ($netPeak -ge 0) { [Math]::Round($netPeak / 1MB, 1) } else { $null }
        PdfBytes = $bytes
        Pages    = $pages
        ExitCode = $process.ExitCode
        Error    = $message
    }
}

# Median of a list of numbers
function Get-Median([double[]] $values)
{
    $sorted = $values | Sort-Object
    $count  = $sorted.Count
    $result = 0.0

    if ($count -gt 0)
    {
        if ($count % 2 -eq 1)
        {
            $result = $sorted[[int][Math]::Floor($count / 2)]
        }
        else
        {
            $result = ($sorted[$count / 2 - 1] + $sorted[$count / 2]) / 2
        }
    }

    return $result
}

# Coefficient of variation (standard deviation / mean) of a list of numbers, in percent
function Get-Variation([double[]] $values)
{
    $result = 0.0

    if ($values.Count -gt 1)
    {
        $mean     = ($values | Measure-Object -Average).Average
        $variance = ($values | ForEach-Object { ($_ - $mean) * ($_ - $mean) } | Measure-Object -Sum).Sum / ($values.Count - 1)
        $result   = [Math]::Sqrt($variance) / $mean * 100
    }

    return $result
}

# Operating system, processor and memory of the computer
function Get-SystemDescription
{
    $processor = ''
    $memory    = 0L

    if ($IsWindows)
    {
        $processor = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name
        $memory    = (Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory
    }
    else
    {
        $processor = ((Get-Content /proc/cpuinfo | Where-Object { $_ -like 'model name*' } | Select-Object -First 1) -split ':', 2)[1]
        $memory    = [long](((Get-Content /proc/meminfo | Where-Object { $_ -like 'MemTotal*' }) -replace '[^0-9]', '')) * 1KB

        # ARM: /proc/cpuinfo has no model name; the core comes from lscpu, the board (e.g. Raspberry Pi) from the device tree
        if (-not "$processor".Trim())
        {
            $parts = @()

            if (Get-Command lscpu -ErrorAction SilentlyContinue)
            {
                # Labels of lscpu in English, whatever the language of the system
                $language   = $env:LC_ALL
                $env:LC_ALL = 'C'

                try
                {
                    $line = lscpu | Where-Object { $_ -like 'Model name:*' } | Select-Object -First 1
                }
                finally
                {
                    $env:LC_ALL = $language
                }

                $parts += "$(("$line" -split ':', 2)[1])".Trim()
            }

            if (Test-Path -LiteralPath '/proc/device-tree/model')
            {
                $parts += (Get-Content -LiteralPath '/proc/device-tree/model' -Raw).Trim([char]0, ' ', "`n")
            }

            $processor = ($parts | Where-Object { $_ }) -join ', '
        }
    }

    return [pscustomobject]@{
        System    = [System.Runtime.InteropServices.RuntimeInformation]::OSDescription
        Processor = "$processor".Trim() + " ($([Environment]::ProcessorCount) logical processors)"
        Memory    = '{0:0.0} GB' -f ($memory / 1GB)
    }
}

#endregion

$workFolder = Join-Path $OutputPath (Get-Date -Format 'yyyyMMdd-HHmmss')
$documents  = Join-Path $workFolder 'documents'
New-Item -ItemType Directory -Path $documents -Force | Out-Null
$workFolder = (Resolve-Path -LiteralPath $workFolder).Path
$documents  = (Resolve-Path -LiteralPath $documents).Path

New-TestDocuments $documents

$caseList = Get-CaseDefinitions

# The names can also arrive as a single argument separated by commas (pwsh -File)
$caseNames = @($Cases | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })

if ($caseNames.Count -gt 0)
{
    $caseList = @($caseList | Where-Object { $caseNames -contains $_.Name })
}

$programs = Get-Programs $workFolder
$system   = Get-SystemDescription
$results  = [System.Collections.Generic.List[object]]::new()

Write-Host "Work folder: $workFolder"
Write-Host "System: $($system.System); $($system.Processor); $($system.Memory)"

foreach ($program in $programs)
{
    Write-Host "Program: $($program.Label): $($program.Version) $($program.Browser)"
}

foreach ($case in $caseList)
{
    foreach ($program in $programs)
    {
        # Each program converts in its own copy of the documents, where its last PDFs remain
        $folder = Join-Path $workFolder ($program.Label -replace '[^A-Za-z0-9.]+', '-')

        if (-not (Test-Path -LiteralPath $folder))
        {
            Copy-Item -LiteralPath $documents -Destination $folder -Recurse
        }

        $runCount = if ($case.Timed) { $Runs } else { 0 }

        # Run 0 is the warm-up (and the only run of the cases without time)
        for ($run = 0; $run -le $runCount; $run++)
        {
            $measure = Invoke-Conversion $program $case $folder
            $results.Add([pscustomobject]@{
                Case     = $case.Name
                Program  = $program.Label
                Run      = $run
                Seconds  = [Math]::Round($measure.Seconds, 3)
                PeakMB   = $measure.PeakMB
                NetMB    = $measure.NetMB
                PdfBytes = $measure.PdfBytes
                Pages    = $measure.Pages
                ExitCode = $measure.ExitCode
                Error    = $measure.Error
            })

            $status = if ($measure.Error) { "ERROR $($measure.Error)" } else { '{0:0.000} s, {1} MB, net {2} MB' -f $measure.Seconds, $measure.PeakMB, $measure.NetMB }
            Write-Host ("{0} {1,-22} run {2}: {3}" -f $case.Name, $program.Label, $run, $status)
        }
    }
}

$results | Export-Csv -LiteralPath (Join-Path $workFolder 'results.csv') -Encoding utf8

# Table of the medians: only the measured runs that succeeded; the variation flags the cases outside the limit
$lines = [System.Collections.Generic.List[string]]::new()
$lines.Add('# Conversion times')
$lines.Add('')
$lines.Add("Measured on $(Get-Date -Format 'yyyy-MM-dd HH:mm') with build/Benchmark/Measure-Conversions.ps1, $Runs runs after a warm-up run.")
$lines.Add('')
$lines.Add("- System: $($system.System)")
$lines.Add("- Processor: $($system.Processor)")
$lines.Add("- Memory: $($system.Memory)")

foreach ($program in $programs)
{
    $browser = if ($program.Browser) { ", browser $(Get-BrowserSummary $program.Browser)" } else { '' }
    $lines.Add("- $($program.Label): $($program.Version)$browser")
}

$lines.Add('')
$lines.Add('| Case | Description | Program | Time (s, median) | Variation (%) | Peak memory (MB, median) | Net peak memory (MB, median) | PDF (KB) | Pages | Errors |')
$lines.Add('| ---  | ---         | ---     | ---:             | ---:          | ---:                     | ---:                         | ---:     | ---:  | ---:   |')

$failed = 0

foreach ($case in $caseList)
{
    foreach ($program in $programs)
    {
        $measured = @($results | Where-Object { $_.Case -eq $case.Name -and $_.Program -eq $program.Label -and ($_.Run -gt 0 -or -not $case.Timed) })
        $valid    = @($measured | Where-Object { -not $_.Error })
        $errors   = $measured.Count - $valid.Count
        $failed  += @($results | Where-Object { $_.Case -eq $case.Name -and $_.Program -eq $program.Label -and $_.Error }).Count

        if ($valid.Count -gt 0)
        {
            $last = $valid[-1]

            if ($case.Timed)
            {
                $variation = Get-Variation ($valid | ForEach-Object { $_.Seconds })
                $flag      = if ($variation -gt $MAXVARIATION) { ' (!)' } else { '' }
                $time      = '{0:0.00}' -f (Get-Median ($valid | ForEach-Object { $_.Seconds }))
                $spread    = '{0:0.0}{1}' -f $variation, $flag
                $memory    = '{0:0}' -f (Get-Median ($valid | ForEach-Object { $_.PeakMB }))
                $netValues = @($valid | Where-Object { $null -ne $_.NetMB } | ForEach-Object { $_.NetMB })
                $net       = if ($netValues.Count -gt 0) { '{0:0}' -f (Get-Median $netValues) } else { '-' }
            }
            else
            {
                $time   = '-'
                $spread = '-'
                $memory = '-'
                $net    = '-'
            }

            $lines.Add(('| {0} | {1} | {2} | {3} | {4} | {5} | {6} | {7:0} | {8} | {9} |' -f $case.Name, $case.Description,
                $program.Label, $time, $spread, $memory, $net, ($last.PdfBytes / 1KB), $last.Pages, $errors))
        }
        else
        {
            $lines.Add("| $($case.Name) | $($case.Description) | $($program.Label) | - | - | - | - | - | - | $errors |")
        }
    }
}

$lines.Add('')
$netKind = if ($IsLinux) { 'proportional set sizes (PSS: each shared page divided among the processes that share it,' } `
    else { 'private working sets (without the shareable pages, code of the programs and libraries included,' }
$lines.Add("Variation: standard deviation of the times divided by their mean; (!) marks a value above $MAXVARIATION%. Peak memory:")
$lines.Add('sum of the working sets of the program and of the browser processes started by it, sampled every')
$netNote = if ($IsLinux) { 'close to the memory actually used' } else { 'less than the memory actually used' }
$lines.Add("$SAMPLEINTERVAL ms; it counts the memory shared by the processes more than once. Net peak memory: sum of their")
$lines.Add("$netKind sampled every $($SAMPLEINTERVAL * $NETSAMPLEEVERY) ms): $netNote. The PDFs of the last run are in")
$lines.Add('the folder of each program.')

Write-TextFile (Join-Path $workFolder 'results.md') (($lines -join "`n") + "`n")

Write-Host ''
Write-Host ($lines -join "`n")
Write-Output $workFolder

exit $failed
