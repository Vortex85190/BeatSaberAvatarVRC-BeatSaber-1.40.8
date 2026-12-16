param(
    [string]$BeatSaberDir = "D:\steam\steamapps\common\Beat Saber"
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$srcDll = Join-Path $repoRoot "BeatSaberMod\VRC2BeatSaber\bin\Release\net472\VRC2BeatSaber.dll"

if (-not (Test-Path $srcDll)) {
    Write-Host "DLL introuvable. Lancement de la compilation..." -ForegroundColor Yellow
    dotnet build (Join-Path $repoRoot "BeatSaberMod\VRC2BeatSaber\VRC2BeatSaber.csproj") -c Release -p:BeatSaberDir="$BeatSaberDir" -v minimal
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

if (-not (Test-Path $BeatSaberDir)) {
    Write-Host "ERREUR: Dossier Beat Saber introuvable : $BeatSaberDir" -ForegroundColor Red
    exit 1
}

$bsProc = Get-Process "Beat Saber" -ErrorAction SilentlyContinue
if ($bsProc) {
    $pendingDir = Join-Path $BeatSaberDir "IPA\Pending\Plugins"
    New-Item -ItemType Directory -Force -Path $pendingDir | Out-Null
    $dest = Join-Path $pendingDir "VRC2BeatSaber.dll"
    Copy-Item $srcDll $dest -Force
    Write-Host "Beat Saber en cours d'execution (PID=$($bsProc.Id))." -ForegroundColor Yellow
    Write-Host "DLL copiee dans IPA Pending : $dest" -ForegroundColor Green
    Write-Host "Ferme et relance Beat Saber pour que BSIPA l'applique automatiquement." -ForegroundColor Cyan
} else {
    $pluginsDir = Join-Path $BeatSaberDir "Plugins"
    New-Item -ItemType Directory -Force -Path $pluginsDir | Out-Null
    $dest = Join-Path $pluginsDir "VRC2BeatSaber.dll"
    Copy-Item $srcDll $dest -Force
    Write-Host "DLL installee directement dans : $dest" -ForegroundColor Green
}

Get-Item $dest | Select-Object FullName, Length, LastWriteTime
