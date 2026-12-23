<#
.SYNOPSIS
    Builds the USV Planner (Mission Planner fork) from the current git checkout and
    packages it as a portable Windows ZIP.

.DESCRIPTION
    This is the single build entry point for Phase 1. The GitHub Actions release
    workflow (.github/workflows/usv-windows-release.yml) calls this same script,
    so a local build and a release build follow identical steps.

    Steps:
      1. Records the exact source revision (commit, usv-v* tag, submodules) and
         refuses to package a working tree with uncommitted changes to tracked
         files unless -AllowDirty is given.
      2. Initialises git submodules if they are missing.
      3. Locates MSBuild through vswhere (Visual Studio 2022, or Build Tools).
      4. Builds MissionPlanner.sln (same MSBuild command line as upstream CI).
      5. Copies bin\<Configuration>\net461 to a staging folder, removes run-time
         leftovers, adds licence, build information, a third-party file manifest
         and the USV Planner Phase 1 notes.
      6. Writes <name>.zip and <name>.zip.sha256 to -OutputDir.

    Nothing is installed, registered or written outside the repository folder
    and -OutputDir.

.PARAMETER Configuration
    MSBuild configuration. Default: Release.

.PARAMETER OutputDir
    Where the staging folder, ZIP and checksum are written. Default: <repo>\dist.

.PARAMETER Label
    Version label used in the package name. Default: the usv-v* tag on HEAD if
    there is one, otherwise "g<short commit>".

.PARAMETER SkipBuild
    Package an existing bin\<Configuration>\net461 without building again.

.PARAMETER AllowDirty
    Allow packaging when tracked files have uncommitted changes. The package
    name and BUILD-INFO.txt are then marked "dirty".

.PARAMETER ClearNuGetCache
    Run "nuget locals all -clear" before building (upstream CI does this).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File Windows\build-portable.ps1

.EXAMPLE
    pwsh -File Windows\build-portable.ps1 -Label usv-v0.1.0 -OutputDir C:\builds
#>
[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release',
    [string]$OutputDir,
    [string]$Label,
    [switch]$SkipBuild,
    [switch]$AllowDirty,
    [switch]$ClearNuGetCache
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$ProductName = 'USV-Planner'
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $OutputDir) { $OutputDir = Join-Path $RepoRoot 'dist' }

function Write-Step([string]$Message) {
    Write-Host ''
    Write-Host "==> $Message" -ForegroundColor Cyan
}

# Runs a native command and returns its stdout lines. Windows PowerShell 5.1 turns
# native stderr into terminating errors when $ErrorActionPreference is Stop, so the
# preference is relaxed for the call and the exit code is checked explicitly.
function Invoke-Native {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [string[]]$Arguments = @(),
        [switch]$AllowFailure
    )
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $output = & $FilePath @Arguments 2>$null
        $code = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previous
    }
    if ($code -ne 0 -and -not $AllowFailure) {
        throw "'$FilePath $($Arguments -join ' ')' failed with exit code $code"
    }
    if ($code -ne 0) { return @() }
    return @($output)
}

# First output line of a native command, trimmed ('' if none).
function Get-NativeLine {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [string[]]$Arguments = @(),
        [switch]$AllowFailure
    )
    $lines = @(Invoke-Native -FilePath $FilePath -Arguments $Arguments -AllowFailure:$AllowFailure)
    if ($lines.Count -eq 0 -or $null -eq $lines[0]) { return '' }
    return ([string]$lines[0]).Trim()
}

# Like Invoke-Native but streams output to the console (for long builds).
function Invoke-Streamed {
    param(
        [Parameter(Mandatory = $true)][string]$FilePath,
        [string[]]$Arguments = @()
    )
    Write-Host "$FilePath $($Arguments -join ' ')" -ForegroundColor DarkGray
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & $FilePath @Arguments
        $code = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $previous
    }
    if ($code -ne 0) {
        throw "'$FilePath' failed with exit code $code"
    }
}

function Remove-UrlCredentials([string]$Url) {
    return ($Url -replace '^(https?://)[^/@]+@', '$1')
}

