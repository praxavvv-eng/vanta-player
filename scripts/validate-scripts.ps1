<#
  Parses every PowerShell script in this repository and fails on the first syntax error.
  Runs in GitHub Actions BEFORE the build script, so a typo is reported in seconds with a file and line number.
#>
[CmdletBinding()]
param([string]$Root = (Join-Path $PSScriptRoot '..'))

$bad = 0
$files = Get-ChildItem -Path $Root -Recurse -Include *.ps1, *.psm1 -File |
    Where-Object { $_.FullName -notmatch '[\\/](bin|obj|artifacts|\.git)[\\/]' }

foreach ($f in $files) {
    $tokens = $null
    $errors = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$tokens, [ref]$errors)
    if ($errors -and $errors.Count -gt 0) {
        $bad++
        foreach ($e in $errors) {
            $rel = $f.FullName.Substring((Resolve-Path $Root).Path.Length).TrimStart('\', '/')
            Write-Host "::error file=$rel,line=$($e.Extent.StartLineNumber),col=$($e.Extent.StartColumnNumber)::$($e.Message)"
            Write-Host ("{0}:{1}:{2} {3}" -f $rel, $e.Extent.StartLineNumber, $e.Extent.StartColumnNumber, $e.Message)
        }
    }
    else {
        Write-Host ("OK  {0}" -f $f.Name)
    }
}

if ($files.Count -eq 0) { Write-Host '::error::No PowerShell scripts were found to validate.'; exit 1 }
if ($bad -gt 0) { Write-Host "$bad script(s) have syntax errors."; exit 1 }
Write-Host "All $($files.Count) PowerShell scripts parse correctly."
