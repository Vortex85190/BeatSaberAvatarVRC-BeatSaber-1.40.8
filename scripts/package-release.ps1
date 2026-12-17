param(
    [string]$Version = "1.2.3",
    [string]$GameVersion = "1.40.8",
    [string]$OutputDir = "C:\Users\megab\VRC2BeatSaber\dist"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$repoRoot = Split-Path -Parent $PSScriptRoot
$tfm = if ($GameVersion -eq "1.47.0") { "netstandard2.1" } else { "net472" }
$dllPath = Join-Path $repoRoot "BeatSaberMod\VRC2BeatSaber\bin\Release\$tfm\VRC2BeatSaber.dll"
$unityPkgDir = Join-Path $repoRoot "UnityPlugin\com.vrc2beatsaber.exporter"

if (-not (Test-Path $dllPath)) {
    throw "Compiled DLL not found at $dllPath. Run scripts\verify-all.ps1 first."
}

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

# 1. Beat Saber / BSManager drag-and-drop ZIP:
#    Must have Plugins/VRC2BeatSaber.dll at root with forward-slash ZIP entries!
$modZipPath = Join-Path $OutputDir "VRC2BeatSaber-$Version-bs$GameVersion.zip"
if (Test-Path $modZipPath) { Remove-Item $modZipPath -Force }

$zip = [System.IO.Compression.ZipFile]::Open($modZipPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
        $zip,
        $dllPath,
        "Plugins/VRC2BeatSaber.dll",
        [System.IO.Compression.CompressionLevel]::Optimal
    ) | Out-Null
}
finally {
    $zip.Dispose()
}

# 2. Unity UPM Exporter ZIP (com.vrc2beatsaber.exporter/)
$unityZipPath = Join-Path $OutputDir "VRC2BeatSaber-UnityExporter-$Version.zip"
if (Test-Path $unityZipPath) { Remove-Item $unityZipPath -Force }

$uZip = [System.IO.Compression.ZipFile]::Open($unityZipPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    $files = Get-ChildItem -Path $unityPkgDir -Recurse -File
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($unityPkgDir.Length).TrimStart('\', '/').Replace('\', '/')
        $entryName = "com.vrc2beatsaber.exporter/$rel"
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $uZip,
            $f.FullName,
            $entryName,
            [System.IO.Compression.CompressionLevel]::Optimal
        ) | Out-Null
    }
}
finally {
    $uZip.Dispose()
}

# Verify ZIP entry paths
Write-Host "=== Packaged Release Artifacts ===" -ForegroundColor Cyan
foreach ($p in @($modZipPath, $unityZipPath)) {
    $fi = Get-Item $p
    Write-Host "  $($fi.Name) ($($fi.Length) bytes)" -ForegroundColor Green
    $chk = [System.IO.Compression.ZipFile]::OpenRead($p)
    try {
        foreach ($e in $chk.Entries) {
            Write-Host "    - $($e.FullName)"
        }
    }
    finally {
        $chk.Dispose()
    }
}
