#requires -Version 7.0
# Compile the production lot formatter and export menu with in-memory game APIs.
# Uses only this project’s assets. No installed game or save data is needed.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).ProviderPath
foreach ($lib in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME "$lib.dll"))
}
$sources = @(
    Get-ChildItem -LiteralPath (Join-Path $root 'Core') -File -Filter '*.cs'
    Get-Item -LiteralPath (Join-Path $root 'Mod/ItemNames.cs'), (Join-Path $root 'Mod/Language.cs')
    Get-Item -LiteralPath (Join-Path $root 'Mod/LotIndex.cs'), (Join-Path $root 'Mod/Export.cs')
    Get-ChildItem -LiteralPath (Join-Path $root 'Tests/ItemLabels') -File -Filter '*.cs'
)
$trees = foreach ($file in $sources) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($file.FullName), $null, [IO.Path]::GetRelativePath($root, $file.FullName))
}
$refs = foreach ($file in Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -File -Filter '*.dll') {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file.FullName)
}
# Load an isolated assembly on every run. Add-Type caches the static game stubs.
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('DynamicallyLinkedLibrary')
$compiler = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ItemLabels').WithOptions($options).
    AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]]$trees).
    AddReferences([Microsoft.CodeAnalysis.MetadataReference[]]$refs)
$buffer = [IO.MemoryStream]::new()
try {
    $result = $compiler.Emit($buffer)
    if (!$result.Success) { throw ($result.Diagnostics -join "`n") }
    $tests = [Reflection.Assembly]::Load($buffer.ToArray()).GetType('ProbablyAccountant.ItemLabelTests')
    $tests.GetMethod('Run').Invoke($null, @(
        [IO.File]::ReadAllText((Join-Path $root 'Localization/en.csv')),
        [IO.File]::ReadAllText((Join-Path $root 'Localization/zh.csv')),
        [IO.Path]::Combine($root,'Reports')))
} catch {
    throw $_.Exception.GetBaseException()
} finally {
    $buffer.Dispose()
}
