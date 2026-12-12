<#
  VANTA Player - one-command Windows build.

  Restores packages, builds in Release, runs the unit tests, publishes a self-contained win-x64 app,
  bundles and verifies the native VLC files, and produces:
      artifacts/VANTA-Setup.exe       (installer)
      artifacts/VANTA-Portable.zip    (no installation needed)
      artifacts/VANTA-Project.zip     (clean source code)

  It runs automatically on GitHub (see .github/workflows/build-windows.yml).
  Locally (optional): install the .NET 10 SDK and Inno Setup 6, then run:
      pwsh ./scripts/build-windows.ps1
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [switch]$SkipTests,
    [switch]$SkipInstaller
)

# Native tools print warnings to stderr; we check exit codes ourselves instead of stopping on them.
$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location $root

$art     = Join-Path $root 'artifacts'
$logs    = Join-Path $art 'logs'
$publish = Join-Path $art 'publish'
$stage   = Join-Path $art 'stage'
$sln     = Join-Path $root 'VantaPlayer.sln'
$app     = Join-Path $root 'src/VantaPlayer.App/VantaPlayer.App.csproj'
$tests   = Join-Path $root 'tests/VantaPlayer.Tests/VantaPlayer.Tests.csproj'

if (Test-Path $art) { Remove-Item $art -Recurse -Force }
New-Item -ItemType Directory -Path $logs, $publish, $stage -Force | Out-Null

$version = '1.0.0'
$props = Get-Content (Join-Path $root 'Directory.Build.props') -Raw
if ($props -match '<Version>([^<]+)</Version>') { $version = $Matches[1] }

$script:summary = New-Object System.Collections.Generic.List[string]
$script:testsFailed = $false

function Add-Summary([string]$text) {
    $script:summary.Add($text)
    if ($env:GITHUB_STEP_SUMMARY) { Add-Content -Path $env:GITHUB_STEP_SUMMARY -Value $text }
}

function Save-Errors([string]$logFile) {
    # Pull compiler/MSBuild errors out of the log so they can be copied from the run summary page.
    if (-not (Test-Path $logFile)) { return }
    $errs = Select-String -Path $logFile -Pattern '\berror\b\s*[A-Za-z]*\d*\s*:|: error |error [A-Z]{2,}\d+' -CaseSensitive:$false |
            ForEach-Object { $_.Line.Trim() } | Select-Object -Unique | Select-Object -First 80
    if (-not $errs) { $errs = Get-Content $logFile -Tail 60 }
    $errFile = Join-Path $logs 'errors.txt'
    $errs | Set-Content -Path $errFile
    Add-Summary '### Build errors (copy these and send them back)'
    Add-Summary '```'
    foreach ($l in $errs) { Add-Summary $l }
    Add-Summary '```'
}

function Invoke-Step([string]$Name, [string]$LogName, [scriptblock]$Action) {
    Write-Host "::group::$Name"
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $log = Join-Path $logs "$LogName.log"
    $global:LASTEXITCODE = 0
    & $Action 2>&1 | Tee-Object -FilePath $log | Out-Host
    $code = $LASTEXITCODE
    Write-Host "::endgroup::"
    if ($code -ne 0) {
        Save-Errors $log
        throw "$Name failed (exit code $code). See the 'Build errors' list in the run summary."
    }
    Write-Host ("OK: {0} ({1:n0}s)" -f $Name, $sw.Elapsed.TotalSeconds)
}

