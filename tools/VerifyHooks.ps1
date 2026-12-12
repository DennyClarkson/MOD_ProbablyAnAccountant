#requires -Version 7.0
<#
.SYNOPSIS
Checks this mod's compiled, class-level Harmony observers against the installed game.
.EXAMPLE
pwsh -NoProfile -File ./tools/VerifyHooks.ps1 -Verbose
.EXAMPLE
pwsh -NoProfile -File ./tools/VerifyHooks.ps1 -GamePath 'D:\Games\Probably Stolen' -DllPath './candidate.dll'
.NOTES
Exit 0 means all targets and signatures passed. Exit 1 indicates an invalid or
unsupported declaration, a missing input or a metadata error. No patch is applied.
Only the metadata reader is loaded for execution. The game and mod are read as data.
#>
[CmdletBinding()]
param(
    [string] $GamePath = 'F:\SteamLibrary\steamapps\common\Probably Stolen',
    [string] $DllPath = (Join-Path $PSScriptRoot '../dist/probably_accountant/ProbablyAccountant.dll')
)
$ErrorActionPreference = 'Stop'

function Resolve-HookTarget($attribute, $module) {
    $parameters = $attribute.Constructor.Parameters.ParameterType.FullName -join ','
    if ($parameters -cnotin 'System.Type,System.String','System.Type,System.String,System.Type[]') {
        throw "Unsupported HarmonyPatch constructor $($attribute.Constructor.FullName)"
    }
    $values = $attribute.ConstructorArguments
    $typeRef = $values[0].Value
    $name = $values[1].Value
    $type = $module.GetType($typeRef.FullName)
    if ($typeRef.Scope.Name -cne $module.Assembly.Name.Name -or !$type) {
        throw "Unknown game type [$($typeRef.Scope.Name)]$($typeRef.FullName)"
    }
    $types = @()
    if ($values.Count -eq 3) { $types = @($values[2].Value | ForEach-Object { $_.Value.FullName }) }
    Resolve-GameMethod $type $name $types ($values.Count -eq 3)
}

function Resolve-GameMethod($type, $name, $types, $exact) {
    $requested = "$($type.FullName)::$name"
    $candidates = @($type.Methods | Where-Object Name -CEQ $name)
    $found = $candidates
    if ($exact) {
        $requested += '(' + ($types -join ',') + ')'
        # Compare ordered CLR parameter names, including array rank, generic
        # arguments and byrefs. Unity can forward BCL types through netstandard.
        $found = @(foreach ($candidate in $candidates) {
            if ($candidate.Parameters.Count -ne $types.Count) { continue }
            $index = 0
            while ($index -lt $types.Count -and
                $candidate.Parameters[$index].ParameterType.FullName -ceq $types[$index]) { $index++ }
            if ($index -eq $types.Count) { $candidate }
        })
    }
    if ($found.Count -ne 1) {
        throw "Expected one target for $requested, found $($found.Count). Candidates: $($candidates.FullName -join ' | ')"
    }
    $target = $found[0]
    if (!$target.HasBody -or $target.IsAbstract -or $target.HasGenericParameters -or $type.HasGenericParameters) {
        throw "Unsupported target $($target.FullName)"
    }
    return $target
}

