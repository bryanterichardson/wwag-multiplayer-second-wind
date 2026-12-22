param(
    [string]$GameDir = ${env:WWAG_GAME_DIR},
    [string]$BepInExCore = ${env:BEPINEX_CORE}
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\build.ps1" -GameDir $GameDir -BepInExCore $BepInExCore
$managed = (Resolve-Path -LiteralPath $managed).Path
$BepInExCore = (Resolve-Path -LiteralPath $BepInExCore).Path
Push-Location -LiteralPath $PSScriptRoot
try {
    foreach ($suite in 'Test','SyncTest','HookTest') {
        & $compiler /nologo /r:SecondWind.dll "/r:$BepInExCore\Mono.Cecil.dll" "$suite.cs"
        if ($LASTEXITCODE) { throw "$suite compilation failed" }
        & ".\$suite.exe" $managed $BepInExCore
        if ($LASTEXITCODE) { throw "$suite failed" }
    }
} finally {
    Pop-Location
}
