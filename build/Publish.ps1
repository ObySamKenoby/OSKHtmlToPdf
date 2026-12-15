<#
.SYNOPSIS
    Produces the distributable artifacts of OSKHtmlToPdf: NuGet packages, dotnet tool and executables.

.DESCRIPTION
    Runs, in order:

    1. the check of the notices (build/Check-Notices.ps1), with the notices of the runtime packs of the self-contained
       executables, which are restored first because they change with the SDK;
    2. the Release build of the solution and, with -RunTests, its tests;
    3. the packages: library (.nupkg and .snupkg) and dotnet tool (OSKSoft.OSKHtmlToPdf.Cli, command "oskhtmltopdf");
    4. the executables:
       - oskhtmltopdf-<version>-win-net48.zip: framework-dependent output of net48, with OSKHtmlToPdf.Cli.exe and its
         .exe.config renamed to oskhtmltopdf.exe and oskhtmltopdf.exe.config (the .NET Framework reads the binding redirects
         from the configuration file named after the executable; the satellite assemblies are searched by assembly name and
         keep theirs);
       - oskhtmltopdf-<version>-<rid>.tar.gz for linux-x64, linux-arm64, osx-x64 and osx-arm64: self-contained single file of
         net10.0, renamed to oskhtmltopdf and stored with the execute permission. No trimming and no AOT (PuppeteerSharp
         serializes with reflection), globalization not invariant (Italian messages); the satellite assemblies are inside
         the single file, which is compressed;
       every archive contains a folder with its own name, with the program, LICENSE and the two files of notices, without
       PDB and XML documentation files;
    5. SHA256SUMS.txt with the hash of every artifact, in the format of sha256sum.

    The build is deterministic (ContinuousIntegrationBuild). The artifacts go in a new folder: an existing one is removed
    first. The executables of the runtimes not verified yet (macOS, intervention 001) are produced, with a warning that
    they must not be distributed.

.PARAMETER VersionSuffix
    Prerelease suffix of the version (e.g. preview.1); empty for a release. The version prefix is the VersionPrefix of
    src/Directory.Build.props.

.PARAMETER RunTests
    Runs the tests of the solution (Release) after the build; the tests of the category Download are excluded by
    test.runsettings.

.PARAMETER OutputPath
    Folder of the artifacts; by default artifacts in the root of the solution.

.EXAMPLE
    ./build/Publish.ps1

.EXAMPLE
    ./build/Publish.ps1 -VersionSuffix preview.1 -RunTests

.OUTPUTS
    The list of the artifacts with size and SHA-256 hash. The exit code is 0 if all the artifacts were produced.
#>
#Requires -Version 7.4
[CmdletBinding()]
param(
    [string] $VersionSuffix = '',
    [switch] $RunTests,
    [string] $OutputPath    = ''
)

$ErrorActionPreference = 'Stop'

$COMMANDNAME        = 'oskhtmltopdf'
$CLIASSEMBLYNAME    = 'OSKHtmlToPdf.Cli'
$SOLUTIONFILE       = 'OSKHtmlToPdf.slnx'
$LIBRARYPROJECT     = 'src/OSKHtmlToPdf/OSKHtmlToPdf.csproj'
$CLIPROJECT         = 'src/OSKHtmlToPdf.Cli/OSKHtmlToPdf.Cli.csproj'
$NETFRAMEWORK       = 'net48'
$NETCORE            = 'net10.0'
$NETCORERUNTIME     = 'Microsoft.NETCore.App'
$PACKAGENOTICESFILE = 'THIRD-PARTY-NOTICES.TXT'
$LICENSEFILES       = @('LICENSE', 'THIRD-PARTY-NOTICES.txt', 'THIRD-PARTY-NOTICES-DOTNET.txt')
$EXCLUDEDEXTENSIONS = @('.pdb', '.xml')
$CHECKSUMSFILE      = 'SHA256SUMS.txt'
$EXECUTABLEMODE     = [System.IO.UnixFileMode] 0x1ED    # rwxr-xr-x (0755), also for the folders
$FILEMODE           = [System.IO.UnixFileMode] 0x1A4    # rw-r--r-- (0644)

