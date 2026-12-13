#requires -Version 7.0
# Builds and verifies a local, source-matched archive. Never installs.
[CmdletBinding()]
param([string]$GamePath = 'F:\SteamLibrary\steamapps\common\Probably Stolen')
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot
Push-Location -LiteralPath $project
try {
    $manifest=([xml](Get-Content -LiteralPath 'manifest.xml' -Raw)).Manifest
    $version=$manifest.ModVersion
    if($manifest.ID -cne 'probably_accountant' -or $version -notmatch '^\d+\.\d+\.\d+$') { throw 'Unexpected manifest' }
    $folder=Join-Path $project 'dist/probably_accountant'
    $zip=Join-Path $project "dist/ProbablyAccountant-$version.zip"
    & ./build.ps1 -GamePath $GamePath -Test
    & ./tools/VerifyHooks.ps1 -GamePath $GamePath | Select-Object -Last 1
    if($LASTEXITCODE -ne 0){throw 'Hook verification failed'}
    & ./tools/VerifyLocales.ps1
    & ./tools/VerifyDesk.ps1
    & ./tools/VerifyDocs.ps1
    $expected='Localization/en.csv','Localization/zh.csv','manifest.xml','ProbablyAccountant.dll'
    $expected+='Reports/OFL.txt','Reports/ShopLedger.ttf','Reports/Theme.xml','Reports/Workbook.xml'
    $actual=Get-ChildItem -LiteralPath $folder -File -Force -Recurse |
        ForEach-Object { [IO.Path]::GetRelativePath($folder,$_.FullName).Replace('\','/') }
    if(Compare-Object $expected $actual -CaseSensitive){throw 'Unexpected build contents'}
    $keys=$expected | ForEach-Object { "probably_accountant/$_" }
    if(!(Test-Path -LiteralPath $zip)){
        $output=[IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach($file in $expected){
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($output,
                    (Join-Path $folder $file),"probably_accountant/$file")
            }
        } finally { $output.Dispose() }
    } else { Write-Host "Preserving existing $zip and verifying contents" }
    $archive=[IO.Compression.ZipFile]::OpenRead($zip)
    try {
        if((Compare-Object $keys $archive.Entries.FullName -CaseSensitive) -or $archive.Entries.Count -ne $expected.Count){
            throw 'Archive has unexpected entries'
        }
        foreach($file in $expected){
            $inputStream=$archive.GetEntry("probably_accountant/$file").Open()
            try { $inZip=(Get-FileHash -InputStream $inputStream -Algorithm SHA256).Hash }
            finally { $inputStream.Dispose() }
            $onDisk=(Get-FileHash -LiteralPath (Join-Path $folder $file) -Algorithm SHA256).Hash
            if($inZip -cne $onDisk){ throw "Archive differs from build ($file). Preserve the old package and use a new version." }
        }
    } finally { $archive.Dispose() }
    Write-Host 'PASS: package entries and all eight SHA-256 hashes verified.'
    Get-FileHash -LiteralPath $zip,(Join-Path $folder 'ProbablyAccountant.dll') -Algorithm SHA256 |
        ForEach-Object { "$($_.Hash)  $(Split-Path $_.Path -Leaf)" }
} finally { Pop-Location }
