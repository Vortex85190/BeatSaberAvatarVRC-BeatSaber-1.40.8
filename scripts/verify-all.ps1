param(
    [string]$BeatSaberDir = "D:\steam\steamapps\common\Beat Saber",
    [string]$UnityEditorDir = "C:\Program Files\Unity\Hub\Editor\2022.3.22f1"
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$failed = $false

Write-Host "=================================================" -ForegroundColor Cyan
Write-Host " VRC2BeatSaber - Full Verification Suite (SDD/AX)" -ForegroundColor Cyan
Write-Host "=================================================" -ForegroundColor Cyan

# 1. Build Beat Saber 1.40.8 Mod
Write-Host "`n[1/5] Building Beat Saber 1.40.8 Mod (Release)..." -ForegroundColor Yellow
$bsProj = Join-Path $repoRoot "BeatSaberMod\VRC2BeatSaber\VRC2BeatSaber.csproj"
dotnet build $bsProj -c Release -p:BeatSaberDir="$BeatSaberDir" -v minimal
if ($LASTEXITCODE -ne 0) {
    Write-Host "FAIL: Beat Saber mod build failed." -ForegroundColor Red
    exit 1
}

# 2. Verify Embedded Resources in VRC2BeatSaber.dll
Write-Host "`n[2/5] Verifying BSIPA manifest & BSML embedded resources..." -ForegroundColor Yellow
$dllPath = Join-Path $repoRoot "BeatSaberMod\VRC2BeatSaber\bin\Release\net472\VRC2BeatSaber.dll"
$bytes = [System.IO.File]::ReadAllBytes($dllPath)
$asm = [System.Reflection.Assembly]::Load($bytes)
$resources = $asm.GetManifestResourceNames()
$requiredResources = @(
    "VRC2BeatSaber.manifest.json",
    "VRC2BeatSaber.UI.VrcAvatarTab.bsml",
    "VRC2BeatSaber.UI.VrcAvatarMainView.bsml"
)
foreach ($req in $requiredResources) {
    if ($resources -contains $req) {
        Write-Host "  OK: $req" -ForegroundColor Green
    } else {
        Write-Host "  MISSING RESOURCE: $req (found: $($resources -join ', '))" -ForegroundColor Red
        $failed = $true
    }
}

# 3. Verify Unity 2022.3.22f1 Plugin Compilation
Write-Host "`n[3/5] Compiling Unity Exporter Plugin against Unity 2022.3.22f1..." -ForegroundColor Yellow
$managed = Join-Path $UnityEditorDir "Editor\Data\Managed\UnityEngine"
if (Test-Path $managed) {
    $tmpDir = Join-Path $env:TEMP "VRC2BS_VerifyUnity"
    New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null
    $unityPluginRoot = Join-Path $repoRoot "UnityPlugin\com.vrc2beatsaber.exporter"
    $verifyCsproj = Join-Path $tmpDir "VerifyUnity.csproj"
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net472</TargetFramework>
    <LangVersion>9.0</LangVersion>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$unityPluginRoot\Runtime\*.cs" />
    <Compile Include="$unityPluginRoot\Editor\*.cs" />
  </ItemGroup>
  <ItemGroup>
    <Reference Include="$managed\UnityEngine.CoreModule.dll" />
    <Reference Include="$managed\UnityEngine.AnimationModule.dll" />
    <Reference Include="$managed\UnityEngine.AssetBundleModule.dll" />
    <Reference Include="$managed\UnityEngine.IMGUIModule.dll" />
    <Reference Include="$managed\UnityEngine.PhysicsModule.dll" />
    <Reference Include="$managed\UnityEngine.AudioModule.dll" />
    <Reference Include="$managed\UnityEngine.JSONSerializeModule.dll" />
    <Reference Include="$managed\UnityEngine.TextRenderingModule.dll" />
    <Reference Include="$managed\UnityEditor.CoreModule.dll" />
    <Reference Include="$managed\UnityEditor.dll" />
  </ItemGroup>
</Project>
"@ | Set-Content -Path $verifyCsproj -Encoding UTF8

    dotnet build $verifyCsproj -v minimal
    if ($LASTEXITCODE -ne 0) {
        Write-Host "FAIL: Unity plugin compilation failed." -ForegroundColor Red
        exit 1
    }
} else {
    Write-Host "  SKIP: Unity 2022.3.22f1 not found at $managed" -ForegroundColor DarkYellow
}

# 4. Verify Manifest Schema Parity (Unity <-> Beat Saber)
Write-Host "`n[4/5] Verifying VrcBsAvatarManifest JSON field parity (Unity <-> Beat Saber)..." -ForegroundColor Yellow
$unityManifest = Get-Content (Join-Path $repoRoot "UnityPlugin\com.vrc2beatsaber.exporter\Runtime\VrcBsAvatarManifest.cs") -Raw
$bsManifest = Get-Content (Join-Path $repoRoot "BeatSaberMod\VRC2BeatSaber\Models\VrcBsManifest.cs") -Raw

function Get-ClassFields([string]$src, [string]$className) {
    $m = [regex]::Match($src, "(?:class|struct)\s+$className\s*\{(?<body>[\s\S]*?)\n    \}")
    if (-not $m.Success) { return @() }
    return [regex]::Matches($m.Groups["body"].Value, "public\s+[\w<>.\[\]]+\s+(\w+)\s*(?:=|;)") |
        ForEach-Object { $_.Groups[1].Value } | Where-Object { $_ -ne "stats" } | Sort-Object -Unique
}

foreach ($cls in @("VrcBsAvatarManifest", "VrcBsHumanoidBoneMap", "VrcBsVisemeMap", "VrcBsCurveKey", "VrcBsPhysBoneData", "VrcBsColliderData")) {
    $uFields = Get-ClassFields $unityManifest $cls
    $bFields = Get-ClassFields $bsManifest $cls
    $diff = Compare-Object $uFields $bFields
    if ($diff) {
        Write-Host "  MISMATCH in $cls :" -ForegroundColor Red
        $diff | ForEach-Object { Write-Host "    $($_.SideIndicator) $($_.InputObject)" -ForegroundColor Red }
        $failed = $true
    } else {
        Write-Host "  OK: $cls ($($uFields.Count) fields matched)" -ForegroundColor Green
    }
}

if ($failed) {
    Write-Host "`nVERIFICATION FAILED." -ForegroundColor Red
    exit 1
}

# 5. Run Automated Milestone Regression Tests
$testScript = Join-Path $PSScriptRoot "run-tests.ps1"
if (Test-Path $testScript) {
    & $testScript -BeatSaberDir $BeatSaberDir
    if ($LASTEXITCODE -ne 0) {
        Write-Host "`nTESTS FAILED." -ForegroundColor Red
        exit 1
    }
}

Write-Host "`nALL CHECKS PASSED!" -ForegroundColor Green
exit 0
