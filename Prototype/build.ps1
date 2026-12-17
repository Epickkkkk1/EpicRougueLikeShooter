# Builds Prototype\Build\LastCoordinate_Prototype.exe. Requires an activated Unity license.
$unity = "C:/Users/mahun/2022.3.62f3c1/Editor/Unity.exe"
$project = Join-Path $PSScriptRoot "LastCoordinate_Prototype"
$log = Join-Path $PSScriptRoot "build.log"

& $unity -batchmode -nographics -quit -projectPath $project `
    -executeMethod LastCoordinate.Prototype.EditorTools.PrototypeBuild.BuildWindows `
    -logFile $log | Out-Null

if ($LASTEXITCODE -ne 0) {
    Write-Host "Build failed (exit $LASTEXITCODE). Errors from $log :"
    Select-String -Path $log -Pattern "error CS|No valid Unity Editor license|PROTOTYPE BUILD" | ForEach-Object { $_.Line }
    exit $LASTEXITCODE
}
Select-String -Path $log -Pattern "PROTOTYPE BUILD" | ForEach-Object { $_.Line }
