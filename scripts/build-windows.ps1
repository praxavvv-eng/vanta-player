<#
  VANTA Player - one-command Windows release build.

  Restores packages, builds in Release, RUNS THE UNIT TESTS (a failure stops the build), publishes a self-contained
  win-x64 app, bundles and verifies the native VLC files, and produces:
      artifacts/VANTA-Setup.exe       installer
      artifacts/VANTA-Portable.zip    no installation needed
      artifacts/VANTA-Project.zip     clean source code

  Nothing is packaged unless restore, build and tests all succeeded. Logs are always kept in artifacts/logs.
  Runs automatically on GitHub (.github/workflows/build-windows.yml). Locally (optional): install the .NET 10 SDK and
  Inno Setup 6, then run:  pwsh ./scripts/build-windows.ps1
#>
[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    # Local convenience only. The release build in GitHub Actions never allows skipping tests.
    [switch]$SkipTests,
    [switch]$SkipInstaller
)

# PowerShell cmdlet failures stop the script. Native programs (dotnet, ISCC) are run through Invoke-Native, which
# checks their exit code and does not treat warnings written to stderr as failures.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Set-Location $root
. (Join-Path $PSScriptRoot 'BuildHelpers.ps1')

$inCI = [bool]$env:GITHUB_ACTIONS
if ($SkipTests -and $inCI) { throw 'Skipping tests is not allowed in the release build (GitHub Actions).' }

$art     = Join-Path $root 'artifacts'
$logs    = Join-Path $art 'logs'
$publish = Join-Path $art 'publish'
$stage   = Join-Path $art 'stage'
$lockOut = Join-Path $art 'lockfiles'
$sln     = Join-Path $root 'VantaPlayer.sln'
$app     = Join-Path $root 'src/VantaPlayer.App/VantaPlayer.App.csproj'
$tests   = Join-Path $root 'tests/VantaPlayer.Tests/VantaPlayer.Tests.csproj'

if (Test-Path -LiteralPath $art) { Remove-Item -LiteralPath $art -Recurse -Force }
New-Item -ItemType Directory -Path $logs, $publish, $stage -Force | Out-Null

$version = '5.0.0'
$props = Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw
if ($props -match '<Version>([^<]+)</Version>') { $version = $Matches[1] }

$setupExe    = Join-Path $art 'VANTA-Setup.exe'
$portableZip = Join-Path $art 'VANTA-Portable.zip'
$projectZip  = Join-Path $art 'VANTA-Project.zip'

# ---------------------------------------------------------------- reporting

$script:stages = [ordered]@{}
function Set-Stage([string]$Name, [string]$Status, [string]$Detail = '') {
    $script:stages[$Name] = [pscustomobject]@{ Status = $Status; Detail = $Detail }
}

function Add-Summary([string]$Text) {
    if ($env:GITHUB_STEP_SUMMARY) { Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value $Text }
    else { Write-Host $Text }
}

function Write-StageTable {
    Add-Summary '| Stage | Result | Details |'
    Add-Summary '|---|---|---|'
    foreach ($k in $script:stages.Keys) {
        $s = $script:stages[$k]
        $icon = switch ($s.Status) { 'passed' { 'PASSED' } 'FAILED' { 'FAILED' } 'skipped' { 'skipped' } default { $s.Status } }
        Add-Summary ("| {0} | {1} | {2} |" -f $k, $icon, $s.Detail)
    }
}

function Save-ErrorSummary([string]$LogFile) {
    $errs = Get-ErrorLines -LogFile $LogFile
    if ($errs.Count -eq 0) { return }
    $errs | Set-Content -LiteralPath (Join-Path $logs 'errors.txt')
    Add-Summary ''
    Add-Summary '### Errors (copy these and send them back)'
    Add-Summary '```'
    foreach ($l in $errs) { Add-Summary $l }
    Add-Summary '```'
}

