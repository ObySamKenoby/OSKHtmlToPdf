<#
.SYNOPSIS
    Checks that the notices of the third party components list exactly the packages distributed with OSKHtmlToPdf.

.DESCRIPTION
    Reads the package graphs of the distributed artifacts with dotnet list package --include-transitive --format json:

    - library      the OSKHtmlToPdf package (netstandard2.0), whose dependencies NuGet installs with it;
    - CLI net48    the command line program for .NET Framework 4.8 (zip for Windows);
    - CLI net10.0  the command line program for .NET 10 (self-contained executables and dotnet tool).

    and compares them with THIRD-PARTY-NOTICES.txt, where every package has a line in the form

        - <id> <version> - used by: <artifacts>

    The check fails if a package of a graph has no line, if the version or the artifacts of a line differ from the graphs, or
    if a line names a package that is no longer in any graph. NETStandard.Library and Microsoft.NETCore.Platforms are
    excluded: the SDK references them implicitly for netstandard2.0, they are not dependencies of the library package and they
    contain only reference assemblies and the runtime graph.

    Then it checks THIRD-PARTY-NOTICES-DOTNET.txt: every "License notice for ..." title of the THIRD-PARTY-NOTICES.TXT files
    included in the packages of the graphs (packages of the .NET team, read from the global packages folder) and of the
    files passed with -AdditionalNoticeFiles (e.g. the notices of the runtime pack of the self-contained executables) must be
    present. The comparison is by title: a title already present with a different version of the text (e.g. Zlib) is
    accepted.

.PARAMETER NoticesPath
    Notices of the third party components; by default THIRD-PARTY-NOTICES.txt in the root of the solution.

.PARAMETER DotNetNoticesPath
    Notices of the .NET runtime and libraries; by default THIRD-PARTY-NOTICES-DOTNET.txt in the root of the solution.

.PARAMETER AdditionalNoticeFiles
    Other THIRD-PARTY-NOTICES.TXT files of the .NET team whose titles must be in DotNetNoticesPath.

.EXAMPLE
    ./build/Check-Notices.ps1

.OUTPUTS
    The differences found, or a confirmation. The exit code is 0 if the notices are complete and up to date.
#>
[CmdletBinding()]
param(
    [string]   $NoticesPath           = '',
    [string]   $DotNetNoticesPath     = '',
    [string[]] $AdditionalNoticeFiles = @()
)

$ErrorActionPreference = 'Stop'

$IMPLICITPACKAGES   = @('NETStandard.Library', 'Microsoft.NETCore.Platforms')
$PACKAGELINEPATTERN = '^- (?<id>\S+) (?<version>\S+) - used by: (?<usedBy>.+)$'
$NOTICETITLEPATTERN = '^License notice for (?<title>.+?)\s*$'
$PACKAGENOTICESFILE = 'THIRD-PARTY-NOTICES.TXT'

$solutionRoot = Split-Path -Parent $PSScriptRoot
if (-not $NoticesPath)
{
    $NoticesPath = Join-Path $solutionRoot 'THIRD-PARTY-NOTICES.txt'
}
if (-not $DotNetNoticesPath)
{
    $DotNetNoticesPath = Join-Path $solutionRoot 'THIRD-PARTY-NOTICES-DOTNET.txt'
}

# Distributed artifacts: project, target framework and name used in the notices, in the order of the "used by" lists
$artifacts = @(
    [pscustomobject]@{ Project = 'src/OSKHtmlToPdf/OSKHtmlToPdf.csproj';         Framework = 'netstandard2.0'; Name = 'library' }
    [pscustomobject]@{ Project = 'src/OSKHtmlToPdf.Cli/OSKHtmlToPdf.Cli.csproj'; Framework = 'net48';          Name = 'CLI net48' }
    [pscustomobject]@{ Project = 'src/OSKHtmlToPdf.Cli/OSKHtmlToPdf.Cli.csproj'; Framework = 'net10.0';        Name = 'CLI net10.0' }
)

# Reads the titles of the license notices of a THIRD-PARTY-NOTICES file of the .NET team
function Get-NoticeTitles([string] $path)
{
    Get-Content -LiteralPath $path -Encoding UTF8 |
        ForEach-Object { if ($_ -match $NOTICETITLEPATTERN) { $Matches['title'] } }
}

$errors = [System.Collections.Generic.List[string]]::new()

