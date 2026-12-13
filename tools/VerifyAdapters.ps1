#requires -Version 7.0
# Offline replay only. No game, SDK, package restore, filesystem writes or installation.
# Run VerifyHooks separately for game signatures. Callback timing requires an in-game test.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).ProviderPath
foreach ($name in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME "$name.dll"))
}

# Compile the full adapter files. The synthetic API lives outside the top-level Core tests.
$sources = @(
    Get-ChildItem -LiteralPath (Join-Path $root 'Core') -File -Filter '*.cs'
    foreach ($name in 'Conversions', 'WaterProcessing', 'BottlePrinting', 'Repairs', 'Economy', 'Power', 'Crafting', 'ExtraEconomy', 'Drink', 'Fermentation', 'Improvement', 'Liquid', 'Consumption', 'Commissary', 'VendingLease', 'Story', 'OtherProduction', 'NightDismantling', 'MoreProduction', 'ManualDismantling', 'AfterHours', 'Growing', 'ServiceQuote') {
        Get-Item -LiteralPath (Join-Path $root "Mod/$name.cs")
    }
    Get-ChildItem -LiteralPath (Join-Path $root 'Tests/Adapters') -File -Filter '*.cs'
    Get-ChildItem -LiteralPath (Join-Path $root 'Tests/Vending') -File -Filter '*.cs'
)
$trees = foreach ($file in $sources) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($file.FullName), $null, [IO.Path]::GetRelativePath($root, $file.FullName))
}
$refs = foreach ($file in Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -File -Filter '*.dll') {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file.FullName)
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('ConsoleApplication')
$compiler = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('AdapterTests').WithOptions($options)
$compiler = $compiler.AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]]$trees).
    AddReferences([Microsoft.CodeAnalysis.MetadataReference[]]$refs)
$buffer = [IO.MemoryStream]::new()
try {
    $result = $compiler.Emit($buffer)
    foreach ($diagnostic in $result.Diagnostics) {
        if ($diagnostic.Severity -in 'Warning', 'Error') { Write-Host $diagnostic.ToString() }
    }
    if (!$result.Success) { throw 'Offline adapter test compilation failed.' }
    $assembly = [Reflection.Assembly]::Load($buffer.ToArray())
    $assembly.EntryPoint.Invoke($null, @())
} catch {
    throw $_.Exception.GetBaseException()
} finally {
    $buffer.Dispose()
}