function Invoke-Native {
    <# Runs a native tool, logs all output, and fails if the exit code is not 0. stderr text is NOT a failure by itself. #>
    param([string]$Name, [string]$LogName, [scriptblock]$Command)
    Write-Host "::group::$Name"
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $log = Join-Path $logs "$LogName.log"
    $prev = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $code = 0
    try {
        $global:LASTEXITCODE = 0
        & $Command 2>&1 | Tee-Object -FilePath $log | Out-Host
        $code = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $prev }
    Write-Host '::endgroup::'
    if ($null -eq $code) { $code = 0 }
    if ($code -ne 0) {
        Save-ErrorSummary $log
        throw "$Name failed (exit code $code)."
    }
    Write-Host ("OK: {0} ({1:n0}s)" -f $Name, $sw.Elapsed.TotalSeconds)
    return $log
}

# ---------------------------------------------------------------- build

$failed = $false
try {
    Add-Summary "## Aven Video Player $version - Windows build"

    # ---- environment
    [void](Invoke-Native 'Environment' 'environment' { dotnet --info })

    # ---- restore (locked when lock files exist)
    $projectsWithPackages = Get-ChildItem -Path (Join-Path $root 'src'), (Join-Path $root 'tests') -Recurse -Filter *.csproj |
        Where-Object { (Get-Content -LiteralPath $_.FullName -Raw) -match '<PackageReference' }
    $missingLocks = @($projectsWithPackages | Where-Object { -not (Test-Path (Join-Path $_.DirectoryName 'packages.lock.json')) })
    $locked = ($missingLocks.Count -eq 0 -and $projectsWithPackages.Count -gt 0)
    if ($locked) {
        [void](Invoke-Native 'Restore NuGet packages (locked)' 'restore' { dotnet restore $sln --locked-mode --nologo })
        Set-Stage 'Restore' 'passed' 'locked mode (exact versions from packages.lock.json)'
    }
    else {
        [void](Invoke-Native 'Restore NuGet packages' 'restore' { dotnet restore $sln --nologo })
        Set-Stage 'Restore' 'passed' 'lock files not committed yet - see the "nuget-lockfiles" download'
        New-Item -ItemType Directory -Path $lockOut -Force | Out-Null
        $copiedLocks = 0
        foreach ($p in $projectsWithPackages) {
            $lf = Join-Path $p.DirectoryName 'packages.lock.json'
            if (Test-Path -LiteralPath $lf) {
                $rel = $lf.Substring($root.Length).TrimStart('\', '/')
                $dest = Join-Path $lockOut $rel
                New-Item -ItemType Directory -Path (Split-Path $dest) -Force | Out-Null
                Copy-Item -LiteralPath $lf -Destination $dest
                $copiedLocks++
            }
        }
        if ($copiedLocks -gt 0) { Add-Summary '> NuGet lock files were generated. Download **nuget-lockfiles** and add its files to the repository (same folders) to pin exact package versions. Later builds then restore in locked mode.' }
    }
    $pkgText = & dotnet list $app package 2>&1 | Out-String
    Set-Content -LiteralPath (Join-Path $logs 'packages.txt') -Value $pkgText

    # ---- build
    $buildLog = Invoke-Native 'Build (Release)' 'build' {
        dotnet build $sln -c $Configuration --no-restore --nologo -v minimal
    }
    $warnings = Get-WarningLines -LogFile $buildLog
    Set-Stage 'Build' 'passed' ("{0} distinct warning(s), reviewed below" -f $warnings.Count)
    if ($warnings.Count -gt 0) {
        $warnings | Set-Content -LiteralPath (Join-Path $logs 'warnings.txt')
        Add-Summary ''
        Add-Summary '<details><summary>Compiler / NuGet warnings (please review)</summary>'
        Add-Summary ''
        Add-Summary '```'
        foreach ($w in ($warnings | Select-Object -First 40)) { Add-Summary $w }
        Add-Summary '```'
        Add-Summary '</details>'
    }

    # ---- tests (always run in release builds; any failure, or missing results, stops the build)
    if ($SkipTests) {
        Set-Stage 'Tests' 'skipped' 'skipped on request (local build only)'
    }
    else {
        $trx = Join-Path $logs 'test-results.trx'
        $testLog = Join-Path $logs 'tests.log'
        $prev = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try {
            $global:LASTEXITCODE = 0
            Write-Host '::group::Unit tests'
            & dotnet test $tests -c $Configuration --no-build --nologo --logger 'trx;LogFileName=test-results.trx' --results-directory $logs 2>&1 |
                Tee-Object -FilePath $testLog | Out-Host
            $testCode = $LASTEXITCODE
            Write-Host '::endgroup::'
        }
        finally { $ErrorActionPreference = $prev }

        $sum = Get-TrxSummary -Path $trx
        if ($null -eq $sum) {
            Set-Stage 'Tests' 'FAILED' 'no test results were produced (the tests could not run)'
            Save-ErrorSummary $testLog
            throw 'Unit tests could not be executed: no test result file was generated.'
        }
        if ($sum.Total -le 0 -or $sum.Executed -le 0) {
            Set-Stage 'Tests' 'FAILED' 'zero tests were executed'
            throw 'No unit tests were executed.'
        }
        if ($sum.Failed -gt 0 -or $testCode -ne 0) {
            Set-Stage 'Tests' 'FAILED' ("{0} failed of {1}" -f $sum.Failed, $sum.Total)
            Save-ErrorSummary $testLog
            throw ("Unit tests failed: {0} of {1} tests failed (exit code {2})." -f $sum.Failed, $sum.Total, $testCode)
        }
        Set-Stage 'Tests' 'passed' ("{0} of {1} tests passed" -f $sum.Passed, $sum.Total)
    }

    # ---- publish
    [void](Invoke-Native 'Publish win-x64 (self-contained)' 'publish' {
        dotnet publish $app --no-restore -c $Configuration -r win-x64 --self-contained true -o $publish `
            -p:PublishSingleFile=false -p:DebugType=none -p:DebugSymbols=false --nologo -v minimal
    })
    Set-Stage 'Publish' 'passed' 'self-contained win-x64'

    # ---- LibVLC must really be bundled: the managed exe alone cannot play anything
    $libvlcDir = Join-Path $publish 'libvlc/win-x64'
    if (-not (Test-Path -LiteralPath (Join-Path $libvlcDir 'libvlc.dll'))) {
        Write-Host 'libvlc not found in the publish output; copying it from the NuGet package cache.'
        $pkgRoot = Join-Path $env:USERPROFILE '.nuget/packages/videolan.libvlc.windows'
        $found = Get-ChildItem -Path $pkgRoot -Recurse -Filter 'libvlc.dll' -ErrorAction SilentlyContinue |
                 Where-Object { $_.FullName -match 'x64' } | Select-Object -First 1
        if ($found) {
            New-Item -ItemType Directory -Path $libvlcDir -Force | Out-Null
            Copy-Item -Path (Join-Path $found.DirectoryName '*') -Destination $libvlcDir -Recurse -Force
        }
    }
    $x86 = Join-Path $publish 'libvlc/win-x86'
    if (Test-Path -LiteralPath $x86) { Remove-Item -LiteralPath $x86 -Recurse -Force }

    $required = @(
        'VantaPlayer.exe', 'VantaPlayer.dll', 'VantaPlayer.Core.dll', 'VantaPlayer.Data.dll', 'VantaPlayer.Playback.dll',
        'LibVLCSharp.dll', 'LibVLCSharp.WPF.dll', 'Microsoft.Data.Sqlite.dll', 'THIRD-PARTY-LICENSES.md',
        'libvlc/win-x64/libvlc.dll', 'libvlc/win-x64/libvlccore.dll'
    )
    $missing = New-Object System.Collections.Generic.List[string]
    foreach ($r in $required) { if (-not (Test-Path -LiteralPath (Join-Path $publish $r))) { $missing.Add($r) } }
    $pluginCount = 0
    $pluginDir = Join-Path $libvlcDir 'plugins'
    if (Test-Path -LiteralPath $pluginDir) { $pluginCount = @(Get-ChildItem -LiteralPath $pluginDir -Recurse -File).Count }
    if ($pluginCount -lt 100) { $missing.Add("libvlc/win-x64/plugins (only $pluginCount files)") }
    if (-not (Get-ChildItem -Path $publish -Recurse -Filter 'e_sqlite3.dll' -ErrorAction SilentlyContinue)) { $missing.Add('e_sqlite3.dll') }
    if ($missing.Count -gt 0) {
        Set-Stage 'Native files' 'FAILED' ('missing: ' + ($missing -join ', '))
        throw ('The published app is missing required files: ' + ($missing -join ', '))
    }
    $pubMb = [math]::Round(((Get-ChildItem -LiteralPath $publish -Recurse -File | Measure-Object Length -Sum).Sum / 1MB), 0)
    Set-Stage 'Native files' 'passed' ("LibVLC plugins: {0} files; app folder {1} MB" -f $pluginCount, $pubMb)

    # ---- portable zip
    $portable = Join-Path $stage 'Aven Video Player'
    Copy-Item -LiteralPath $publish -Destination $portable -Recurse
    $portableReadme = @"
Aven Video Player $version - portable edition
=======================================
1. Extract this whole folder anywhere (for example your Desktop).
2. Double-click VantaPlayer.exe.

Nothing is installed. Your library, history and settings are stored in
%LOCALAPPDATA%\VantaPlayer - never inside this folder.
Keep the 'libvlc' folder next to VantaPlayer.exe; it contains the video engine.
"@
    Set-Content -LiteralPath (Join-Path $portable 'README-PORTABLE.txt') -Value $portableReadme
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($portable, $portableZip, [IO.Compression.CompressionLevel]::Optimal, $true)

    # ---- installer
    if ($SkipInstaller) {
        Set-Stage 'Installer' 'skipped' 'skipped on request (local build only)'
    }
    else {
        $isccCandidates = @($env:VANTA_ISCC, "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "${env:ProgramFiles}\Inno Setup 6\ISCC.exe")
        $iscc = $isccCandidates | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
        if (-not $iscc) {
            [void](Invoke-Native 'Install Inno Setup' 'inno-install' { choco install innosetup -y --no-progress })
            $iscc = $isccCandidates | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
        }
        if (-not $iscc) { throw 'Inno Setup (ISCC.exe) could not be found or installed.' }
        $iss = Join-Path $root 'installer/vanta.iss'
        [void](Invoke-Native 'Installer (Inno Setup)' 'installer' {
            & $iscc "/DAppVersion=$version" "/DPublishDir=$publish" "/O$art" '/FVANTA-Setup' $iss
        })
    }

    if ($inCI) {
        # Run only on the disposable Windows runner, never over an existing user install.
        $check = Join-Path $stage 'installed'
        if ($env:RUNNER_ENVIRONMENT -eq 'github-hosted') {
            $fresh = Start-Process $setupExe -ArgumentList "/VERYSILENT /CURRENTUSER /NORESTART /TASKS=desktopicon,fileassoc,audioassoc /DIR=`"$check`"" -PassThru -Wait
            if ($fresh.ExitCode) { throw 'Clean install failed' }
            function Confirm-AvenInstall {
                $binary = Join-Path $check 'VantaPlayer.exe'
                $meta = (Get-Item $binary).VersionInfo
                if ($meta.FileDescription -ne 'Aven Video Player' -or $meta.ProductName -ne 'Aven Video Player' -or $meta.FileMajorPart -ne 5) {throw "Incorrect metadata $meta"}
                $shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Aven Video Player.lnk'
                if (!(Test-Path $shortcut)) {throw 'Missing Start shortcut'}
                $shell = New-Object -ComObject WScript.Shell
                if ($shell.CreateShortcut($shortcut).TargetPath -ne $binary) {throw 'Wrong shortcut target'}
                if ((Get-ItemPropertyValue 'HKCU:\Software\Classes\Applications\VantaPlayer.exe' FriendlyAppName) -ne 'Aven Video Player') {throw 'Open With name'}
                if (!(Test-Path 'HKCU:\Software\Classes\VantaPlayer.Video\shell\open\command')) {throw 'Missing association'}
                $icon = [System.Drawing.Icon]::ExtractAssociatedIcon($binary)
                if (!$icon) {throw 'Missing executable icon'}
                $icon.Dispose()
                Write-Host 'Installed Aven Video Player 5 metadata, icon, associations and shortcut checked'
            }
            Confirm-AvenInstall
            $clean = Start-Process (Join-Path $check 'unins000.exe') -ArgumentList '/VERYSILENT /NORESTART' -Wait -PassThru
            if ($clean.ExitCode) {throw 'Clean uninstall failed'}
            $previous = Join-Path $stage 'v4-setup.exe'
            Invoke-WebRequest 'https://github.com/praxavvv-eng/vanta-player/releases/download/v4.0.0-rc.1/Aven-4.0.0-rc.1-Windows-x64-Setup.exe' -OutFile $previous
            if ((Get-FileHash $previous).Hash -ne '7E3AD371BB31F4F8ACC621E3C59873A872265C046008DD6172070B296A6E0783') { throw 'Unexpected previous setup digest' }
            $old = Start-Process $previous -ArgumentList "/VERYSILENT /CURRENTUSER /NORESTART /TASKS=desktopicon,fileassoc,audioassoc /DIR=`"$check`"" -Wait -PassThru
            if ($old.ExitCode -or !(Test-Path (Join-Path $check 'VantaPlayer.exe'))) {throw 'V4 installation failed'}
            Write-Host 'Verified V4 baseline installed'
        }
        $setup = Start-Process $setupExe -ArgumentList "/VERYSILENT /CURRENTUSER /NORESTART /TASKS=desktopicon,fileassoc,audioassoc /DIR=`"$check`"" -PassThru -Wait
        if ($setup.ExitCode) { throw "Installer failed with $($setup.ExitCode)" }
        if ($env:RUNNER_ENVIRONMENT -eq 'github-hosted') { Confirm-AvenInstall }
        $extracted = Join-Path $stage 'extracted'
        [IO.Compression.ZipFile]::ExtractToDirectory($portableZip, $extracted)
        foreach ($folder in @($check, (Join-Path $extracted 'Aven Video Player'))) {
            foreach ($dep in @('VantaPlayer.exe','coreclr.dll','libvlc/win-x64/libvlc.dll','e_sqlite3.dll')) {
                $original = (Get-FileHash (Join-Path $publish $dep)).Hash
                if ((Get-FileHash (Join-Path $folder $dep)).Hash -ne $original) { throw "Mismatch in $dep" }
            }
            $player = Start-Process (Join-Path $folder 'VantaPlayer.exe') -PassThru
            try {
                for ($n=0; $n -lt 45; $n++) {
                    Start-Sleep -Seconds 1
                    $player.Refresh()
                    if ($player.HasExited) { throw 'Unexpected exit' }
                    if ($player.MainWindowHandle.ToInt64() -and $player.Responding -and $n -ge 7) { break }
                }
                if ($n -ge 45) { throw 'Aven launch failed' }
                if ($player.MainWindowTitle -ne 'Aven Video Player') {throw "Window title: $($player.MainWindowTitle)"}
            } finally {
                if (!$player.HasExited) {
                    [void]$player.CloseMainWindow()
                    if (!$player.WaitForExit(45000)) { $player.Kill(); throw 'VANTA exit timeout' }
                }
            }
        }
        $remove = Start-Process (Join-Path $check 'unins000.exe') -ArgumentList '/VERYSILENT /NORESTART' -Wait -PassThru
        if ($remove.ExitCode) { throw 'Uninstall failed' }
    }
    # ---- source zip (no bin/obj/artifacts)
    $srcStage = Join-Path $stage 'VantaPlayer'
    $exclude = @('bin', 'obj', 'artifacts', '.git', '.vs', 'TestResults', 'node_modules')
    function Copy-Clean([string]$from, [string]$to) {
        New-Item -ItemType Directory -Path $to -Force | Out-Null
        foreach ($item in Get-ChildItem -LiteralPath $from -Force) {
            if ($item.PSIsContainer) {
                if ($exclude -contains $item.Name) { continue }
                Copy-Clean $item.FullName (Join-Path $to $item.Name)
            }
            else { Copy-Item -LiteralPath $item.FullName -Destination (Join-Path $to $item.Name) }
        }
    }
    Copy-Clean $root $srcStage
    [IO.Compression.ZipFile]::CreateFromDirectory($srcStage, $projectZip, [IO.Compression.CompressionLevel]::Optimal, $true)
    Set-Stage 'Packaging' 'passed' 'portable zip, installer and source zip created'

    # ---- verify every output before declaring success
    $problems = New-Object System.Collections.Generic.List[string]
    try {
        Assert-OutputFile $portableZip (20MB)
        $miss = Test-ZipContains -ZipPath $portableZip -Prefix 'Aven Video Player/' -Required @(
            'VantaPlayer.exe', 'VantaPlayer.dll', 'libvlc/win-x64/libvlc.dll', 'libvlc/win-x64/libvlccore.dll', 'README-PORTABLE.txt', 'THIRD-PARTY-LICENSES.md')
        foreach ($m in $miss) { $problems.Add("Portable ZIP is missing $m") }
        $pluginsInZip = Get-ZipEntryCount -ZipPath $portableZip -UnderPrefix 'Aven Video Player/libvlc/win-x64/plugins/'
        if ($pluginsInZip -lt 100) { $problems.Add("Portable ZIP contains only $pluginsInZip VLC plugin files") }
    }
    catch { $problems.Add($_.Exception.Message) }
    try {
        Assert-OutputFile $projectZip (50KB)
        $miss = Test-ZipContains -ZipPath $projectZip -Prefix 'VantaPlayer/' -Required @(
            'VantaPlayer.sln', 'Directory.Build.props', '.github/workflows/build-windows.yml', 'scripts/build-windows.ps1',
            'installer/vanta.iss', 'src/VantaPlayer.App/VantaPlayer.App.csproj', 'tests/VantaPlayer.Tests/VantaPlayer.Tests.csproj')
        foreach ($m in $miss) { $problems.Add("Source ZIP is missing $m") }
    }
    catch { $problems.Add($_.Exception.Message) }
    if (-not $SkipInstaller) {
        try {
            Assert-OutputFile $setupExe (20MB)
            $head = [IO.File]::ReadAllBytes($setupExe)[0..1]
            if ($head[0] -ne 0x4D -or $head[1] -ne 0x5A) { $problems.Add('VANTA-Setup.exe is not a valid Windows executable (no MZ header).') }
        }
        catch { $problems.Add($_.Exception.Message) }
    }
    if ($problems.Count -gt 0) {
        Set-Stage 'Artifact check' 'FAILED' ($problems -join '; ')
        throw ('Output verification failed: ' + ($problems -join '; '))
    }
    $sizes = @($setupExe, $portableZip, $projectZip) | Where-Object { Test-Path -LiteralPath $_ } |
        ForEach-Object { '{0} {1:n1} MB' -f (Split-Path $_ -Leaf), ((Get-Item -LiteralPath $_).Length / 1MB) }
    Set-Stage 'Artifact check' 'passed' ($sizes -join ', ')

    Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $publish -Recurse -Force -ErrorAction SilentlyContinue
}
catch {
    $failed = $true
    $msg = $_.Exception.Message
    Write-Host "::error title=Build failed::$msg"
    Add-Summary ''
    Add-Summary "### Build failed"
    Add-Summary $msg
    # Never leave half-finished outputs behind that could be mistaken for a good release.
    foreach ($f in @($setupExe, $portableZip, $projectZip)) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue }
}
finally {
    Add-Summary ''
    Write-StageTable
    if (-not $failed) {
        Add-Summary ''
        Add-Summary '> A successful build means the code compiled, the unit tests passed and the packages are complete. It does **not** prove video or audio playback, subtitles, fullscreen, hardware decoding or the installer behave correctly on your PC - test those on Windows (docs/TESTING.md).'
    }
}

if ($failed) { exit 1 }
Write-Host 'Build finished successfully.'