Push-Location $RepoRoot
try {
    # ------------------------------------------------------------------ source
    Write-Step 'Identifying source revision'

    if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
        throw 'git was not found on PATH. Install Git for Windows (https://git-scm.com/download/win).'
    }

    $commit = Get-NativeLine git @('rev-parse', 'HEAD')
    $shortCommit = Get-NativeLine git @('rev-parse', '--short=10', 'HEAD')
    $branch = Get-NativeLine git @('rev-parse', '--abbrev-ref', 'HEAD')
    $commitDate = Get-NativeLine git @('show', '-s', '--format=%cI', 'HEAD')
    $usvTags = @(@(Invoke-Native git @('tag', '--points-at', 'HEAD', '--list', 'usv-v*') -AllowFailure) |
            Where-Object { $_ } | Sort-Object)
    $remote = Remove-UrlCredentials (Get-NativeLine git @('remote', 'get-url', 'origin') -AllowFailure)

    $statusLines = @(@(Invoke-Native git @('status', '--porcelain', '--untracked-files=no', '--ignore-submodules=dirty')) |
            Where-Object { $_ })
    $dirty = $statusLines.Count -gt 0
    if ($dirty -and -not $AllowDirty) {
        $statusLines | ForEach-Object { Write-Host "  $_" -ForegroundColor Yellow }
        throw 'Tracked files have uncommitted changes, so the package would not match a commit. Commit or stash them, or pass -AllowDirty for a local test build.'
    }

    if (-not $Label) {
        if ($usvTags.Count -gt 0) { $Label = $usvTags[-1] } else { $Label = "g$shortCommit" }
    }
    if ($Label -notmatch '^[A-Za-z0-9._-]+$') {
        throw "Label '$Label' may only contain letters, digits, '.', '_' and '-'."
    }
    $packageName = "$ProductName-$Label-win-portable"
    if ($dirty) { $packageName += '-dirty' }

    Write-Host "Commit : $commit"
    Write-Host "Branch : $branch"
    Write-Host "Tags   : $(if ($usvTags.Count) { $usvTags -join ', ' } else { '(none)' })"
    Write-Host "Package: $packageName"

    # -------------------------------------------------------------- submodules
    Write-Step 'Checking git submodules'
    $subStatus = @(@(Invoke-Native git @('submodule', 'status')) | Where-Object { $_ })
    if (@($subStatus | Where-Object { $_.StartsWith('-') }).Count -gt 0) {
        Invoke-Streamed git @('submodule', 'update', '--init', '--recursive')
        $subStatus = @(@(Invoke-Native git @('submodule', 'status')) | Where-Object { $_ })
    }
    $subStatus | ForEach-Object { Write-Host "  $_" }

    # ------------------------------------------------------------------- build
    $binDir = Join-Path $RepoRoot "bin\$Configuration\net461"
    $vsVersion = '(build skipped)'
    $msbuildVersion = '(build skipped)'

    if (-not $SkipBuild) {
        Write-Step 'Locating MSBuild'
        $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
        if (-not (Test-Path $vswhere)) {
            throw "vswhere.exe not found at '$vswhere'. Install Visual Studio 2022 (import vs2022.vsconfig in the Visual Studio Installer)."
        }
        $msbuild = Get-NativeLine $vswhere @('-latest', '-products', '*', '-requires', 'Microsoft.Component.MSBuild',
            '-find', 'MSBuild\Current\Bin\amd64\MSBuild.exe')
        if (-not $msbuild -or -not (Test-Path $msbuild)) {
            throw 'MSBuild was not found. Install Visual Studio 2022 with the components in vs2022.vsconfig.'
        }
        $vsName = Get-NativeLine $vswhere @('-latest', '-products', '*', '-requires', 'Microsoft.Component.MSBuild',
            '-property', 'displayName')
        $vsVer = Get-NativeLine $vswhere @('-latest', '-products', '*', '-requires', 'Microsoft.Component.MSBuild',
            '-property', 'catalog_productDisplayVersion')
        $vsVersion = "$vsName $vsVer".Trim()
        $msbuildVersion = ([string](@(Invoke-Native $msbuild @('-nologo', '-version')) | Select-Object -Last 1)).Trim()
        Write-Host "Visual Studio: $vsVersion"
        Write-Host "MSBuild      : $msbuild ($msbuildVersion)"

        if ($ClearNuGetCache) {
            Write-Step 'Clearing NuGet caches'
            Invoke-Streamed (Join-Path $RepoRoot '.nuget\NuGet.exe') @('locals', 'all', '-clear')
        }

        Write-Step "Building MissionPlanner.sln ($Configuration)"
        Invoke-Streamed $msbuild @('-v:m', '-restore', '-t:Build', "-p:Configuration=$Configuration", 'MissionPlanner.sln')
    }

    if (-not (Test-Path (Join-Path $binDir 'MissionPlanner.exe'))) {
        throw "Build output not found: $binDir\MissionPlanner.exe"
    }

    # ----------------------------------------------------------------- staging
    Write-Step 'Staging package'
    New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
    $OutputDir = (Resolve-Path $OutputDir).Path
    $stage = Join-Path $OutputDir $packageName
    if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
    Copy-Item -Recurse -Path $binDir -Destination $stage

    # Plugin DLLs that also exist in the application folder are removed from
    # plugins\ (same rule as the upstream post-build step and CI clean-up).
    $pluginsDir = Join-Path $stage 'plugins'
    if (Test-Path $pluginsDir) {
        Get-ChildItem -File $pluginsDir | ForEach-Object {
            if (Test-Path (Join-Path $stage $_.Name) -PathType Leaf) {
                Write-Host "  remove duplicate plugins\$($_.Name)"
                Remove-Item $_.FullName
            }
        }
    }

    # Leftovers from running the exe directly out of bin\ (never part of a release).
    $leftovers = @('config.xml', 'checksums.txt.new', 'writetest.txt', '*.tlog', '*.rlog', '*.etag',
        'eeprom.bin', 'dataflash.bin', '*.new', 'MissionPlanner.log*', 'trace.log')
    foreach ($pattern in $leftovers) {
        Get-ChildItem -Path $stage -Filter $pattern -File -ErrorAction SilentlyContinue | ForEach-Object {
            Write-Host "  remove $($_.Name)"
            Remove-Item $_.FullName
        }
    }
    foreach ($dir in @('gmapcache', 'srtm', 'logs')) {
        $p = Join-Path $stage $dir
        if (Test-Path $p) { Write-Host "  remove $dir\"; Remove-Item -Recurse -Force $p }
    }

    # Licence and notes.
    Copy-Item (Join-Path $RepoRoot 'COPYING.txt') $stage -Force
    $docsOut = Join-Path $stage 'USV-Planner-docs'
    New-Item -ItemType Directory -Force -Path $docsOut | Out-Null
    Copy-Item (Join-Path $RepoRoot 'USV-Planner-docs\*.md') $docsOut -Force

    # Third-party file manifest: every DLL/EXE with its version-resource details.
    $manifest = Get-ChildItem -Path $stage -Recurse -File -Include *.dll, *.exe, *.sys | Sort-Object FullName |
        ForEach-Object {
            $vi = $_.VersionInfo
            [pscustomobject]@{
                File        = $_.FullName.Substring($stage.Length + 1)
                Bytes       = $_.Length
                FileVersion = $vi.FileVersion
                Product     = $vi.ProductName
                Company     = $vi.CompanyName
                Copyright   = $vi.LegalCopyright
            }
        }
    $manifest | Export-Csv -NoTypeInformation -Encoding UTF8 -Path (Join-Path $stage 'THIRD-PARTY-FILES.csv')

    # Build information.
    $appVersion = ''
    $versionTxt = Join-Path $stage 'version.txt'
    if (Test-Path $versionTxt) { $appVersion = ([string](Get-Content $versionTxt -TotalCount 1)).Trim() }
    $exeVersion = (Get-Item (Join-Path $stage 'MissionPlanner.exe')).VersionInfo.FileVersion
    $ciLine = 'local build'
    if ($env:GITHUB_ACTIONS -eq 'true') {
        $ciLine = "GitHub Actions run $($env:GITHUB_SERVER_URL)/$($env:GITHUB_REPOSITORY)/actions/runs/$($env:GITHUB_RUN_ID) " +
            "(runner image $($env:ImageOS) $($env:ImageVersion))"
    }
    $info = @(
        "Product           : USV Planner (Roboteering fork of ArduPilot Mission Planner)",
        "Package           : $packageName",
        "Source repository : $remote",
        "Source commit     : $commit",
        "Commit date       : $commitDate",
        "Branch            : $branch",
        "usv-v* tags       : $(if ($usvTags.Count) { $usvTags -join ', ' } else { '(none)' })",
        "Uncommitted edits : $(if ($dirty) { 'YES - this package does not match the commit exactly' } else { 'no' })",
        "Submodules        :"
    ) + @($subStatus | ForEach-Object { "    $_" }) + @(
        "Configuration     : $Configuration",
        "App version       : $exeVersion (version.txt: $appVersion)",
        "Visual Studio     : $vsVersion",
        "MSBuild           : $msbuildVersion",
        "Build host        : $([Environment]::OSVersion.VersionString), PowerShell $($PSVersionTable.PSVersion)",
        "Built (UTC)       : $((Get-Date).ToUniversalTime().ToString('yyyy-MM-dd HH:mm:ss'))",
        "Built by          : $ciLine",
        "",
        "Rebuild this package:",
        "    git clone $remote",
        "    git checkout $commit",
        "    powershell -ExecutionPolicy Bypass -File Windows\build-portable.ps1",
        "",
        "Licence: GNU GPL v3 (COPYING.txt). See USV-Planner-docs\ for build, side-by-side,",
        "SITL and licensing notes."
    )
    $info | Set-Content -Encoding UTF8 -Path (Join-Path $stage 'BUILD-INFO.txt')

    # --------------------------------------------------------------------- zip
    Write-Step 'Creating ZIP'
    $zip = Join-Path $OutputDir "$packageName.zip"
    if (Test-Path $zip) { Remove-Item -Force $zip }
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip,
        [System.IO.Compression.CompressionLevel]::Optimal, $true)

    $hash = (Get-FileHash -Algorithm SHA256 -Path $zip).Hash.ToLowerInvariant()
    $shaFile = "$zip.sha256"
    "$hash  $packageName.zip" | Set-Content -Encoding ASCII -Path $shaFile

    $sizeMb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
    Write-Step 'Done'
    Write-Host "ZIP    : $zip ($sizeMb MB)"
    Write-Host "SHA256 : $hash"
    Write-Host "Folder : $stage  (run MissionPlanner.exe from here to test without unzipping)"

    if ($env:GITHUB_OUTPUT) {
        Add-Content -Path $env:GITHUB_OUTPUT -Value "package=$packageName"
        Add-Content -Path $env:GITHUB_OUTPUT -Value "zip=$zip"
        Add-Content -Path $env:GITHUB_OUTPUT -Value "sha256=$shaFile"
        Add-Content -Path $env:GITHUB_OUTPUT -Value "commit=$commit"
    }
}
finally {
    Pop-Location
}
