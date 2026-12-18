<#
  Self-test for the build helper functions (ZIP verification, test-result parsing, error extraction).
  Runs in CI before the build so a broken helper is noticed immediately.
#>
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'BuildHelpers.ps1')

$failures = New-Object System.Collections.Generic.List[string]
function Check([string]$Name, [bool]$Condition) {
    if ($Condition) { Write-Host "ok   $Name" } else { Write-Host "FAIL $Name"; $failures.Add($Name) }
}

$tmp = Join-Path ([IO.Path]::GetTempPath()) ('vanta-helpers-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    # --- zip verification
    $src = Join-Path $tmp 'src/Pkg'
    New-Item -ItemType Directory -Path (Join-Path $src 'libvlc/win-x64/plugins') -Force | Out-Null
    Set-Content (Join-Path $src 'app.exe') 'x'
    Set-Content (Join-Path $src 'libvlc/win-x64/libvlc.dll') 'x'
    1..3 | ForEach-Object { Set-Content (Join-Path $src "libvlc/win-x64/plugins/p$_.dll") 'x' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = Join-Path $tmp 'pkg.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $tmp 'src'), $zip, [IO.Compression.CompressionLevel]::Optimal, $false)

    $none = Test-ZipContains -ZipPath $zip -Prefix 'Pkg/' -Required @('app.exe', 'libvlc/win-x64/libvlc.dll')
    Check 'zip: all required entries found' ($none.Count -eq 0)
    $some = Test-ZipContains -ZipPath $zip -Prefix 'Pkg/' -Required @('app.exe', 'missing.dll')
    Check 'zip: missing entry is reported' ($some.Count -eq 1 -and $some[0] -eq 'Pkg/missing.dll')
    Check 'zip: plugin file count' ((Get-ZipEntryCount -ZipPath $zip -UnderPrefix 'Pkg/libvlc/win-x64/plugins/') -eq 3)

    # --- output file assertions
    $threw = $false
    try { Assert-OutputFile (Join-Path $tmp 'nope.exe') 1 } catch { $threw = $true }
    Check 'output: missing file throws' $threw
    $empty = Join-Path $tmp 'empty.bin'
    New-Item -ItemType File -Path $empty | Out-Null
    $threw = $false
    try { Assert-OutputFile $empty 1 } catch { $threw = $true }
    Check 'output: empty file throws' $threw
    $threw = $false
    try { Assert-OutputFile $zip 10 } catch { $threw = $true }
    Check 'output: normal file passes' (-not $threw)

    # --- test result parsing
    $trxPass = Join-Path $tmp 'pass.trx'
    Set-Content $trxPass '<TestRun><ResultSummary outcome="Completed"><Counters total="5" executed="5" passed="5" failed="0"/></ResultSummary></TestRun>'
    $s = Get-TrxSummary -Path $trxPass
    Check 'trx: passing run parsed' ($s.Total -eq 5 -and $s.Failed -eq 0 -and $s.Passed -eq 5)
    $trxFail = Join-Path $tmp 'fail.trx'
    Set-Content $trxFail '<TestRun><ResultSummary outcome="Failed"><Counters total="5" executed="5" passed="3" failed="2"/></ResultSummary></TestRun>'
    Check 'trx: failing run parsed' ((Get-TrxSummary -Path $trxFail).Failed -eq 2)
    Check 'trx: missing file gives null' ($null -eq (Get-TrxSummary -Path (Join-Path $tmp 'none.trx')))
    $bad = Join-Path $tmp 'bad.trx'
    Set-Content $bad 'this is not xml'
    Check 'trx: garbage gives null' ($null -eq (Get-TrxSummary -Path $bad))

    # --- error / warning extraction
    $log = Join-Path $tmp 'build.log'
    Set-Content $log @(
        'Restoring...',
        'C:\src\A.cs(10,5): error CS1002: ; expected [C:\src\A.csproj]',
        'C:\src\B.cs(3,1): warning CS8618: Non-nullable property is uninitialized [C:\src\B.csproj]',
        'Build FAILED.')
    Check 'log: compiler error extracted' ((@(Get-ErrorLines -LogFile $log) -match 'CS1002').Count -ge 1)
    Check 'log: warning extracted' ((@(Get-WarningLines -LogFile $log) -match 'CS8618').Count -ge 1)
}
finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }

if ($failures.Count -gt 0) { Write-Host ("{0} helper check(s) failed." -f $failures.Count); exit 1 }
Write-Host 'All build-helper checks passed.'
