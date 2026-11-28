param(
    [string]$GameRoot = (Resolve-Path "$PSScriptRoot\..\..").Path
)

$ErrorActionPreference = 'Stop'

$cecilPath = Join-Path $GameRoot 'BepInEx\core\Mono.Cecil.dll'
$managedDir = Join-Path $GameRoot 'DLA_Data\Managed'
$bepInExCoreDir = Join-Path $GameRoot 'BepInEx\core'

if (-not (Test-Path $cecilPath)) {
    throw "Mono.Cecil.dll not found at '$cecilPath'. Pass -GameRoot <path-to-game>."
}
if (-not (Test-Path $managedDir)) {
    throw "Managed directory not found at '$managedDir'."
}

Add-Type -Path $cecilPath

function Strip-Type {
    param([Mono.Cecil.TypeDefinition]$Type)

    foreach ($field in $Type.Fields) {
        if ($null -ne $field.InitialValue -and $field.InitialValue.Length -gt 0) {
            $field.InitialValue = [byte[]]@()
            $field.Attributes = [Mono.Cecil.FieldAttributes](
                ([int]$field.Attributes) -band (-bnot ([int][Mono.Cecil.FieldAttributes]::HasFieldRVA))
            )
        }
    }

    foreach ($method in $Type.Methods) {
        if ($method.HasBody) {
            $body = New-Object Mono.Cecil.Cil.MethodBody($method)
            $body.InitLocals = $false
            $il = $body.GetILProcessor()
            $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldnull)
            $il.Emit([Mono.Cecil.Cil.OpCodes]::Throw)
            $method.Body = $body
        }
    }

    foreach ($nested in $Type.NestedTypes) {
        Strip-Type $nested
    }
}

$targetAssemblies = @(
    'Assembly-CSharp.dll',
    'com.rlabrecque.steamworks.net.dll',
    'Unity.InputSystem.dll',
    'UnityEngine.UI.dll',
    'Unity.TextMeshPro.dll'
)

$resolver = New-Object Mono.Cecil.DefaultAssemblyResolver
$resolver.AddSearchDirectory($managedDir)
$resolver.AddSearchDirectory($bepInExCoreDir)

$readerParams = New-Object Mono.Cecil.ReaderParameters
$readerParams.AssemblyResolver = $resolver
$readerParams.ReadSymbols = $false
$readerParams.InMemory = $true

try {
    foreach ($fileName in $targetAssemblies) {
        $srcPath = Join-Path $managedDir $fileName
        $dstPath = Join-Path $PSScriptRoot $fileName

        if (-not (Test-Path $srcPath)) {
            throw "Source assembly not found: '$srcPath'"
        }

        $asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($srcPath, $readerParams)
        try {
            foreach ($module in $asm.Modules) {
                $module.Resources.Clear()
                foreach ($type in $module.Types) {
                    Strip-Type $type
                }
            }
            $asm.Write($dstPath)
        }
        finally {
            $asm.Dispose()
        }

        $srcSize = (Get-Item $srcPath).Length
        $dstSize = (Get-Item $dstPath).Length
        Write-Output ("Generated stub {0}: {1:N0} bytes -> {2:N0} bytes" -f $fileName, $srcSize, $dstSize)
    }
}
finally {
    $resolver.Dispose()
}
