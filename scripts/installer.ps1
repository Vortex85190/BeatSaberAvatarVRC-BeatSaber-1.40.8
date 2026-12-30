param(
    [ValidateSet("", "1.40.8", "1.47.0")]
    [string]$GameVersion = "",
    [string]$BeatSaberDir = "",
    [string]$UnityProjectDir = "",
    [switch]$NonInteractive
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$packRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcUnityPkg = Join-Path $packRoot "Unity\com.vrc2beatsaber.exporter"

function Clean-PathInput([string]$raw) {
    if ([string]::IsNullOrWhiteSpace($raw)) { return "" }
    $p = $raw.Trim().Trim('"').Trim("'")
    return $p.TrimEnd('\', '/')
}

function Get-ModDllForVersion([string]$ver) {
    $candidates = @(
        (Join-Path $packRoot "BeatSaber\$ver\Plugins\VRC2BeatSaber.dll"),
        (Join-Path $packRoot "BeatSaber\Plugins\VRC2BeatSaber.dll")
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) { return $c }
    }
    return ""
}

function Find-BeatSaberInstallations([string]$preferredVersion) {
    $found = New-Object System.Collections.Generic.List[string]
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

    $addIfValid = {
        param([string]$dir)
        if ([string]::IsNullOrWhiteSpace($dir)) { return }
        $clean = $dir.TrimEnd('\', '/')
        if ((Test-Path (Join-Path $clean "Beat Saber.exe")) -and $seen.Add($clean)) {
            $found.Add($clean)
        }
    }

    # 1. BSManager instances (check common BSManager config & drive roots)
    $bsmDirs = @()
    $bsmConfig = Join-Path $env:APPDATA "BSManager\config.json"
    if (Test-Path $bsmConfig) {
        try {
            $cfg = Get-Content $bsmConfig -Raw | ConvertFrom-Json
            if ($cfg.PSObject.Properties["installation-folder"] -and $cfg."installation-folder") {
                $bsmDirs += $cfg."installation-folder"
            }
        } catch {}
    }
    foreach ($drive in @("C:", "D:", "E:", "F:")) {
        $bsmDirs += "$drive\BSManager\BSInstances"
        $bsmDirs += "$drive\Games\BSManager\BSInstances"
    }
    foreach ($bRoot in ($bsmDirs | Select-Object -Unique)) {
        if (Test-Path $bRoot) {
            Get-ChildItem -Path $bRoot -Directory -ErrorAction SilentlyContinue | ForEach-Object {
                & $addIfValid $_.FullName
            }
        }
    }

    # 2. Standard Steam & SteamLibrary paths
    $steamRoots = @(
        "C:\Program Files (x86)\Steam",
        "C:\Program Files\Steam",
        "D:\Steam",
        "D:\steam",
        "D:\SteamLibrary",
        "E:\SteamLibrary",
        "F:\SteamLibrary"
    )
    $vdfPath = "C:\Program Files (x86)\Steam\steamapps\libraryfolders.vdf"
    if (Test-Path $vdfPath) {
        try {
            $vdf = Get-Content $vdfPath -Raw
            foreach ($m in [regex]::Matches($vdf, '"path"\s+"([^"]+)"')) {
                $steamRoots += $m.Groups[1].Value.Replace('\\', '\')
            }
        } catch {}
    }
    foreach ($sr in ($steamRoots | Select-Object -Unique)) {
        & $addIfValid (Join-Path $sr "steamapps\common\Beat Saber")
    }

    # Prioritize installations whose folder name contains the chosen version
    $sorted = $found | Sort-Object -Property @{
        Expression = {
            if (-not [string]::IsNullOrEmpty($preferredVersion) -and $_ -like "*$preferredVersion*") { 0 } else { 1 }
        }
    }, @{ Expression = { $_ } }

    return @($sorted)
}

function Find-UnityProjects {
    $results = New-Object System.Collections.Generic.List[PSObject]
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)

    $addProject = {
        param([string]$dir, [string]$source)
        if ([string]::IsNullOrWhiteSpace($dir)) { return }
        $clean = $dir.TrimEnd('\', '/')
        if (-not (Test-Path (Join-Path $clean "Assets")) -or -not (Test-Path (Join-Path $clean "Packages"))) {
            return
        }
        if (-not $seen.Add($clean)) { return }

        $isVrc = (Test-Path (Join-Path $clean "Packages\com.vrchat.avatars")) -or
                 (Test-Path (Join-Path $clean "Assets\VRCSDK")) -or
                 (Test-Path (Join-Path $clean "Packages\vpm-manifest.json"))
        $results.Add([PSCustomObject]@{
            Path     = $clean
            Name     = (Split-Path -Leaf $clean)
            IsVRChat = $isVrc
            Source   = $source
        })
    }

    # 1. VRChat Creator Companion (VCC) userProjects
    $vccSettings = Join-Path $env:LOCALAPPDATA "VRChatCreatorCompanion\settings.json"
    if (Test-Path $vccSettings) {
        try {
            $vcc = Get-Content $vccSettings -Raw | ConvertFrom-Json
            if ($vcc.userProjects) {
                foreach ($p in $vcc.userProjects) {
                    $pPath = if ($p -is [string]) { $p } else { $p.path }
                    & $addProject $pPath "VCC"
                }
            }
        } catch {}
    }

    # 2. Unity Hub projects-v1.json
    $hubJson = Join-Path $env:APPDATA "UnityHub\projects-v1.json"
    if (Test-Path $hubJson) {
        try {
            $hub = Get-Content $hubJson -Raw | ConvertFrom-Json
            if ($hub.data) {
                foreach ($prop in $hub.data.PSObject.Properties) {
                    $pPath = if ($prop.Value.path) { $prop.Value.path } else { $prop.Name }
                    & $addProject $pPath "Unity Hub"
                }
            }
        } catch {}
    }

    # 3. Unity Editor Windows Registry recent projects
    $regPath = "HKCU:\Software\Unity Technologies\Unity Editor 5.x"
    if (Test-Path $regPath) {
        try {
            $regItem = Get-ItemProperty $regPath
            foreach ($prop in $regItem.PSObject.Properties) {
                if ($prop.Name -like "RecentlyUsedProjectPaths-*") {
                    $rawVal = $prop.Value
                    if ($rawVal -is [byte[]]) {
                        $decoded = [System.Text.Encoding]::UTF8.GetString($rawVal).TrimEnd([char]0)
                        & $addProject $decoded "Registre Unity"
                    } elseif ($rawVal -is [string]) {
                        & $addProject $rawVal "Registre Unity"
                    }
                }
            }
        } catch {}
    }

    # Sort VRChat projects first
    return @($results | Sort-Object -Property @{ Expression = { if ($_.IsVRChat) { 0 } else { 1 } } }, Name)
}

function Prompt-BeatSaberVersion {
    Write-Host ""
    Write-Host "------------------------------------------------------------" -ForegroundColor DarkCyan
    Write-Host " ÉTAPE 1/3 — Choisis ta version de Beat Saber" -ForegroundColor Cyan
    Write-Host "------------------------------------------------------------" -ForegroundColor DarkCyan
    Write-Host "  [1] Beat Saber 1.40.8  (Unity 2022 / Standard)" -ForegroundColor White
    Write-Host "  [2] Beat Saber 1.47.0  (Unity 6 / URP)" -ForegroundColor White
    Write-Host "  [3] Passer l'installation du mod Beat Saber" -ForegroundColor DarkGray
    Write-Host ""
    while ($true) {
        $choice = (Read-Host "Ton choix (1, 2 ou 3)").Trim()
        switch ($choice) {
            "1" { return "1.40.8" }
            "2" { return "1.47.0" }
            "3" { return "" }
            "1.40.8" { return "1.40.8" }
            "1.47.0" { return "1.47.0" }
            default { Write-Host "  Choix invalide, tape 1, 2 ou 3." -ForegroundColor Yellow }
        }
    }
}

function Prompt-BeatSaberFolder([string]$ver, [string[]]$detectedPaths) {
    Write-Host ""
    Write-Host "------------------------------------------------------------" -ForegroundColor DarkCyan
    Write-Host " ÉTAPE 2/3 — Dossier du jeu Beat Saber ($ver)" -ForegroundColor Cyan
    Write-Host " Exemple : D:\Steam\steamapps\common\Beat Saber (ou instance BSManager)" -ForegroundColor Gray

    if ($detectedPaths.Count -eq 1) {
        Write-Host " Dossier détecté automatiquement : $($detectedPaths[0])" -ForegroundColor DarkGreen
        Write-Host " [Entrée = utiliser ce dossier | colle un autre chemin | 'passer']" -ForegroundColor DarkGray
    } elseif ($detectedPaths.Count -gt 1) {
        Write-Host " Dossiers Beat Saber détectés :" -ForegroundColor DarkGreen
        for ($i = 0; $i -lt $detectedPaths.Count; $i++) {
            Write-Host "   [$($i + 1)] $($detectedPaths[$i])" -ForegroundColor White
        }
        Write-Host " [Entre un numéro, colle un chemin (glisser-déposer), ou 'passer']" -ForegroundColor DarkGray
    } else {
        Write-Host " [Colle ou glisse-dépose le dossier du jeu ici | Entrée pour passer]" -ForegroundColor DarkGray
    }

    $ans = Clean-PathInput (Read-Host "Chemin du dossier Beat Saber")
    if ($ans.Equals("passer", [StringComparison]::OrdinalIgnoreCase) -or $ans.Equals("skip", [StringComparison]::OrdinalIgnoreCase)) {
        return ""
    }
    if ([string]::IsNullOrEmpty($ans)) {
        if ($detectedPaths.Count -ge 1) { return $detectedPaths[0] }
        return ""
    }
    if ($ans -match '^\d+$') {
        $idx = [int]$ans - 1
        if ($idx -ge 0 -and $idx -lt $detectedPaths.Count) {
            return $detectedPaths[$idx]
        }
    }
    return $ans
}

function Prompt-UnityProjects([PSObject[]]$detectedProjects) {
    Write-Host ""
    Write-Host "------------------------------------------------------------" -ForegroundColor DarkCyan
    Write-Host " ÉTAPE 3/3 — Plugin Exportateur Unity (VRC -> .vrcbs)" -ForegroundColor Cyan

    if ($detectedProjects.Count -eq 1) {
        $p = $detectedProjects[0]
        $tag = if ($p.IsVRChat) { " [VRChat]" } else { "" }
        Write-Host " Projet Unity détecté automatiquement$tag ($($p.Source)) :" -ForegroundColor DarkGreen
        Write-Host "   $($p.Path)" -ForegroundColor White
        Write-Host " [Entrée = installer automatiquement ici | colle un autre chemin | 'passer']" -ForegroundColor DarkGray
        $ans = Clean-PathInput (Read-Host "Projet Unity")
        if ($ans.Equals("passer", [StringComparison]::OrdinalIgnoreCase) -or $ans.Equals("skip", [StringComparison]::OrdinalIgnoreCase)) {
            return @()
        }
        if ([string]::IsNullOrEmpty($ans)) { return @($p.Path) }
        return @($ans)
    }
    elseif ($detectedProjects.Count -gt 1) {
        Write-Host " Projets Unity détectés automatiquement :" -ForegroundColor DarkGreen
        for ($i = 0; $i -lt $detectedProjects.Count; $i++) {
            $p = $detectedProjects[$i]
            $tag = if ($p.IsVRChat) { " [VRChat]" } else { "" }
            Write-Host "   [$($i + 1)] $($p.Name)$tag  ($($p.Path))" -ForegroundColor White
        }
        Write-Host " [Entrée = #1 | numéro (ex: 2) | 'tous' | colle un chemin | 'passer']" -ForegroundColor DarkGray
        $ans = Clean-PathInput (Read-Host "Choix du projet Unity")
        if ($ans.Equals("passer", [StringComparison]::OrdinalIgnoreCase) -or $ans.Equals("skip", [StringComparison]::OrdinalIgnoreCase)) {
            return @()
        }
        if ([string]::IsNullOrEmpty($ans)) { return @($detectedProjects[0].Path) }
        if ($ans.Equals("tous", [StringComparison]::OrdinalIgnoreCase) -or $ans.Equals("all", [StringComparison]::OrdinalIgnoreCase)) {
            $vrcOnly = @($detectedProjects | Where-Object { $_.IsVRChat } | ForEach-Object { $_.Path })
            if ($vrcOnly.Count -gt 0) { return $vrcOnly }
            return @($detectedProjects | ForEach-Object { $_.Path })
        }
        if ($ans -match '^\d+$') {
            $idx = [int]$ans - 1
            if ($idx -ge 0 -and $idx -lt $detectedProjects.Count) {
                return @($detectedProjects[$idx].Path)
            }
        }
        return @($ans)
    }
    else {
        Write-Host " Aucun projet Unity détecté automatiquement." -ForegroundColor Yellow
        Write-Host " Glisse-dépose le dossier racine de ton projet Unity (contenant Assets et Packages)" -ForegroundColor Gray
        Write-Host " [Entrée pour ignorer cette étape]" -ForegroundColor DarkGray
        $ans = Clean-PathInput (Read-Host "Chemin du projet Unity")
        if ([string]::IsNullOrEmpty($ans) -or $ans.Equals("passer", [StringComparison]::OrdinalIgnoreCase)) {
            return @()
        }
        return @($ans)
    }
}

# =====================================================================
# MAIN
# =====================================================================
Clear-Host
Write-Host "============================================================" -ForegroundColor Cyan
Write-Host "        VRC2BeatSaber — Installateur Automatique (FR)       " -ForegroundColor Cyan
Write-Host "     Mod Beat Saber (1.40.8 & 1.47.0) + Plugin Unity        " -ForegroundColor Cyan
Write-Host "============================================================" -ForegroundColor Cyan

if (-not (Test-Path $srcUnityPkg)) {
    Write-Host "`nERREUR : Dossier Unity introuvable ($srcUnityPkg) !" -ForegroundColor Red
    Write-Host "Assure-toi d'avoir d'abord EXTRAIT tout le ZIP avant de lancer le script." -ForegroundColor Yellow
    exit 1
}

$installedSummary = @()

# 1. Version Beat Saber
if (-not $NonInteractive -and [string]::IsNullOrEmpty($GameVersion)) {
    $GameVersion = Prompt-BeatSaberVersion
}

# 2. Dossier Beat Saber + Installation du mod
if (-not [string]::IsNullOrEmpty($GameVersion)) {
    $srcBsDll = Get-ModDllForVersion $GameVersion
    if ([string]::IsNullOrEmpty($srcBsDll)) {
        Write-Host "  [ERREUR] DLL introuvable pour Beat Saber $GameVersion dans le pack !" -ForegroundColor Red
    } else {
        if (-not $NonInteractive -and [string]::IsNullOrEmpty($BeatSaberDir)) {
            $detectedBs = Find-BeatSaberInstallations $GameVersion
            $BeatSaberDir = Prompt-BeatSaberFolder $GameVersion $detectedBs
        } else {
            $BeatSaberDir = Clean-PathInput $BeatSaberDir
        }

        if (-not [string]::IsNullOrEmpty($BeatSaberDir)) {
            if (-not (Test-Path $BeatSaberDir)) {
                Write-Host "  [ERREUR] Le dossier n'existe pas : $BeatSaberDir" -ForegroundColor Red
            } else {
                $hasBsExe = Test-Path (Join-Path $BeatSaberDir "Beat Saber.exe")
                $proceedBs = $true
                if (-not $hasBsExe -and -not $NonInteractive) {
                    Write-Host "  [ATTENTION] 'Beat Saber.exe' introuvable dans : $BeatSaberDir" -ForegroundColor Yellow
                    $confirm = Read-Host "  Continuer quand même l'installation ici ? (O/N)"
                    if ($confirm -notmatch '^[oOyY]') { $proceedBs = $false }
                }

                if ($proceedBs) {
                    $pluginsDir = Join-Path $BeatSaberDir "Plugins"
                    $avatarsDir = Join-Path $BeatSaberDir "VrcAvatars"
                    New-Item -ItemType Directory -Force -Path $pluginsDir, $avatarsDir | Out-Null

                    $destDll = Join-Path $pluginsDir "VRC2BeatSaber.dll"
                    $bsRunning = $null -ne (Get-Process -Name "Beat Saber" -ErrorAction SilentlyContinue)

                    if ($bsRunning) {
                        $pendingDir = Join-Path $BeatSaberDir "IPA\Pending\Plugins"
                        New-Item -ItemType Directory -Force -Path $pendingDir | Out-Null
                        $pendingDll = Join-Path $pendingDir "VRC2BeatSaber.dll"
                        Copy-Item $srcBsDll $pendingDll -Force
                        Write-Host "  [OK] Beat Saber ($GameVersion) est ouvert -> DLL placée dans IPA\Pending\Plugins\." -ForegroundColor Green
                        $installedSummary += "Mod BS $GameVersion (Pending) : $pendingDll"
                    } else {
                        Copy-Item $srcBsDll $destDll -Force
                        Write-Host "  [OK] Mod Beat Saber $GameVersion installé : $destDll" -ForegroundColor Green
                        $installedSummary += "Mod BS $GameVersion : $destDll"
                    }

                    Write-Host "  [OK] Dossier avatars prêt : $avatarsDir" -ForegroundColor Green
                    $installedSummary += "Dossier Avatars : $avatarsDir"
                }
            }
        } else {
            Write-Host "  -> Installation Beat Saber ignorée." -ForegroundColor DarkGray
        }
    }
} else {
    Write-Host "  -> Étape Beat Saber ignorée." -ForegroundColor DarkGray
}

# 3. Plugin Unity (détection automatique)
$unityTargets = @()
if (-not $NonInteractive -and [string]::IsNullOrEmpty($UnityProjectDir)) {
    $detectedUnity = Find-UnityProjects
    $unityTargets = Prompt-UnityProjects $detectedUnity
} elseif (-not [string]::IsNullOrEmpty($UnityProjectDir)) {
    $unityTargets = @(Clean-PathInput $UnityProjectDir)
}

if ($unityTargets.Count -gt 0) {
    foreach ($uDir in $unityTargets) {
        if (-not (Test-Path $uDir)) {
            Write-Host "  [ERREUR] Dossier Unity introuvable : $uDir" -ForegroundColor Red
            continue
        }
        $hasAssets = Test-Path (Join-Path $uDir "Assets")
        $hasPackages = Test-Path (Join-Path $uDir "Packages")
        $proceedUnity = $true
        if ((-not $hasAssets -or -not $hasPackages) -and -not $NonInteractive) {
            Write-Host "  [ATTENTION] 'Assets' / 'Packages' introuvables dans : $uDir" -ForegroundColor Yellow
            $confirm = Read-Host "  Continuer quand même l'installation ici ? (O/N)"
            if ($confirm -notmatch '^[oOyY]') { $proceedUnity = $false }
        }

        if ($proceedUnity) {
            $packagesDir = Join-Path $uDir "Packages"
            New-Item -ItemType Directory -Force -Path $packagesDir | Out-Null
            $destPkg = Join-Path $packagesDir "com.vrc2beatsaber.exporter"
            if (Test-Path $destPkg) {
                Remove-Item $destPkg -Recurse -Force
            }
            Copy-Item $srcUnityPkg $destPkg -Recurse -Force
            Write-Host "  [OK] Plugin Unity installé : $destPkg" -ForegroundColor Green
            $installedSummary += "Plugin Unity : $destPkg"
        }
    }
} else {
    Write-Host "  -> Étape Unity ignorée." -ForegroundColor DarkGray
}

# =====================================================================
# RECAPITULATIF
# =====================================================================
Write-Host ""
Write-Host "============================================================" -ForegroundColor Green
if ($installedSummary.Count -gt 0) {
    Write-Host " INSTALLATION TERMINÉE AVEC SUCCÈS !" -ForegroundColor Green
    foreach ($line in $installedSummary) {
        Write-Host "  * $line" -ForegroundColor White
    }
    Write-Host ""
    Write-Host " Prochaines étapes :" -ForegroundColor Yellow
    Write-Host "  1) Dans Unity : Tools -> VRC to Beat Saber Optimizer -> Exporter (.vrcbs)" -ForegroundColor Gray
    Write-Host "  2) Exporte directement dans <Beat Saber>\VrcAvatars\" -ForegroundColor Gray
    Write-Host "  3) Lance Beat Saber -> Menu de gauche -> Mods -> VRC Avatar !" -ForegroundColor Gray
} else {
    Write-Host " Aucun fichier n'a été installé (toutes les étapes ont été ignorées)." -ForegroundColor Yellow
}
Write-Host "============================================================" -ForegroundColor Green
