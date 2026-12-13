#requires -Version 7.0
<#
.SYNOPSIS
Compare the CPU time and managed allocation of common operations on a synthetic book.
No game process, game assemblies, save files or writes to the mod directory.
Use the same PowerShell version and parameters for both checkouts. The timings
exclude game callbacks, the canvas, disk and Steam. Use -Hashes for CSV comparisons.
Add -Documents for XLSX and PDF generation on v0.32.0 or newer.
Add -Charts to compare full-range and page-only reads on v0.29.0 or newer.
#>
[CmdletBinding()]
param(
    [ValidateRange(28,2147483646)][int] $Days=112,
    [ValidateRange(1,2147483647)][int] $Pairs=32,
    [ValidateRange(1,2147483647)][int] $Samples=7,
    [switch] $Hashes,
    [switch] $Charts,
    [switch] $Documents,
    [string] $Source=(Split-Path -Parent $PSScriptRoot)
)
$ErrorActionPreference='Stop'
$files=@((Get-ChildItem -LiteralPath (Join-Path $Source 'Core') -File -Filter '*.cs').FullName)
$files+=Join-Path $PSScriptRoot 'LedgerBench.cs'
$options=@('/optimize+')
if($Charts) {
    if(-not (Test-Path -LiteralPath (Join-Path $Source 'Core/ChartWindow.cs'))) {
        throw 'Chart timings require ChartWindow.cs. Omit -Charts to measure an earlier release.'
    }
    $options+='/define:CHART_WINDOW'
}
if($Documents) {
    if(-not (Test-Path -LiteralPath (Join-Path $Source 'Reports/ShopLedger.ttf'))) {
        throw 'Document timings require the 0.32.0 sources and assets.'
    }
    $options+='/define:DOCUMENT_EXPORT'
}
Add-Type -Path $files -IgnoreWarnings -WarningAction SilentlyContinue -CompilerOptions $options
if($Documents){[ProbablyAccountant.LedgerBench]::DocumentRoot=(Resolve-Path -LiteralPath $Source).Path}
[ProbablyAccountant.LedgerBench]::Run($Days,$Pairs,$Samples,$Hashes.IsPresent)
