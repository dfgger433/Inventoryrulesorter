#Requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$AssemblyPath,
    [string]$GameRoot = (Join-Path $PSScriptRoot '../../..'),
    [switch]$PrintSurface
)
$ErrorActionPreference = 'Stop'
# Read metadata without executing Unity or plugin code. Mono.Cecil ships with BepInEx.
Add-Type -Path (Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll')
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $AssemblyPath).Path)
function Format-Constant($value) { ConvertTo-Json -Compress -InputObject $value }
function Get-TypeSurface($type) {
    $kind = if ($type.IsEnum) { 'enum' } elseif ($type.IsInterface) { 'interface' } else { 'type' }
    "$kind $($type.FullName) : $($type.BaseType.FullName)"
    foreach ($field in $type.Fields) {
        if (!$field.IsPublic) { continue }
        $suffix = if ($field.HasConstant) { ' = ' + (Format-Constant $field.Constant) } else { '' }
        "field $($field.FullName)$suffix"
    }
    foreach ($method in $type.Methods) {
        if (!$method.IsPublic) { continue }
        $scope = if ($method.IsStatic) { 'static' } else { 'instance' }
        $parameters = foreach ($p in $method.Parameters) {
            $direction = if ($p.IsOut) { 'out ' } else { '' }
            $default = if ($p.HasConstant) { '=' + (Format-Constant $p.Constant) } else { '' }
            "$direction$($p.ParameterType.FullName) $($p.Name)$default"
        }
        $arity = if ($method.HasGenericParameters) { '``' + $method.GenericParameters.Count } else { '' }
        "$scope $($method.ReturnType.FullName) $($type.FullName)::$($method.Name)$arity($($parameters -join ', '))"
    }
    foreach ($nested in $type.NestedTypes) { if ($nested.IsNestedPublic) { Get-TypeSurface $nested } }
}
try {
    $surface = @("assembly $($assembly.Name.FullName)"; foreach ($type in $assembly.MainModule.Types) { if ($type.IsPublic) { Get-TypeSurface $type } })
    if ($PrintSurface) { $surface | Sort-Object -CaseSensitive; return }
    $actual = [Collections.Generic.HashSet[string]]::new([string[]]$surface, [StringComparer]::Ordinal)
    $baseline = Join-Path $PSScriptRoot '../tests/public-api-v1.txt'
    $missing = @(Get-Content -LiteralPath $baseline | Where-Object { $_ -and !$actual.Contains($_) })
    if ($missing.Count) { throw ("Public API contract changed:`n" + ($missing -join "`n")) }
} finally { $assembly.Dispose() }
