# PowerShell 7 includes Roslyn. No SDK, NuGet restore or global installs required.
[CmdletBinding()]
param(
    [string] $GamePath = 'F:\SteamLibrary\steamapps\common\Probably Stolen',
    [switch] $Test, [switch] $OnlyTests, [switch] $Install, [switch] $Probe, [switch] $ReaderQA
)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
if($Probe -and $ReaderQA){throw 'Choose either -Probe or -ReaderQA.'}
$managed=Join-Path $GamePath 'Probably Stolen_Data\Managed'
$work=New-Item -ItemType Directory -Force -Path .scratch
$target=New-Item -ItemType Directory -Force -Path $(if($Probe){'.scratch\probe\probably_accountant'}elseif($ReaderQA){'.scratch\reader-qa\probably_accountant'}else{'dist\probably_accountant'})
foreach($lib in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp'){
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME "$lib.dll"))
}
function Build-ManagedAssembly($files,$references,$output,$kind) {
    $options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new($kind).WithOptimizationLevel('Release').WithDeterministic($true)
    $compiler=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create([IO.Path]::GetFileNameWithoutExtension($output)).WithOptions($options)
    $parse=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default
    if($ReaderQA -and $kind -eq 'DynamicallyLinkedLibrary'){
        $parse=$parse.WithPreprocessorSymbols([string[]]@('READER_QA'))
    }
    $trees=foreach($file in $files) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file.FullName),$parse,$file.Name)
    }
    $metadata=foreach($reference in $references){[Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($reference.FullName)}
    $compiler=$compiler.AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]]$trees).AddReferences([Microsoft.CodeAnalysis.MetadataReference[]]$metadata)
    $buffer=[IO.MemoryStream]::new()
    $result=$compiler.Emit($buffer)
    $result.Diagnostics | Where-Object { $_.Severity -in 'Warning','Error' -and $_.Id -ne 'CS1701' } | ForEach-Object {Write-Host $_.ToString()}
    if(!$result.Success){throw "Compilation failed for $output"}
    [IO.File]::WriteAllBytes($output,$buffer.ToArray())
    $buffer.Dispose()
    Write-Host "Built $output"
}
$core=@(Get-ChildItem ./Core -Filter *.cs -File)
if($Test -or $OnlyTests){
    $framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $refs='mscorlib','System','System.Core','System.Xml','System.IO.Compression' | ForEach-Object {Get-Item "$framework\$_.dll"}
    $exe=Join-Path $work.FullName 'BookTests.exe'
    Build-ManagedAssembly ($core+@(Get-ChildItem ./Tests -Filter *.cs -File)) $refs $exe ConsoleApplication
    & $exe
    if($LASTEXITCODE -ne 0){throw 'Test failed'}
    $replay=Join-Path $work.FullName 'ReplayTests.exe'
    $main=@(Get-Item './Mod/Main.cs')
    Build-ManagedAssembly ($core+$main+@(Get-ChildItem ./Tests/Replay -Filter *.cs -File)) $refs $replay ConsoleApplication
    & $replay
    if($LASTEXITCODE -ne 0){throw 'Lifecycle replay failed'}
    & (Join-Path $PSScriptRoot 'tools/VerifyAdapters.ps1')
    & (Join-Path $PSScriptRoot 'tools/VerifyItemLabels.ps1')
    if($OnlyTests){return}
}
$files=$core+@(Get-ChildItem ./Mod -Filter *.cs -File)
if($ReaderQA){$files+=@(Get-Item 'tools\ReaderQA.cs');Write-Warning 'QA build: synthetic pages on first open. Reinstall the normal build after inspection.'}
if($Probe){$files=@(Get-Item 'tools\Probe.cs','Mod\Entrances.cs','Mod\Language.cs')}
$refs=Get-ChildItem $managed -File -Filter *.dll | Where-Object Name -Match '^(mscorlib|netstandard|System(\..*)?|0Harmony|UnityEngine(\..*)?|Unity\.TextMeshPro|Unity\.Localization|Unity\.ResourceManager|Assembly-CSharp(-firstpass)?|DOTween(Pro)?|Newtonsoft.Json)\.dll$'
Build-ManagedAssembly $files $refs (Join-Path $target.FullName 'ProbablyAccountant.dll') DynamicallyLinkedLibrary
Copy-Item manifest.xml $target.FullName -Force
$locDir=New-Item -ItemType Directory -Force -Path (Join-Path $target.FullName 'Localization')
Copy-Item -LiteralPath Localization/en.csv,Localization/zh.csv -Destination $locDir.FullName -Force
$reportFiles='Reports/ShopLedger.ttf','Reports/OFL.txt','Reports/Theme.xml','Reports/Workbook.xml'
$reports=New-Item -ItemType Directory -Force -Path (Join-Path $target.FullName 'Reports')
Copy-Item -LiteralPath $reportFiles -Destination $reports.FullName -Force
if($Install){
    if(Get-Process -Name 'Probably Stolen' -ErrorAction SilentlyContinue){throw 'Close Probably Stolen first.'}
    $dest=Join-Path $GamePath 'Mods\probably_accountant'
    if((Test-Path $dest) -and (!(Test-Path "$dest\manifest.xml") -or ([xml](Get-Content "$dest\manifest.xml" -Raw)).Manifest.ID -ne 'probably_accountant')){throw 'Unrecognized destination'}
    [void](New-Item -ItemType Directory -Path $dest -Force)
    $locDest=New-Item -ItemType Directory -Force -Path (Join-Path $dest 'Localization')
    Copy-Item -LiteralPath "$target\manifest.xml","$target\ProbablyAccountant.dll" -Destination $dest -Force
    Copy-Item -LiteralPath "$locDir\en.csv","$locDir\zh.csv" -Destination $locDest.FullName -Force
    $reportDest=New-Item -ItemType Directory -Force -Path (Join-Path $dest 'Reports')
    foreach($file in $reportFiles){
        Copy-Item -LiteralPath (Join-Path $target.FullName $file) -Destination $reportDest.FullName -Force
    }
    Write-Host "Installed into $dest"
}