try {
    Add-Summary "## VANTA Player $version build"

    Invoke-Step 'Environment' 'environment' { dotnet --info }

    Invoke-Step 'Restore NuGet packages' 'restore' { dotnet restore $sln --nologo }
    # Record the exact package versions that were resolved (the project uses floating patch versions).
    dotnet list $app package 2>&1 | Out-File (Join-Path $logs 'packages.txt')

    Invoke-Step 'Build (Release)' 'build' {
        dotnet build $sln -c $Configuration --no-restore --nologo -v minimal -p:TreatWarningsAsErrors=false
    }

    if (-not $SkipTests) {
        $global:LASTEXITCODE = 0
        Write-Host '::group::Unit tests'
        dotnet test $tests -c $Configuration --no-build --nologo `
            --logger "trx;LogFileName=test-results.trx" --results-directory $logs 2>&1 |
            Tee-Object -FilePath (Join-Path $logs 'tests.log') | Out-Host
        $testCode = $LASTEXITCODE
        Write-Host '::endgroup::'

        $trx = Join-Path $logs 'test-results.trx'
        if (Test-Path $trx) {
            [xml]$x = Get-Content $trx
            $c = $x.TestRun.ResultSummary.Counters
            Add-Summary ("**Unit tests:** {0} total, {1} passed, {2} failed" -f $c.total, $c.passed, $c.failed)
        } else {
            Add-Summary '**Unit tests:** could not be run (see tests.log)'
        }
        if ($testCode -ne 0) {
            $script:testsFailed = $true
            Write-Host "::warning title=Unit tests failed::Some tests failed. The app was still packaged; send the test log back for a fix."
            Save-Errors (Join-Path $logs 'tests.log')
        }
    } else {
        Add-Summary '**Unit tests:** skipped'
    }

    Invoke-Step 'Publish win-x64 (self-contained)' 'publish' {
        dotnet publish $app -c $Configuration -r win-x64 --self-contained true -o $publish `
            -p:PublishSingleFile=false -p:DebugType=none -p:DebugSymbols=false --nologo -v minimal
    }

    # ---- make sure LibVLC really is bundled (the managed exe alone cannot play anything) ----
    Write-Host '::group::Verify bundle'
    $libvlcDir = Join-Path $publish 'libvlc/win-x64'
    if (-not (Test-Path (Join-Path $libvlcDir 'libvlc.dll'))) {
        Write-Host 'libvlc not found in publish output; copying it from the NuGet package cache.'
        $pkgRoot = Join-Path $env:USERPROFILE '.nuget/packages/videolan.libvlc.windows'
        $found = Get-ChildItem -Path $pkgRoot -Recurse -Filter 'libvlc.dll' -ErrorAction SilentlyContinue |
                 Where-Object { $_.FullName -match 'x64' } | Select-Object -First 1
        if ($found) {
            New-Item -ItemType Directory -Path $libvlcDir -Force | Out-Null
            Copy-Item -Path (Join-Path $found.DirectoryName '*') -Destination $libvlcDir -Recurse -Force
        }
    }
    # The 32-bit copy is not needed and doubles the size.
    $x86 = Join-Path $publish 'libvlc/win-x86'
    if (Test-Path $x86) { Remove-Item $x86 -Recurse -Force }

    $required = @(
        'VantaPlayer.exe', 'VantaPlayer.dll', 'VantaPlayer.Core.dll', 'VantaPlayer.Data.dll', 'VantaPlayer.Playback.dll',
        'LibVLCSharp.dll', 'LibVLCSharp.WPF.dll', 'Microsoft.Data.Sqlite.dll', 'THIRD-PARTY-LICENSES.md',
        'libvlc/win-x64/libvlc.dll', 'libvlc/win-x64/libvlccore.dll'
    )
    $missing = @()
    foreach ($r in $required) { if (-not (Test-Path (Join-Path $publish $r))) { $missing += $r } }
    $pluginCount = 0
    $pluginDir = Join-Path $libvlcDir 'plugins'
    if (Test-Path $pluginDir) { $pluginCount = (Get-ChildItem $pluginDir -Recurse -File).Count }
    if ($pluginCount -lt 100) { $missing += "libvlc/win-x64/plugins (only $pluginCount files)" }
    if (-not (Get-ChildItem $publish -Recurse -Filter 'e_sqlite3.dll' -ErrorAction SilentlyContinue)) { $missing += 'e_sqlite3.dll' }
    Write-Host '::endgroup::'
    if ($missing.Count -gt 0) {
        $msg = 'The published app is missing required files: ' + ($missing -join ', ')
        Add-Summary "### Bundle check FAILED`n$msg"
        throw $msg
    }
    $pubSize = (Get-ChildItem $publish -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
    Add-Summary ("**Bundle check:** passed (libvlc plugins: {0} files, app folder {1:n0} MB)" -f $pluginCount, $pubSize)

    # ---- Portable ZIP ----
    Write-Host '::group::Portable ZIP'
    $portable = Join-Path $stage 'VANTA-Portable'
    Copy-Item $publish $portable -Recurse
    @"
VANTA Player $version - portable edition
=======================================
1. Extract this whole folder anywhere (for example your Desktop).
2. Double-click VantaPlayer.exe.

Nothing is installed. Your library, history and settings are stored in
%LOCALAPPDATA%\VantaPlayer - never inside this folder.
Keep the 'libvlc' folder next to VantaPlayer.exe; it contains the video engine.
"@ | Set-Content (Join-Path $portable 'README-PORTABLE.txt')
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $portableZip = Join-Path $art 'VANTA-Portable.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($portable, $portableZip, [IO.Compression.CompressionLevel]::Optimal, $true)
    Write-Host '::endgroup::'

    # ---- Installer ----
    if (-not $SkipInstaller) {
        Write-Host '::group::Installer (Inno Setup)'
        $iscc = @(
            "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
            "${env:ProgramFiles}\Inno Setup 6\ISCC.exe"
        ) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
        if (-not $iscc) {
            Write-Host 'Inno Setup not found; installing it with Chocolatey...'
            choco install innosetup -y --no-progress 2>&1 | Out-Host
            $iscc = @(
                "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
                "${env:ProgramFiles}\Inno Setup 6\ISCC.exe"
            ) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
        }
        if (-not $iscc) { throw 'Inno Setup (ISCC.exe) could not be found or installed.' }

        $global:LASTEXITCODE = 0
        & $iscc "/DAppVersion=$version" "/DPublishDir=$publish" "/O$art" "/FVANTA-Setup" (Join-Path $root 'installer/vanta.iss') 2>&1 |
            Tee-Object -FilePath (Join-Path $logs 'installer.log') | Out-Host
        if ($LASTEXITCODE -ne 0) { Save-Errors (Join-Path $logs 'installer.log'); throw "Installer build failed (exit code $LASTEXITCODE)." }
        Write-Host '::endgroup::'
    }

    # ---- Source ZIP (clean: no bin/obj/artifacts) ----
    Write-Host '::group::Source ZIP'
    $srcStage = Join-Path $stage 'VantaPlayer'
    $exclude = @('bin', 'obj', 'artifacts', '.git', '.vs', 'TestResults', 'node_modules')
    function Copy-Clean([string]$from, [string]$to) {
        New-Item -ItemType Directory -Path $to -Force | Out-Null
        foreach ($item in Get-ChildItem -LiteralPath $from -Force) {
            if ($item.PSIsContainer) {
                if ($exclude -contains $item.Name) { continue }
                Copy-Clean $item.FullName (Join-Path $to $item.Name)
            } else {
                Copy-Item -LiteralPath $item.FullName -Destination (Join-Path $to $item.Name)
            }
        }
    }
    Copy-Clean $root $srcStage
    $projectZip = Join-Path $art 'VANTA-Project.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($srcStage, $projectZip, [IO.Compression.CompressionLevel]::Optimal, $true)
    Write-Host '::endgroup::'

    # ---- Final report ----
    Add-Summary '### Downloads'
    $ok = $true
    foreach ($f in @('VANTA-Setup.exe', 'VANTA-Portable.zip', 'VANTA-Project.zip')) {
        $p = Join-Path $art $f
        if ($SkipInstaller -and $f -eq 'VANTA-Setup.exe') { continue }
        if (Test-Path $p) { Add-Summary ("- {0}: {1:n1} MB" -f $f, ((Get-Item $p).Length / 1MB)) }
        else { Add-Summary "- $f: MISSING"; $ok = $false }
    }
    if ($script:testsFailed) { Add-Summary '> Some unit tests failed. The files were still created. Please send the test log back so it can be fixed.' }
    Add-Summary '> Compilation and packaging do not prove playback works. Test the app on your laptop and report what you find.'
    if (-not $ok) { throw 'One or more output files are missing.' }

    # Clean up large intermediate folders (artifact upload only needs the three files and the logs).
    Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item $publish -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host 'Build finished successfully.'
}
catch {
    Write-Host "::error title=Build failed::$($_.Exception.Message)"
    Add-Summary "### Build failed`n$($_.Exception.Message)"
    exit 1
}
