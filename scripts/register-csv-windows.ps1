param(
    [Parameter(Mandatory = $true)]
    [string]$ExecutablePath
)

$resolved = (Resolve-Path $ExecutablePath).Path
& $resolved --register-csv
if ($LASTEXITCODE -ne 0) {
    throw "Siesvy could not register itself as a CSV open-with application."
}
Write-Host "Siesvy is now available in the Windows Open with menu for CSV files."