# Only accept Story's literal Add registrations, never execute the mod or
# assume an unrecognized dynamic selector is harmless.
function Resolve-StoryTargets($patch, $module, $checkSource) {
    $prepare = @($patch.Methods | Where-Object Name -CEQ Prepare)
    $selector = @($patch.Methods | Where-Object Name -CEQ Targets)
    $add = @($patch.Methods | Where-Object Name -CEQ Add)
    if ($prepare.Count -ne 1 -or $selector.Count -ne 1 -or $add.Count -ne 1 -or
        !$prepare[0].IsStatic -or !$selector[0].IsStatic -or
        $prepare[0].ReturnType.FullName -cne 'System.Boolean' -or
        $selector[0].ReturnType.FullName -cne 'System.Collections.Generic.IEnumerable`1<System.Reflection.MethodBase>' -or
        $prepare[0].Parameters.Count -or $selector[0].Parameters.Count -or
        $prepare[0].CustomAttributes.AttributeType.FullName -cnotcontains 'HarmonyLib.HarmonyPrepare' -or
        $selector[0].CustomAttributes.AttributeType.FullName -cnotcontains 'HarmonyLib.HarmonyTargetMethods' -or
        $add[0].Body.Instructions.Operand.FullName -cnotcontains 'System.Reflection.MethodBase ModReflect::Target(System.String,System.String,System.Type[])' -or
        $add[0].Body.Instructions.Operand.FullName -cnotcontains 'System.Type[] System.Type::EmptyTypes' -or
        ($selector[0].Body.Instructions.OpCode.Name -join ',') -cne 'ldsfld,callvirt,ret' -or
        $selector[0].Body.Instructions[0].Operand.Name -cne 'Rules' -or
        $selector[0].Body.Instructions[1].Operand.Name -cne 'get_Keys') {
        throw 'Unsupported Story target selector or registration helper'
    }
    $il = @($prepare[0].Body.Instructions | Where-Object { $_.OpCode.Name -cne 'nop' })
    $calls = @($il | Where-Object { $_.OpCode.Name -ceq 'call' -and $_.Operand.FullName -ceq $add[0].FullName })
    $start = @($il | Where-Object { $_.OpCode.Name -ceq 'stsfld' -and $_.Operand.Name -ceq 'resolved' })
    if (!$calls.Count -or $start.Count -ne 1) { throw 'Cannot identify Story.Prepare registrations' }
    if ($checkSource) {
        $source = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../Mod/Story.cs') -Raw
        $rows = [regex]::Matches($source, '(?ms)^\s*Add\("([^"]+)",\s*"([^"]+)",(.*?)\);')
        if ($rows.Count -ne $calls.Count) { throw 'Story registration count differs from source' }
    }
    $index = [array]::IndexOf($il,$start[0]) + 1
    $row = 0
    foreach ($call in $calls) {
        $end = [array]::IndexOf($il,$call)
        $argsIL = $il[$index..($end-1)]
        $index = $end + 1
        $ops = $argsIL.OpCode.Name -join ','
        $num = 'ldc\.i4(?:\.[0-8s])?'
        if ($ops -cnotmatch "^ldstr,ldstr,ldstr,$num,(?:ldnull|$num,newarr(?:,dup,$num,ldtoken,call,stelem\.ref)*),(?:call|$num,newarr(?:,dup,$num,ldstr,stelem\.ref)*)$") {
            throw "Unsupported Story.Add arguments at $call"
        }
        $typeName = $argsIL[0].Operand
        $method = $argsIL[1].Operand
        $types = @($argsIL | Where-Object { $_.OpCode.Name -ceq 'ldtoken' } | ForEach-Object { $_.Operand.FullName })
        if ($argsIL[4].OpCode.Name -cne 'ldnull' -and
            ($argsIL[5].Operand.FullName -cne 'System.Type' -or $argsIL[4].OpCode.Name -cne "ldc.i4.$($types.Count)")) {
            throw "Unsupported type array for $typeName.$method"
        }
        if ($checkSource) {
            $groups = $rows[$row].Groups
            $expected = @([regex]::Matches($groups[3].Value, 'typeof\((\w+)\)') | ForEach-Object {
                switch -CaseSensitive ($_.Groups[1].Value) {
                    int { 'System.Int32' }
                    bool { 'System.Boolean' }
                    default { $_ }
                }
            })
            if ($groups[1].Value -cne $typeName -or $groups[2].Value -cne $method -or
                ($types -join ',') -cne ($expected -join ',')) { throw "Story source differs at $typeName.$method" }
        }
        $row++
        $type = $module.GetType($typeName.Replace('+','/'))
        if (!$type) { throw "Unknown Story type $typeName" }
        Resolve-GameMethod $type $method $types $true
    }
}

function Test-HookObservers($patch, $target, $stats) {
    $handlers = @($patch.Methods | Where-Object Name -CIn 'Prefix','Postfix','Finalizer')
    if (!$handlers.Count) { throw 'No Prefix, Postfix or Finalizer found' }
    $seen = @{}
    $state = @{}
    foreach ($handler in $handlers) {
        $kind = $handler.Name
        $signature = $handler.FullName
        if ($seen.ContainsKey($kind)) { throw "Duplicate handler $signature" }
        $seen[$kind] = $true
        if (!$handler.IsStatic -or !$handler.HasBody -or $handler.HasGenericParameters -or
            $handler.ReturnType.FullName -cne 'System.Void') {
            throw "Expected a static void observer with a method body, found $signature"
        }
        foreach ($parameter in $handler.Parameters) {
            $name = $parameter.Name
            $actual = $parameter.ParameterType.FullName
            if ($name -ceq '__state') {
                if ($kind -ceq 'Prefix') {
                    if (!$parameter.IsOut -or !$parameter.ParameterType.IsByReference) {
                        throw "Expected out __state in $signature"
                    }
                    $state[$kind] = $parameter.ParameterType.ElementType.FullName
                } else {
                    $state[$kind] = $actual
                }
                continue
            }
            if ($name -ceq '__originalMethod') {
                $expected = 'System.Reflection.MethodBase'
            } elseif ($name -ceq '__instance') {
                if ($target.IsStatic) { throw "Static target has no __instance in $signature" }
                $expected = $target.DeclaringType.FullName
                $stats.Instances++
            } elseif ($name -ceq '__result') {
                $expected = $target.ReturnType.FullName
                if ($expected -ceq 'System.Void') { throw "Void target has no __result in $signature" }
                $stats.Results++
            } elseif ($name -cmatch '^__(\d+)$') {
                $position = [int]$Matches[1]
                if ($position -ge $target.Parameters.Count) { throw "Out-of-range $name in $signature" }
                $expected = $target.Parameters[$position].ParameterType.FullName
                $stats.Arguments++
            } else {
                throw "Unsupported parameter '$name' in $signature"
            }
            if ($actual -cne $expected) { throw "$name expected $expected, found $actual in $signature" }
        }
        Write-Verbose "$signature [$($handler.Parameters.Name -join ', ')]"
        $stats.Handlers++
    }
    if ($state.Count) {
        if (!$state.ContainsKey('Prefix') -or $state.Count -lt 2) {
            throw 'Expected __state in Prefix and at least one consumer'
        }
        foreach ($kind in 'Postfix','Finalizer') {
            if ($state.ContainsKey($kind) -and $state[$kind] -cne $state.Prefix) {
                throw "$kind __state expected $($state.Prefix), found $($state[$kind])"
            }
        }
        $stats.StatePairs++
    }
}

