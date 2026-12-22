$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$projectPath = Join-Path $repoRoot "Kerno\Kerno.csproj"
$debugOutput = Join-Path $repoRoot "Kerno\bin\Debug\net10.0-windows"
$distDir = Join-Path $repoRoot "dist\Kerno"

Write-Host "Publicando Kerno (Release, win-x64, autocontenido)..." -ForegroundColor Cyan
if (Test-Path $distDir) {
    Remove-Item -Recurse -Force $distDir
}

dotnet publish $projectPath -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o $distDir
if ($LASTEXITCODE -ne 0) {
    throw "Error al ejecutar dotnet publish."
}

$sourceBin = Join-Path $debugOutput "bin"
$sourceWww = Join-Path $debugOutput "www"

if (Test-Path $sourceBin) {
    Write-Host "Copiando binarios portátiles (bin/)..." -ForegroundColor Cyan
    Copy-Item -Path $sourceBin -Destination (Join-Path $distDir "bin") -Recurse -Force
} else {
    Write-Warning "No se encontró $sourceBin. Deberás copiar manualmente nginx/php en dist\Kerno\bin."
}

if (Test-Path $sourceWww) {
    Write-Host "Copiando carpeta web (www/)..." -ForegroundColor Cyan
    Copy-Item -Path $sourceWww -Destination (Join-Path $distDir "www") -Recurse -Force
} else {
    New-Item -ItemType Directory -Path (Join-Path $distDir "www") -Force | Out-Null
}

Write-Host "`nEmpaquetado portátil listo en:" -ForegroundColor Green
Write-Host "  $distDir" -ForegroundColor White
