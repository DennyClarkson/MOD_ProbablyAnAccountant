#requires -Version 7.0
<#
.SYNOPSIS
Compare the CPU time and managed allocation of common operations on a synthetic book.
No game process, game assemblies, save files or writes to the mod directory.
Use the same PowerShell version and parameters for both checkouts. The timings
exclude game callbacks, the canvas, disk and Steam. Use -Hashes for CSV comparisons.
#>
[CmdletBinding()]
param(
    [ValidateRange(28,2147483646)][int] $Days=112,
    [ValidateRange(1,2147483647)][int] $Pairs=32,
    [ValidateRange(1,2147483647)][int] $Samples=7,
    [switch] $Hashes,
    [string] $Source=(Split-Path -Parent $PSScriptRoot)
)
$ErrorActionPreference='Stop'
$files=@((Get-ChildItem -LiteralPath (Join-Path $Source 'Core') -File -Filter '*.cs').FullName)
$files+=Join-Path $PSScriptRoot 'LedgerBench.cs'
Add-Type -Path $files -IgnoreWarnings -WarningAction SilentlyContinue -CompilerOptions '/optimize+'
[ProbablyAccountant.LedgerBench]::Run($Days,$Pairs,$Samples,$Hashes.IsPresent)