$game = $mod = $null
$status = 1
try {
    $managed = Join-Path $GamePath 'Probably Stolen_Data/Managed'
    $reader = (Resolve-Path -LiteralPath (Join-Path $managed 'DseCecil.dll')).ProviderPath
    $gameDll = (Resolve-Path -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll')).ProviderPath
    $modDll = (Resolve-Path -LiteralPath $DllPath).ProviderPath
    [void][Reflection.Assembly]::LoadFrom($reader)
    $game = [DseCecil.AssemblyDefinition]::ReadAssembly($gameDll)
    $mod = [DseCecil.AssemblyDefinition]::ReadAssembly($modDll)
    $stats = @{ Handlers=0; StatePairs=0; Instances=0; Arguments=0; Results=0 }
    $targets = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $errors = [Collections.Generic.List[string]]::new()
    $declarations = 0
    foreach ($patch in $mod.MainModule.GetTypes()) {
        $attributes = @($patch.CustomAttributes | Where-Object { $_.AttributeType.FullName -ceq 'HarmonyLib.HarmonyPatch' })
        $story = $patch.FullName -ceq 'ProbablyAccountant.Story' -and $attributes.Count -eq 1 -and
            $attributes[0].ConstructorArguments.Count -eq 0
        foreach ($method in $patch.Methods) {
            foreach ($marker in $method.CustomAttributes) {
                if ($story -and $method.Name -ceq 'Targets' -and $marker.AttributeType.FullName -ceq 'HarmonyLib.HarmonyTargetMethods') { continue }
                if ($marker.AttributeType.FullName -cmatch '^HarmonyLib\.Harmony(Patch|TargetMethods?|Prefix|Postfix|Finalizer|Transpiler)$') {
                    $errors.Add("Unsupported method-level $($marker.AttributeType.Name) on $($method.FullName)")
                }
            }
        }
        if (!$attributes.Count) { continue }
        $declarations++
        $context = $patch.FullName
        try {
            if ($attributes.Count -ne 1) { throw 'Expected one class-level HarmonyPatch declaration' }
            if ($patch.Methods.Name -cmatch '^(TargetMethods?|Transpiler)$') { throw 'Unsupported dynamic target or transpiler' }
            $resolved = if ($story) {
                Resolve-StoryTargets $patch $game.MainModule (!$PSBoundParameters.ContainsKey('DllPath'))
            } else { Resolve-HookTarget $attributes[0] $game.MainModule }
            foreach ($target in $resolved) {
                $context = "$($patch.FullName) => $($target.FullName)"
                if (!$targets.Add($target.FullName)) { throw 'Duplicate target' }
                Test-HookObservers $patch $target $stats
                Write-Output $context
            }
        } catch {
            $errors.Add("$context | $($_.Exception.Message)")
        }
    }
    if (!$declarations) { $errors.Add("No HarmonyPatch declarations in $modDll") }
    # Guard against a probe-only or incomplete default build. Explicit candidates
    # can be verified independently of the current working tree.
    if (!$PSBoundParameters.ContainsKey('DllPath')) {
        $sources = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../Mod') -File -Filter '*.cs'
        $count = @($sources | Select-String -Pattern '^\s*\[HarmonyPatch(?:\(|\])' -CaseSensitive).Count
        if ($count -ne $declarations) {
            $errors.Add("Source contains $count HarmonyPatch declarations but $modDll contains $declarations")
        }
    }
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    Write-Output ("OK targets=$($targets.Count) handlers=$($stats.Handlers) statePairs=$($stats.StatePairs) " +
        "instances=$($stats.Instances) arguments=$($stats.Arguments) results=$($stats.Results)")
    $status = 0
} catch {
    [Console]::Error.WriteLine("VerifyHooks failed: $($_.Exception.Message)")
} finally {
    if ($null -ne $mod) { $mod.Dispose() }
    if ($null -ne $game) { $game.Dispose() }
}
exit $status
