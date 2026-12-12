#requires -Version 7.0
# Local, read-only consistency checks for the Markdown conventions in this project.
[CmdletBinding()]
param([string] $Root = (Join-Path $PSScriptRoot '..'))
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path -LiteralPath $Root).ProviderPath
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$issues = [Collections.Generic.List[string]]::new()

function Read-ProjectText([string] $Name) {
    [IO.File]::ReadAllText((Join-Path $Root $Name), $utf8)
}

# The index uses plain ATX headings and inline links. Skip code fence bodies.
function Get-DocAnchors([string] $Text) {
    foreach ($heading in [regex]::Matches($Text, '(?m)^#{1,6} +(.+)$')) {
        $name = $heading.Groups[1].Value.Trim().ToLowerInvariant()
        $name -replace '[^\p{L}\p{M}\p{N} _-]', '' -replace ' ', '-'
    }
}

$docs = @{}
$anchors = @{}
foreach ($file in Get-ChildItem -LiteralPath $Root, (Join-Path $Root 'docs') -Filter '*.md' -File) {
    $name = [IO.Path]::GetRelativePath($Root, $file.FullName).Replace('\','/')
    $body = Read-ProjectText $name
    if ($body.Contains([char]0xFFFD)) { $issues.Add("$name has invalid replacement characters") }
    $docs[$name] = $body -replace '(?ms)^```[^\n]*\n.*?^```[ \t]*\r?$', ''
    $anchors[$name] = @(Get-DocAnchors $docs[$name])
}
$links = 0
foreach ($name in $docs.Keys) {
    $origin = Join-Path $Root $name
    foreach ($link in [regex]::Matches($docs[$name], '\]\(([^)\r\n]+)\)')) {
        $url = $link.Groups[1].Value
        if ($url -match '^(https?://|mailto:)') { continue }
        $links++
        $path, $fragment = $url -split '#', 2
        $path = [Uri]::UnescapeDataString($path)
        $absolute = if ($path) { [IO.Path]::GetFullPath($path, (Split-Path $origin)) } else { $origin }
        $target = [IO.Path]::GetRelativePath($Root, $absolute).Replace('\','/')
        if ([IO.Path]::IsPathRooted($path) -or $target -match '^\.\.(/|$)|^(dist|\.scratch)/' -or
                !(Test-Path -LiteralPath $absolute)) {
            $issues.Add("$name -> $url (missing or non-portable target)")
        } elseif ($fragment -and $anchors[$target] -cnotcontains [Uri]::UnescapeDataString($fragment)) {
            $issues.Add("$name -> $url (unknown heading)")
        }
    }
}

$manifest = ([xml](Read-ProjectText 'manifest.xml')).Manifest
foreach ($name in 'README.md','docs/README.md') {
    $intro = ($docs[$name] -split '\r?\n', 4)[2]
    foreach ($version in $manifest.ModVersion, $manifest.GameVersions.Version) {
        if ($intro -notmatch ('(?<![\d.])' + [regex]::Escape($version) + '(?![\d.])')) {
            $issues.Add("$name version missing from introduction: $version")
        }
    }
}
if ($docs['CHANGELOG.md'] -notmatch ('(?m)^## ' + [regex]::Escape($manifest.ModVersion) + ' ')) {
    $issues.Add('CHANGELOG.md is missing the manifest version')
}

function Get-RowIds([string] $Name, [string] $Pattern) {
    foreach ($row in [regex]::Matches($docs[$Name], "(?m)^\| *($Pattern) *\|")) {
        $row.Groups[1].Value
    }
}
$required = @(Get-RowIds 'Probably_Accountant_Proposal_v0.1.md' 'R\d+')
$tracked = @(Get-RowIds 'docs/README.md' 'R\d+')
$events = @(Get-RowIds 'docs/coverage.md' '\d+')
if (!$required.Count -or ($required -join ',') -cne ($tracked -join ',')) {
    $issues.Add('docs/README.md requirement IDs differ from the proposal')
}
if (($events -join ',') -ne (1..23 -join ',')) { $issues.Add('Expected coverage rows 1 through 23 in order') }

# Headers in the data reference must match the serializer's key order in both languages.
$keys = [regex]::Match((Read-ProjectText 'Core/Csv.cs'), '(?s)string\[\]\s+Columns\s*=\s*\{([^}]+)\}').Groups[1].Value
$keys = @([regex]::Matches($keys, '"(\w+)"') | ForEach-Object { $_.Groups[1].Value })
$rows = [regex]::Matches($docs['docs/data.md'], '(?m)^\| *(\d+) *\| *([^|\r\n]+)\| *([^|\r\n]+)\|')
if (!$keys.Count -or $rows.Count -ne $keys.Count) { $issues.Add('docs/data.md export column count differs from Core/Csv.cs') }
foreach ($lang in 'zh','en') {
    $table = @{}
    foreach ($line in ((Read-ProjectText "Localization/$lang.csv") -split '\r?\n')) {
        if ($line) { $key, $value = $line -split ',', 2; $table[$key] = $value }
    }
    $column = if ($lang -eq 'zh') { 2 } else { 3 }
    for ($i = 0; $i -lt [Math]::Min($rows.Count,$keys.Count); $i++) {
        $cells = $rows[$i].Groups
        if ([int]$cells[1].Value -ne $i+1 -or $cells[$column].Value.Trim() -cne $table[$keys[$i]]) {
            $issues.Add("docs/data.md column $($i+1) does not match $lang.$($keys[$i])")
        }
    }
}
if ($issues.Count) { throw ($issues -join [Environment]::NewLine) }
"PASS: $($docs.Count) documents, $links local links, $($tracked.Count) requirements, $($events.Count) events, $($keys.Count) bilingual export headers."
