# Helper functions for build-windows.ps1. Kept in their own file so they can be tested without running a full build.

function Get-TrxSummary {
    <# Reads a .trx test result file. Returns $null when the file is missing or unreadable. #>
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    try {
        [xml]$x = Get-Content -LiteralPath $Path -Raw
        $c = $x.TestRun.ResultSummary.Counters
        if ($null -eq $c) { return $null }
        return [pscustomobject]@{
            Total    = [int]$c.total
            Executed = [int]$c.executed
            Passed   = [int]$c.passed
            Failed   = [int]$c.failed
            Outcome  = [string]$x.TestRun.ResultSummary.outcome
        }
    }
    catch { return $null }
}

function Test-ZipContains {
    <# Opens a ZIP and returns the list of required entries that are missing (empty list = all present). #>
    param([string]$ZipPath, [string[]]$Required, [string]$Prefix = '')
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($ZipPath)
    try {
        $names = @($zip.Entries | ForEach-Object { $_.FullName.Replace('\', '/') })
        $missing = New-Object System.Collections.Generic.List[string]
        foreach ($r in $Required) {
            $want = ($Prefix + $r).Replace('\', '/')
            if (-not ($names -contains $want)) { $missing.Add($want) }
        }
        return , @($missing)
    }
    finally { $zip.Dispose() }
}

function Get-ZipEntryCount {
    param([string]$ZipPath, [string]$UnderPrefix)
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($ZipPath)
    try {
        return @($zip.Entries | Where-Object { $_.FullName.Replace('\', '/').StartsWith($UnderPrefix) -and $_.Length -gt 0 }).Count
    }
    finally { $zip.Dispose() }
}

function Assert-OutputFile {
    <# Throws unless the file exists and is at least MinBytes long. #>
    param([string]$Path, [long]$MinBytes = 1)
    if (-not (Test-Path -LiteralPath $Path)) { throw "Expected output is missing: $Path" }
    $len = (Get-Item -LiteralPath $Path).Length
    if ($len -lt $MinBytes) { throw "Output file is too small ($len bytes, expected at least $MinBytes): $Path" }
}

function Get-ErrorLines {
    <# Extracts compiler / MSBuild / NuGet error lines from a log file. #>
    param([string]$LogFile, [int]$Max = 80)
    if (-not (Test-Path -LiteralPath $LogFile)) { return @() }
    $lines = Select-String -LiteralPath $LogFile -Pattern '(?i)\berror\b\s*[A-Za-z]*\d+\s*:|:\s*error\s|error\s+[A-Z]{2,}\d+|\bFailed\b\s+\S+' |
        ForEach-Object { $_.Line.Trim() } | Select-Object -Unique | Select-Object -First $Max
    if (-not $lines) { $lines = Get-Content -LiteralPath $LogFile -Tail 60 }
    return @($lines)
}

function Get-WarningLines {
    <# Unique warning lines (compiler, NuGet) so they can be reviewed instead of silently ignored. #>
    param([string]$LogFile, [int]$Max = 60)
    if (-not (Test-Path -LiteralPath $LogFile)) { return @() }
    return @(Select-String -LiteralPath $LogFile -Pattern '(?i):\s*warning\s+[A-Za-z]+\d+' |
        ForEach-Object { ($_.Line -replace '^\s*\S+\(\d+,\d+\):\s*', '').Trim() } | Select-Object -Unique | Select-Object -First $Max)
}
