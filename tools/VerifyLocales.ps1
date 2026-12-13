#requires -Version 7.0
<#
.SYNOPSIS
Checks the two locale tables against each other and the C# source without running the mod.
.EXAMPLE
pwsh -NoProfile -File ./tools/VerifyLocales.ps1
#>
[CmdletBinding()]
param([string] $Root = (Join-Path $PSScriptRoot '..'))
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path -LiteralPath $Root).Path
$problems = [Collections.Generic.List[string]]::new()
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$used = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)

function Read-LocaleTable([string] $language) {
    $file = Join-Path $Root "Localization/$language.csv"
    $table = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    $number = 0
    foreach ($line in [IO.File]::ReadAllLines($file, $utf8)) {
        $number++
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        # Match L.T: commas after the first one are part of the value.
        $parts = $line -split ',', 2
        $key = $parts[0]
        $where = "$language.csv($number) [$key]"
        if ($parts.Count -ne 2 -or $key -cnotmatch '^[A-Za-z_][A-Za-z0-9_.-]*$') {
            $problems.Add("$where invalid key or missing delimiter")
            continue
        }
        if ($table.ContainsKey($key)) {
            $problems.Add("$where duplicate of line $($table[$key].Line)")
            continue
        }
        $value = $parts[1].Replace('\n', "`n")
        if ([string]::IsNullOrWhiteSpace($value)) { $problems.Add("$where empty translation") }
        # Validate composite formatting and compare index multisets, allowing word order to differ.
        $tokens = $value.Replace('{{', '').Replace('}}', '')
        $slots = @([regex]::Matches($tokens, '\{(\d+)') | ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object)
        $arity = if ($slots.Count) { 1 + $slots[-1] } else { 0 }
        try {
            if ($arity -gt 128) { throw 'Unexpectedly large placeholder index' }
            [void][string]::Format([Globalization.CultureInfo]::InvariantCulture, $value, [object[]]::new($arity))
        } catch { $problems.Add("$where invalid format: $($_.Exception.Message)") }
        $table.Add($key, @{Line=$number; Slots=($slots -join ','); Arity=$arity})
    }
    if ($table.Count -eq 0) { $problems.Add("$language.csv has no translations") }
    return $table
}

$en = Read-LocaleTable 'en'
$zh = Read-LocaleTable 'zh'
foreach ($key in $en.Keys) {
    if (!$zh.ContainsKey($key)) { $problems.Add("zh.csv missing [$key]") }
    elseif ($en[$key].Slots -ne $zh[$key].Slots) {
        $problems.Add("[$key] placeholder mismatch en={$($en[$key].Slots)} zh={$($zh[$key].Slots)}")
    }
}
foreach ($key in $zh.Keys) {
    if (!$en.ContainsKey($key)) { $problems.Add("en.csv missing [$key]") }
}

function Test-LocaleReference([string] $key, [string] $origin, [int] $arity = -1) {
    if ($used.Add($key) -and !$en.ContainsKey($key) -and !$zh.ContainsKey($key)) {
        $problems.Add("$origin missing translation [$key]")
    }
    if ($arity -ge 0 -and $en.ContainsKey($key) -and $en[$key].Arity -ne $arity) {
        $problems.Add("$origin [$key] supplies $arity arguments but format requires $($en[$key].Arity)")
    }
}

# Roslyn is included with PowerShell 7. Read syntax only, so comments and string literals
# containing code samples cannot be mistaken for calls or affect argument counts.
foreach ($lib in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME "$lib.dll"))
}
function Find-LocaleLiteral($node) {
    switch ($node.GetType().Name) {
        'LiteralExpressionSyntax' { if ($node.Token.Value -is [string]) { $node.Token.ValueText } }
        'ConditionalExpressionSyntax' {
            Find-LocaleLiteral $node.WhenTrue
            Find-LocaleLiteral $node.WhenFalse
        }
        'ParenthesizedExpressionSyntax' { Find-LocaleLiteral $node.Expression }
    }
}