# Runtimes of the self-contained executables
$RUNTIMES = @('linux-x64', 'linux-arm64', 'osx-x64', 'osx-arm64')

# Runtimes not verified yet, with the open intervention: their executables are produced but must not be distributed.
# Remove a runtime when the intervention is closed.
$UNVERIFIEDRUNTIMES = @{
    'osx-x64'     = '001'
    'osx-arm64'   = '001'
}

$solutionRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutputPath)
{
    $OutputPath = Join-Path $solutionRoot 'artifacts'
}
$stagingFolder = Join-Path ([System.IO.Path]::GetTempPath()) ('oskhtmltopdf-publish-' + [System.Guid]::NewGuid().ToString('N'))
$exitCode      = 1

# Common properties of the msbuild commands and common arguments of the build, pack and publish commands
$propertyArguments = @('-p:Configuration=Release', '-p:ContinuousIntegrationBuild=true')
if ($VersionSuffix)
{
    $propertyArguments += "-p:VersionSuffix=$VersionSuffix"
}
$buildArguments = @('--configuration', 'Release') + $propertyArguments

#region Functions

# Runs dotnet with the given arguments and stops the script if it fails
function Invoke-DotNet([string[]] $arguments)
{
    & dotnet @arguments | Out-Host
    if ($LASTEXITCODE -ne 0)
    {
        throw "dotnet $($arguments -join ' ') failed with exit code $LASTEXITCODE."
    }
}

# Copies LICENSE and the notices of the solution into a folder
function Copy-LicenseFiles([string] $destinationFolder)
{
    foreach ($licenseFile in $LICENSEFILES)
    {
        Copy-Item -LiteralPath (Join-Path $solutionRoot $licenseFile) -Destination $destinationFolder
    }
}