#region Package graphs

# Key "id version" -> artifacts that use the package, in the order of $artifacts
$expected = [ordered]@{}
$graphs   = @{}

foreach ($project in ($artifacts.Project | Select-Object -Unique))
{
    $projectPath = Join-Path $solutionRoot $project
    dotnet restore $projectPath --verbosity quiet | Out-Host
    if ($LASTEXITCODE -ne 0)
    {
        throw "Restore of $project failed."
    }

    $json = dotnet list $projectPath package --include-transitive --format json
    if ($LASTEXITCODE -ne 0)
    {
        throw "Listing of the packages of $project failed."
    }
    $graphs[$project] = ($json -join "`n") | ConvertFrom-Json
}

foreach ($artifact in $artifacts)
{
    $framework = $graphs[$artifact.Project].projects[0].frameworks | Where-Object { $_.framework -eq $artifact.Framework }
    if (-not $framework)
    {
        throw "Framework $($artifact.Framework) not found in $($artifact.Project)."
    }

    $packages = @($framework.topLevelPackages) + @($framework.transitivePackages) |
        Where-Object { $_ -and $IMPLICITPACKAGES -notcontains $_.id }

    foreach ($package in $packages)
    {
        $key = "$($package.id) $($package.resolvedVersion)"
        if (-not $expected.Contains($key))
        {
            $expected[$key] = [System.Collections.Generic.List[string]]::new()
        }
        $expected[$key].Add($artifact.Name)
    }
}

#endregion

#region THIRD-PARTY-NOTICES.txt

# Key "id version" -> "used by" list written in the notices
$listed = @{}
foreach ($line in (Get-Content -LiteralPath $NoticesPath -Encoding UTF8))
{
    if ($line -match $PACKAGELINEPATTERN)
    {
        $key = "$($Matches['id']) $($Matches['version'])"
        if ($listed.ContainsKey($key))
        {
            $errors.Add("Package listed twice in the notices: $key")
        }
        $listed[$key] = $Matches['usedBy'].Trim()
    }
}

foreach ($key in $expected.Keys)
{
    $usedBy = $expected[$key] -join ', '
    if (-not $listed.ContainsKey($key))
    {
        $errors.Add("Package missing from the notices: - $key - used by: $usedBy")
    }
    elseif ($listed[$key] -ne $usedBy)
    {
        $errors.Add("Package with different artifacts in the notices: - $key - used by: $usedBy (listed: $($listed[$key]))")
    }
}

foreach ($key in $listed.Keys)
{
    if (-not $expected.Contains($key))
    {
        $errors.Add("Package in the notices but not in the graphs (removed or with another version): $key")
    }
}

#endregion

#region THIRD-PARTY-NOTICES-DOTNET.txt

$dotNetTitles = @(Get-NoticeTitles $DotNetNoticesPath)

# Global packages folder: the line of the output is "global-packages: <path>"
$globalPackages = ((dotnet nuget locals global-packages --list) -join '') -replace '^[^:]*:\s*', ''

$noticeFiles = [System.Collections.Generic.List[string]]::new()
foreach ($key in $expected.Keys)
{
    $id, $version = $key.Split(' ')
    $packageFolder = Join-Path (Join-Path $globalPackages $id.ToLowerInvariant()) $version.ToLowerInvariant()
    $noticeFile = Get-ChildItem -LiteralPath $packageFolder -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -ieq $PACKAGENOTICESFILE } | Select-Object -First 1
    if ($noticeFile)
    {
        $noticeFiles.Add($noticeFile.FullName)
    }
}
$noticeFiles.AddRange([string[]] $AdditionalNoticeFiles)

foreach ($noticeFile in $noticeFiles)
{
    foreach ($title in (Get-NoticeTitles $noticeFile))
    {
        if ($dotNetTitles -notcontains $title)
        {
            $errors.Add("Notice missing from $(Split-Path -Leaf $DotNetNoticesPath): ""$title"" (from $noticeFile)")
        }
    }
}

#endregion

if ($errors.Count -gt 0)
{
    $errors | Select-Object -Unique | ForEach-Object { Write-Host $_ -ForegroundColor Red }
    $exitCode = 1
}
else
{
    Write-Host "Notices up to date: $($expected.Count) packages, $($noticeFiles.Count) notice files of the .NET team."
    $exitCode = 0
}

exit $exitCode
