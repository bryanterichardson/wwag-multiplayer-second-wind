param(
    [string]$GameDir = ${env:WWAG_GAME_DIR},
    [string]$BepInExCore = ${env:BEPINEX_CORE}
)
$ErrorActionPreference = 'Stop'
if (!$GameDir) {
    $GameDir = Join-Path ${env:ProgramFiles(x86)} 'Steam\steamapps\common\Wizard with a Gun'
}
if (!$BepInExCore) { $BepInExCore = Join-Path $GameDir 'BepInEx\core' }
$managed = Join-Path $GameDir 'wizardwithagun_Data\Managed'
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$refs = @()
foreach ($name in 'BepInEx','0Harmony') {
    $refs += Join-Path $BepInExCore "$name.dll"
}
foreach ($name in 'GGNet','UnityEngine','UnityEngine.CoreModule','netstandard','WizGun',
    'GGUtil','GGECS','Unity.Collections','UnityEngine.InputLegacyModule','UnityEngine.UI','UnityEngine.UIModule','UnityEngine.TextRenderingModule','GGWorldGen') {
    $refs += Join-Path $managed "$name.dll"
}
foreach ($path in @($compiler) + $refs) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing $path. Check -GameDir, -BepInExCore and the .NET Framework compiler."
    }
}
$references = foreach ($ref in $refs) { "/r:$ref" }
Push-Location -LiteralPath $PSScriptRoot
try {
    & $compiler /nologo /target:library /out:SecondWind.dll @references SecondWind.cs Recovery.cs Wire.cs StableInventory.cs
    if ($LASTEXITCODE) { throw 'Second Wind compilation failed' }
} finally {
    Pop-Location
}