# Notices of the runtime pack and of the single-file host pack of a runtime, restored if missing. The packs are the ones
# chosen by the SDK for a self-contained single file (latest patch known to the SDK), so they change with the SDK.
function Get-RuntimeNoticeFiles([string] $runtime, [string] $globalPackages)
{
    $packProperties = @("-p:RuntimeIdentifier=$runtime", '-p:SelfContained=true', '-p:PublishSingleFile=true')
    Invoke-DotNet (@('restore', $CLIPROJECT, '--verbosity', 'quiet') + $packProperties)

    $json = dotnet msbuild $CLIPROJECT "-p:TargetFramework=$NETCORE" @packProperties -t:ResolveFrameworkReferences `
        -getItem:RuntimePack -getItem:SingleFileHostPack
    if ($LASTEXITCODE -ne 0)
    {
        throw "Resolution of the runtime packs of $runtime failed."
    }
    $items = ($json -join "`n") | ConvertFrom-Json
    $packs = @($items.Items.RuntimePack | Where-Object { $_.FrameworkName -eq $NETCORERUNTIME }) +
        @($items.Items.SingleFileHostPack)

    foreach ($pack in $packs)
    {
        $noticeFile = Join-Path $globalPackages `
            (Join-Path $pack.NuGetPackageId.ToLowerInvariant() (Join-Path $pack.NuGetPackageVersion $PACKAGENOTICESFILE))
        if (-not (Test-Path -LiteralPath $noticeFile))
        {
            throw "Notices of the pack $($pack.NuGetPackageId) $($pack.NuGetPackageVersion) not found: $noticeFile"
        }
        $noticeFile
    }
}

# Writes a .tar.gz with the files of a folder inside a folder with the same name; the executables get the execute permission,
# which the file systems of Windows do not keep
function New-TarGzArchive([string] $sourceFolder, [string] $archivePath, [string[]] $executableNames)
{
    $baseName   = Split-Path -Leaf $sourceFolder
    $fileStream = [System.IO.File]::Create($archivePath)
    try
    {
        $gzipStream = [System.IO.Compression.GZipStream]::new($fileStream, [System.IO.Compression.CompressionLevel]::Optimal)
        $tarWriter  = [System.Formats.Tar.TarWriter]::new($gzipStream, [System.Formats.Tar.TarEntryFormat]::Pax, $false)
        try
        {
            $folderEntry      = [System.Formats.Tar.PaxTarEntry]::new([System.Formats.Tar.TarEntryType]::Directory, "$baseName/")
            $folderEntry.Mode = $EXECUTABLEMODE
            $tarWriter.WriteEntry($folderEntry)

            foreach ($file in (Get-ChildItem -LiteralPath $sourceFolder -File | Sort-Object Name))
            {
                $entry                  = [System.Formats.Tar.PaxTarEntry]::new(
                    [System.Formats.Tar.TarEntryType]::RegularFile, "$baseName/$($file.Name)")
                $entry.Mode             = if ($executableNames -contains $file.Name) { $EXECUTABLEMODE } else { $FILEMODE }
                $entry.ModificationTime = $file.LastWriteTimeUtc
                $dataStream             = [System.IO.File]::OpenRead($file.FullName)
                try
                {
                    $entry.DataStream = $dataStream
                    $tarWriter.WriteEntry($entry)
                }
                finally
                {
                    $dataStream.Dispose()
                }
            }
        }
        finally
        {
            # The tar writer closes the gzip stream, which writes its trailer
            $tarWriter.Dispose()
            $gzipStream.Dispose()
        }
    }
    finally
    {
        $fileStream.Dispose()
    }
}

#endregion

try
{
    Push-Location $solutionRoot

    # Version of the artifacts, the same for the library and the command line program
    $version = (dotnet msbuild $LIBRARYPROJECT -getProperty:Version @propertyArguments | Select-Object -Last 1).Trim()
    if ($LASTEXITCODE -ne 0 -or -not $version)
    {
        throw 'Reading of the version failed.'
    }
    Write-Host "Version $version" -ForegroundColor Cyan

    if (Test-Path -LiteralPath $OutputPath)
    {
        Remove-Item -LiteralPath $OutputPath -Recurse -Force
    }
    New-Item -ItemType Directory -Path $OutputPath    | Out-Null
    New-Item -ItemType Directory -Path $stagingFolder | Out-Null
    $OutputPath = (Resolve-Path -LiteralPath $OutputPath).Path

    #region Notices

    Write-Host 'Checking the notices' -ForegroundColor Cyan
    $globalPackages     = ((dotnet nuget locals global-packages --list) -join '') -replace '^[^:]*:\s*', ''
    $runtimeNoticeFiles = @($RUNTIMES | ForEach-Object { Get-RuntimeNoticeFiles $_ $globalPackages }) | Select-Object -Unique

    & (Join-Path $PSScriptRoot 'Check-Notices.ps1') -AdditionalNoticeFiles $runtimeNoticeFiles
    if ($LASTEXITCODE -ne 0)
    {
        throw 'The notices are not up to date: no artifact produced.'
    }

    #endregion

    #region Build, tests and packages

    Write-Host 'Building the solution' -ForegroundColor Cyan
    Invoke-DotNet (@('build', $SOLUTIONFILE) + $buildArguments)

    if ($RunTests)
    {
        Write-Host 'Running the tests' -ForegroundColor Cyan
        Invoke-DotNet (@('test', $SOLUTIONFILE, '--no-build') + $buildArguments)
    }

    Write-Host 'Packing the library and the dotnet tool' -ForegroundColor Cyan
    Invoke-DotNet (@('pack', $LIBRARYPROJECT, '--output', $OutputPath) + $buildArguments)
    Invoke-DotNet (@('pack', $CLIPROJECT, '--output', $OutputPath, '-p:PackTool=true') + $buildArguments)

    #endregion

    #region Executables

    $archiveBaseName = "$COMMANDNAME-$version"

    # .NET Framework 4.8: framework-dependent folder in a zip, with the executable and its configuration renamed together
    Write-Host "Publishing $NETFRAMEWORK" -ForegroundColor Cyan
    $publishFolder = Join-Path $stagingFolder $NETFRAMEWORK
    $archiveFolder = Join-Path $stagingFolder "$archiveBaseName-win-$NETFRAMEWORK"
    Invoke-DotNet (@('publish', $CLIPROJECT, '--framework', $NETFRAMEWORK, '--output', $publishFolder) + $buildArguments)

    New-Item -ItemType Directory -Path $archiveFolder | Out-Null
    Get-ChildItem -LiteralPath $publishFolder -Recurse -File |
        Where-Object { $EXCLUDEDEXTENSIONS -notcontains $_.Extension } |
        ForEach-Object {
            $relativePath = [System.IO.Path]::GetRelativePath($publishFolder, $_.FullName)
            $relativePath = $relativePath -replace "^$([regex]::Escape($CLIASSEMBLYNAME))\.exe", "$COMMANDNAME.exe"
            $destination  = Join-Path $archiveFolder $relativePath
            New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
            Copy-Item -LiteralPath $_.FullName -Destination $destination
        }
    Copy-LicenseFiles $archiveFolder

    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $archiveFolder, (Join-Path $OutputPath "$(Split-Path -Leaf $archiveFolder).zip"),
        [System.IO.Compression.CompressionLevel]::Optimal, $true)

    # .NET 10: self-contained single file for each runtime, in a .tar.gz with the execute permission
    foreach ($runtime in $RUNTIMES)
    {
        Write-Host "Publishing $NETCORE for $runtime" -ForegroundColor Cyan
        $publishFolder = Join-Path $stagingFolder $runtime
        $archiveFolder = Join-Path $stagingFolder "$archiveBaseName-$runtime"
        Invoke-DotNet (@('publish', $CLIPROJECT, '--framework', $NETCORE, '--runtime', $runtime, '--self-contained',
            '--output', $publishFolder, '-p:PublishSingleFile=true', '-p:EnableCompressionInSingleFile=true') + $buildArguments)

        # The single file is the only file of the output apart from PDB and XML documentation
        $programFiles = @(Get-ChildItem -LiteralPath $publishFolder -File |
            Where-Object { $EXCLUDEDEXTENSIONS -notcontains $_.Extension })
        if ($programFiles.Count -ne 1 -or $programFiles[0].Name -ne $CLIASSEMBLYNAME)
        {
            throw "Unexpected output of the single file for ${runtime}: $($programFiles.Name -join ', ')"
        }

        New-Item -ItemType Directory -Path $archiveFolder | Out-Null
        Copy-Item -LiteralPath $programFiles[0].FullName -Destination (Join-Path $archiveFolder $COMMANDNAME)
        Copy-LicenseFiles $archiveFolder

        New-TarGzArchive $archiveFolder (Join-Path $OutputPath "$(Split-Path -Leaf $archiveFolder).tar.gz") @($COMMANDNAME)
    }

    #endregion

    #region Checksums and summary

    $artifactFiles = @(Get-ChildItem -LiteralPath $OutputPath -File | Sort-Object Name)
    $checksums     = $artifactFiles | ForEach-Object {
        [pscustomobject]@{
            Name   = $_.Name
            Size   = '{0:N1} MB' -f ($_.Length / 1MB)
            SHA256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        }
    }

    # Format of sha256sum: hash, two spaces (text mode) and file name, with LF line endings
    $checksumLines = $checksums | ForEach-Object { "$($_.SHA256)  $($_.Name)" }
    [System.IO.File]::WriteAllText((Join-Path $OutputPath $CHECKSUMSFILE), (($checksumLines -join "`n") + "`n"))

    Write-Host "Artifacts in $OutputPath" -ForegroundColor Cyan
    $checksums | Format-Table -AutoSize | Out-Host

    foreach ($runtime in $UNVERIFIEDRUNTIMES.Keys | Sort-Object)
    {
        Write-Warning ("$archiveBaseName-$runtime.tar.gz is not verified yet (intervention $($UNVERIFIEDRUNTIMES[$runtime])): " `
            + 'do not distribute it.')
    }

    #endregion

    $exitCode = 0
}
catch
{
    Write-Host $_ -ForegroundColor Red
}
finally
{
    Pop-Location
    Remove-Item -LiteralPath $stagingFolder -Recurse -Force -ErrorAction SilentlyContinue
}

exit $exitCode