$prefixes = @{A='a'; Kind='k'; Flow='f'}
$files = Get-ChildItem -LiteralPath (Join-Path $Root 'Mod'), (Join-Path $Root 'Core'), (Join-Path $Root 'tools') -Filter '*.cs' -File
foreach ($file in $files) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file.FullName, $utf8))
    $nodes = $tree.GetRoot().DescendantNodes()
    foreach ($node in $nodes) {
        switch ($node.GetType().Name) {
            'EnumDeclarationSyntax' {
                $enum = $node.Identifier.ValueText
                if ($prefixes.ContainsKey($enum)) {
                    foreach ($member in $node.Members) {
                        $name = $member.Identifier.ValueText
                        if ($enum -eq 'Flow' -and $name -eq 'None') { continue }
                        Test-LocaleReference ($prefixes[$enum] + $name) "$enum.$name" 0
                    }
                }
            }
            'InvocationExpressionSyntax' {
                $method = $node.Expression.ToString()
                $argsList = $node.ArgumentList.Arguments
                if ($argsList.Count -eq 0) { continue }
                $first = $argsList[0].Expression
                $source = "$($file.Name)($($node.GetLocation().GetLineSpan().StartLinePosition.Line + 1))"
                if ($method -cmatch '(^|\.)T$') {
                    foreach ($key in Find-LocaleLiteral $first) { Test-LocaleReference $key $source ($argsList.Count - 1) }
                } elseif ($file.Name -eq 'ReportExport.cs' -and $method -in 'Table','Sheet') {
                    foreach ($columns in Find-LocaleLiteral $argsList[1].Expression) {
                        foreach ($key in $columns -split '[ /]') { Test-LocaleReference $key $source 0 }
                    }
                } elseif ($file.Name -eq 'ReportExport.cs' -and $method -eq 'Name') {
                    foreach ($i in 1,2) {
                        foreach ($key in Find-LocaleLiteral $argsList[$i].Expression) { Test-LocaleReference $key $source 0 }
                    }
                } elseif ($file.Name -eq 'AnalysisPages.cs' -and $method -eq 'Text') {
                    foreach ($key in Find-LocaleLiteral $argsList[1].Expression) { Test-LocaleReference $key $source ($argsList.Count - 2) }
                } elseif ($file.Name -eq 'Overview.cs' -and $method -eq 'Slot') {
                    foreach ($key in Find-LocaleLiteral $argsList[2].Expression) { Test-LocaleReference $key $source 0 }
                } elseif (($file.Name -eq 'Overview.cs' -and $method -eq 'Component') -or
                          ($file.Name -eq 'StatementLayout.cs' -and $method -eq 'Value') -or
                          ($file.Name -eq 'TAccounts.cs' -and $method -eq 'Bal')) {
                    foreach ($key in Find-LocaleLiteral $first) { Test-LocaleReference $key $source 0 }
                } elseif ($file.Name -eq 'Reports.cs' -and $method -eq 'Metric') {
                    foreach ($prefix in 'apName','apAbout','apFormula') {
                        Test-LocaleReference ($prefix + $first.Token.ValueText) $source 0
                    }
                    Test-LocaleReference ("apRead" + $first.Token.ValueText) $source 1
                    foreach ($reason in Find-LocaleLiteral $argsList[3].Expression) {
                        Test-LocaleReference ("apWhy" + $reason) $source 0
                    }
                    $unit = if ($argsList.Count -gt 4 -and !$argsList[4].NameColon) { $argsList[4].Expression.Token.ValueText } else { 'pct' }
                    Test-LocaleReference ("apUnit" + $unit) $source 1
                }
            }
            'LiteralExpressionSyntax' {
                if ($file.Name -eq 'ShopSummary.cs' -and $node.Token.ValueText -cmatch '^why[A-Z]\w+$') {
                    foreach ($suffix in '','Up','Down') { Test-LocaleReference ($node.Token.ValueText + $suffix) $file.Name 0 }
                }
                $key = $node.Token.ValueText
                if ($file.Name -in 'Reconciliation.cs','StockEvidence.cs' -and
                    $key -cmatch '^(explain[A-Z]\w+|[a-z]+Review|q[A-Z]\w+)$') {
                    Test-LocaleReference $key $file.Name 0
                }
                if (($file.Name -in 'FinancialPdf.cs','FinancialPdfAnalysis.cs' -and $key -cmatch '^pdf[A-Z]\w+$') -or
                    ($file.Name -in 'ExcelBook.cs','ExcelRows.cs' -and $key -cmatch '^xl[A-Z0-9]\w*$')) {
                    Test-LocaleReference $key $file.Name
                }
                if (($file.Name -eq 'Csv.cs' -and $key -cmatch '^(csv[A-Z]\w+|date|voucher)$') -or
                    ($file.Name -eq 'Charts.cs' -and $key -cmatch '^chart[A-Z]\w+$') -or
                    ($file.Name -eq 'Analytics.cs' -and $key -cmatch '^dcf[A-Z]\w+$')) {
                    Test-LocaleReference $key $file.Name
                }
            }
            'VariableDeclaratorSyntax' {
                if ($file.Name -eq 'Reader.cs' -and $node.Identifier.ValueText -ceq 'Menu') {
                    foreach ($expression in $node.Initializer.Value.Expressions) {
                        foreach ($key in Find-LocaleLiteral $expression) { Test-LocaleReference $key 'Reader.Menu' 0 }
                    }
                }
            }
            'ForEachStatementSyntax' {
                $variable = [regex]::Escape($node.Identifier.ValueText)
                if ($node.Expression.Initializer -and $node.Statement.ToString() -cmatch "\bT\(\s*$variable\s*\)") {
                    foreach ($expression in $node.Expression.Initializer.Expressions) {
                        foreach ($key in Find-LocaleLiteral $expression) { Test-LocaleReference $key $file.Name 0 }
                    }
                }
            }
        }
    }
}
foreach ($index in 0..22) { Test-LocaleReference ("xl" + $index) 'ExcelBook' 0 }
foreach ($key in 'apWhynoDays','apWhyunverified','apWhymissingCost','apWhyrange','apScenario0','apScenario1','apScenario2','description') {
    Test-LocaleReference $key 'AnalysisPages' 0
}
if ($problems.Count) {
    throw ("Locale validation failed ($($problems.Count))`n" + ($problems -join "`n"))
}
Write-Output "PASS: $($en.Count) bilingual keys, $($used.Count) referenced keys, matching format arguments."
