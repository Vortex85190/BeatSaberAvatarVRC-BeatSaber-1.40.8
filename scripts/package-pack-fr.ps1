param(
    [string]$BeatSaberDir1408 = "D:\BSManager\BSInstances\1.40.8",
    [string]$BeatSaberDir1470 = "D:\BSManager\BSInstances\Beat Saber",
    [string]$OutputDir = "C:\Users\megab\VRC2BeatSaber\dist",
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$repoRoot = Split-Path -Parent $PSScriptRoot
$csproj = Join-Path $repoRoot "BeatSaberMod\VRC2BeatSaber\VRC2BeatSaber.csproj"

if (-not $SkipBuild) {
    Write-Host "=== [1/2] Compilation Beat Saber 1.40.8 (net472) ===" -ForegroundColor Cyan
    dotnet build $csproj -c Release -f net472 -p:BeatSaberGameVersion=1.40.8 -p:BeatSaberDir="$BeatSaberDir1408" -v minimal
    if ($LASTEXITCODE -ne 0) { throw "Compilation 1.40.8 echouee." }

    Write-Host "`n=== [2/2] Compilation Beat Saber 1.47.0 (netstandard2.1) ===" -ForegroundColor Cyan
    dotnet build $csproj -c Release -f netstandard2.1 -p:BeatSaberGameVersion=1.47.0 -p:BeatSaberDir="$BeatSaberDir1470" -v minimal
    if ($LASTEXITCODE -ne 0) { throw "Compilation 1.47.0 echouee." }
}

$dll1408 = Join-Path $repoRoot "BeatSaberMod\VRC2BeatSaber\bin\Release\net472\VRC2BeatSaber.dll"
$dll1470 = Join-Path $repoRoot "BeatSaberMod\VRC2BeatSaber\bin\Release\netstandard2.1\VRC2BeatSaber.dll"
$unityPkgDir = Join-Path $repoRoot "UnityPlugin\com.vrc2beatsaber.exporter"
$installerPs1 = Join-Path $PSScriptRoot "installer.ps1"
$installerBat = Join-Path $PSScriptRoot "INSTALLER_VRC2BeatSaber.bat"

foreach ($req in @($dll1408, $dll1470, $unityPkgDir, $installerPs1, $installerBat)) {
    if (-not (Test-Path $req)) { throw "Fichier/dossier requis introuvable : $req" }
}

$packDir = Join-Path $OutputDir "VRC2BeatSaber-Pack-FR"
$zipPath = Join-Path $OutputDir "VRC2BeatSaber-Pack-FR.zip"

if (Test-Path $packDir) { Remove-Item $packDir -Recurse -Force }
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }

$dir1408 = Join-Path $packDir "BeatSaber\1.40.8\Plugins"
$dir1470 = Join-Path $packDir "BeatSaber\1.47.0\Plugins"
$dirUnity = Join-Path $packDir "Unity\com.vrc2beatsaber.exporter"

New-Item -ItemType Directory -Force -Path $dir1408, $dir1470, $dirUnity | Out-Null

Copy-Item $installerBat (Join-Path $packDir "INSTALLER_VRC2BeatSaber.bat") -Force
Copy-Item $installerPs1 (Join-Path $packDir "installer.ps1") -Force
Copy-Item $dll1408 (Join-Path $dir1408 "VRC2BeatSaber.dll") -Force
Copy-Item $dll1470 (Join-Path $dir1470 "VRC2BeatSaber.dll") -Force
Copy-Item (Join-Path $unityPkgDir "*") $dirUnity -Recurse -Force

[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $packDir,
    $zipPath,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $false
)

$fi = Get-Item $zipPath
Write-Host "`n=== Pack genere avec succes ===" -ForegroundColor Green
Write-Host "  Dossier pret a lancer : $packDir\INSTALLER_VRC2BeatSaber.bat" -ForegroundColor White
Write-Host "  Archive ZIP           : $($fi.FullName) ($($fi.Length) bytes)" -ForegroundColor White
