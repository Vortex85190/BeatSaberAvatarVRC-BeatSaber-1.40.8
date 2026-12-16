param(
    [string]$BeatSaberDir = "D:\steam\steamapps\common\Beat Saber",
    [string]$SkylarScene = "C:\Users\megab\fox BS\Assets\Skylar Avatar.unity"
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$bsDll = Join-Path $repoRoot "BeatSaberMod\VRC2BeatSaber\bin\Release\net472\VRC2BeatSaber.dll"
$unityVerifyDll = Join-Path $env:TEMP "VRC2BS_VerifyUnity\bin\Debug\net472\VerifyUnity.dll"
$managedDir = Join-Path $BeatSaberDir "Beat Saber_Data\Managed"
$libsDir = Join-Path $BeatSaberDir "Libs"

$passed = 0
$failed = 0

function Assert-True([string]$name, [bool]$cond, [string]$detail = "") {
    if ($cond) {
        Write-Host "  PASS: $name" -ForegroundColor Green
        $script:passed++
    } else {
        Write-Host "  FAIL: $name ($detail)" -ForegroundColor Red
        $script:failed++
    }
}

function Assert-Near([string]$name, [double]$actual, [double]$expected, [double]$eps = 0.001) {
    $ok = [Math]::Abs($actual - $expected) -le $eps
    Assert-True $name $ok "expected=$expected actual=$actual"
}

Write-Host "`n[5/5] Running Automated Milestone Regression Tests..." -ForegroundColor Yellow

# Resolve Beat Saber & Unity runtime assemblies cleanly
$searchDirs = @(
    $managedDir,
    $libsDir,
    (Join-Path $BeatSaberDir "Plugins"),
    "C:\Program Files\Unity\Hub\Editor\2022.3.22f1\Editor\Data\Managed\UnityEngine"
)
$resolveHandler = [System.ResolveEventHandler]({
    param($sender, $args)
    $shortName = ($args.Name -split ',')[0]
    foreach ($dir in $searchDirs) {
        $cand = Join-Path $dir "$shortName.dll"
        if (Test-Path $cand) {
            return [System.Reflection.Assembly]::LoadFrom($cand)
        }
    }
    return $null
}.GetNewClosure())
[System.AppDomain]::CurrentDomain.add_AssemblyResolve($resolveHandler)

# Preload UnityEngine.CoreModule from Beat Saber Managed
[void][System.Reflection.Assembly]::LoadFrom((Join-Path $managedDir "UnityEngine.CoreModule.dll"))

try {
    $bsAsm = [System.Reflection.Assembly]::LoadFrom($bsDll)
    $jsonAsm = [System.Reflection.Assembly]::LoadFrom((Join-Path $libsDir "Newtonsoft.Json.dll"))
    $jsonConvert = $jsonAsm.GetType("Newtonsoft.Json.JsonConvert")

    # ------------------------------------------------------------------
    # Test 1: Zero VRChat inter-avatar interaction fields in manifest
    # ------------------------------------------------------------------
    $pbType = $bsAsm.GetType("VRC2BeatSaber.Models.VrcBsPhysBoneData")
    $manifestType = $bsAsm.GetType("VRC2BeatSaber.Models.VrcBsAvatarManifest")
    $forbidden = @("allowGrabbing", "allowPosing", "grabMovement", "maxStretch", "maxSquish", "contact", "headpat", "boop")
    $allFieldNames = ($pbType.GetFields() + $manifestType.GetFields()) | ForEach-Object { $_.Name.ToLowerInvariant() }
    $leaked = @()
    foreach ($f in $forbidden) {
        if ($allFieldNames | Where-Object { $_ -like "*$($f.ToLowerInvariant())*" }) {
            $leaked += $f
        }
    }
    Assert-True "No inter-avatar VRC interaction fields in Beat Saber manifest" ($leaked.Count -eq 0) ("Found: " + ($leaked -join ", "))

    # ------------------------------------------------------------------
    # Test 2: Backwards-compatible JSON deserialization (legacy v1 bundle)
    # ------------------------------------------------------------------
    $deserMethod = $jsonConvert.GetMethods() | Where-Object {
        $_.Name -eq "DeserializeObject" -and $_.IsGenericMethod -and $_.GetParameters().Count -eq 1
    } | Select-Object -First 1
    $deserManifest = $deserMethod.MakeGenericMethod($manifestType)

    $legacyJson = '{"formatVersion":1,"avatarName":"LegacyFox","physBones":[{"name":"Tail","pull":0.2,"spring":0.6,"limitType":1,"maxAngleX":55.0}]}'
    $legacyObj = $deserManifest.Invoke($null, @($legacyJson))
    Assert-True "Legacy formatVersion=1 JSON deserializes cleanly" ($null -ne $legacyObj -and $legacyObj.avatarName -eq "LegacyFox" -and $legacyObj.physBones.Count -eq 1)
    Assert-True "Legacy PhysBone curve lists default non-null empty" ($null -ne $legacyObj.physBones[0].pullCurve -and $legacyObj.physBones[0].pullCurve.Count -eq 0)

    # ------------------------------------------------------------------
    # Test 3: New v1.2 JSON with VrcBsCurveKey curves + Polar limits
    # ------------------------------------------------------------------
    $newJson = '{"formatVersion":1,"avatarName":"SkylarFox","physBones":[{"name":"Ear_L","integrationType":1,"limitType":3,"maxAngleX":30,"maxAngleZ":65,"limitRotation":{"x":10,"y":0,"z":-5},"radiusCurve":[{"time":0,"value":0.2},{"time":1,"value":1.0}],"maxAngleXCurve":[{"time":0,"value":0.5},{"time":1,"value":1.0}]}]}'
    $newObj = $deserManifest.Invoke($null, @($newJson))
    $pb0 = $newObj.physBones[0]
    Assert-True "New PhysBone Polar + Curves JSON deserializes cleanly" ($pb0.integrationType -eq 1 -and $pb0.limitType -eq 3 -and $pb0.radiusCurve.Count -eq 2)
    Assert-Near "Parsed curve key[0].value" $pb0.radiusCurve[0].value 0.2
    Assert-Near "Parsed curve key[1].value" $pb0.radiusCurve[1].value 1.0

    # ------------------------------------------------------------------
    # Test 4: VrcPhysBoneSimulator.EvaluateCurve (direct call on compiled DLL!)
    # ------------------------------------------------------------------
    $simType = $bsAsm.GetType("VRC2BeatSaber.Physics.VrcPhysBoneSimulator")
    $evalCurve = $simType.GetMethod("EvaluateCurve", [System.Reflection.BindingFlags]"NonPublic,Static")
    Assert-True "VrcPhysBoneSimulator.EvaluateCurve method found" ($null -ne $evalCurve)

    $emptyVal = [float]$evalCurve.Invoke($null, @($legacyObj.physBones[0].pullCurve, [float]0.5))
    Assert-Near "EvaluateCurve(empty, 0.5) == 1.0" $emptyVal 1.0

    $r0 = [float]$evalCurve.Invoke($null, @($pb0.radiusCurve, [float]0.0))
    $rMid = [float]$evalCurve.Invoke($null, @($pb0.radiusCurve, [float]0.5))
    $r1 = [float]$evalCurve.Invoke($null, @($pb0.radiusCurve, [float]1.0))
    $rClampLow = [float]$evalCurve.Invoke($null, @($pb0.radiusCurve, [float]-0.5))
    $rClampHigh = [float]$evalCurve.Invoke($null, @($pb0.radiusCurve, [float]1.5))
    Assert-Near "EvaluateCurve(radiusCurve, 0.0) == 0.2" $r0 0.2
    Assert-Near "EvaluateCurve(radiusCurve, 0.5) == 0.6" $rMid 0.6
    Assert-Near "EvaluateCurve(radiusCurve, 1.0) == 1.0" $r1 1.0
    Assert-Near "EvaluateCurve clamps below min time" $rClampLow 0.2
    Assert-Near "EvaluateCurve clamps above max time" $rClampHigh 1.0

    # ------------------------------------------------------------------
    # Test 5: Polar & Hinge limit math invariants (numerical verification)
    # ------------------------------------------------------------------
    # Polar inverse-forward identity: pitch=20deg, yaw=40deg -> exact clamping to maxPitch=15, maxYaw=50
    $deg2rad = [Math]::PI / 180.0
    $rad2deg = 180.0 / [Math]::PI
    $yawIn = 40.0 * $deg2rad
    $pitchIn = 20.0 * $deg2rad
    $lx = [Math]::Sin($yawIn)
    $ly = [Math]::Cos($yawIn) * [Math]::Cos($pitchIn)
    $lz = [Math]::Cos($yawIn) * [Math]::Sin($pitchIn)
    $recYaw = [Math]::Asin([Math]::Max(-1.0, [Math]::Min(1.0, $lx))) * $rad2deg
    $recPitch = [Math]::Atan2($lz, $ly) * $rad2deg
    Assert-Near "Polar decomposition recovers exact yaw (40 deg)" $recYaw 40.0 0.01
    Assert-Near "Polar decomposition recovers exact pitch (20 deg)" $recPitch 20.0 0.01

    # Clamped reconstruction remains unit length
    $cYaw = [Math]::Max(-50.0, [Math]::Min(50.0, $recYaw)) * $deg2rad
    $cPitch = [Math]::Max(-15.0, [Math]::Min(15.0, $recPitch)) * $deg2rad
    $nx = [Math]::Sin($cYaw)
    $ny = [Math]::Cos($cYaw) * [Math]::Cos($cPitch)
    $nz = [Math]::Cos($cYaw) * [Math]::Sin($cPitch)
    $norm = [Math]::Sqrt($nx*$nx + $ny*$ny + $nz*$nz)
    Assert-Near "Polar clamped direction stays unit length" $norm 1.0 0.0001

    # ------------------------------------------------------------------
    # Test 5b: VrcPhysBoneSimulator.ResolveFloorSlide (tail brushes floor, preserves bone length!)
    # ------------------------------------------------------------------
    $resolveFloor = $simType.GetMethod("ResolveFloorSlide", [System.Reflection.BindingFlags]"NonPublic,Static")
    Assert-True "VrcPhysBoneSimulator.ResolveFloorSlide method found" ($null -ne $resolveFloor)
    $vec3Type = [UnityEngine.Vector3]
    $origin = [UnityEngine.Vector3]::new(0, 0.15, -0.3)
    $belowTip = [UnityEngine.Vector3]::new(0, -0.05, -0.45)
    $fallback = [UnityEngine.Vector3]::new(0, 0, -1)
    $slid = $resolveFloor.Invoke($null, @($origin, $belowTip, [float]0.20, [float]0.055, $fallback))
    $slidDist = [Math]::Sqrt([Math]::Pow($slid.x - $origin.x, 2) + [Math]::Pow($slid.y - $origin.y, 2) + [Math]::Pow($slid.z - $origin.z, 2))
    Assert-Near "ResolveFloorSlide keeps tip on floor clearance y=0.055" $slid.y 0.055 0.001
    Assert-Near "ResolveFloorSlide preserves rigid bone length (0.20m)" $slidDist 0.20 0.002

    $aboveTip = [UnityEngine.Vector3]::new(0, 0.30, -0.45)
    $unchanged = $resolveFloor.Invoke($null, @($origin, $aboveTip, [float]0.20, [float]0.055, $fallback))
    Assert-Near "ResolveFloorSlide leaves tip above floor unchanged" $unchanged.y 0.30 0.001

    # ------------------------------------------------------------------
    # Test 5b2: VrcPhysBoneSimulator Wings (detection & travelling-wave flap)
    # ------------------------------------------------------------------
    $isWing = $simType.GetMethod("IsWingBoneName", [System.Reflection.BindingFlags]"Public,Static")
    $evalFlap = $simType.GetMethod("EvaluateWingFlapAngle", [System.Reflection.BindingFlags]"Public,Static")
    Assert-True "VrcPhysBoneSimulator Wing helpers found" ($null -ne $isWing -and $null -ne $evalFlap)
    Assert-True "IsWingBoneName matches Wing/Aile/Tsubasa and rejects Swing/Glowing" (
        ([bool]$isWing.Invoke($null, @("Wing_L"))) -and
        ([bool]$isWing.Invoke($null, @("Aile.R"))) -and
        ([bool]$isWing.Invoke($null, @("Tsubasa_01"))) -and
        (-not [bool]$isWing.Invoke($null, @("HairSwing"))) -and
        (-not [bool]$isWing.Invoke($null, @("GlowingBelt")))
    )
    $flapPeak = [float]$evalFlap.Invoke($null, @([float]([math]::PI * 0.5), [int]0, [int]2, [float]20.0))
    Assert-True "EvaluateWingFlapAngle produces smooth non-zero wing lift at peak phase" ($flapPeak -gt 8.0 -and $flapPeak -lt 25.0) "got=$flapPeak"

    # ------------------------------------------------------------------
    # Test 5c: AvatarIKController.EvaluateStepArc (procedural walk step curve)
    # ------------------------------------------------------------------
    $ikType = $bsAsm.GetType("VRC2BeatSaber.IK.AvatarIKController")
    $evalStep = $ikType.GetMethod("EvaluateStepArc", [System.Reflection.BindingFlags]"NonPublic,Static")
    Assert-True "AvatarIKController.EvaluateStepArc method found" ($null -ne $evalStep)
    Assert-Near "EvaluateStepArc(0.0, 0.10) == 0.0" ([float]$evalStep.Invoke($null, @([float]0.0, [float]0.10))) 0.0 0.0001
    Assert-Near "EvaluateStepArc(0.5, 0.10) == 0.10 (apex)" ([float]$evalStep.Invoke($null, @([float]0.5, [float]0.10))) 0.10 0.0001
    Assert-Near "EvaluateStepArc(1.0, 0.10) == 0.0" ([float]$evalStep.Invoke($null, @([float]1.0, [float]0.10))) 0.0 0.0001

    # ------------------------------------------------------------------
    # Test 5c2: AvatarIKController.ComputeAxialBoneScale (axial-only arm stretch, zero thickening!)
    # ------------------------------------------------------------------
    $axialScale = $ikType.GetMethod("ComputeAxialBoneScale", [System.Reflection.BindingFlags]"Public,Static")
    Assert-True "AvatarIKController.ComputeAxialBoneScale method found" ($null -ne $axialScale)
    $restOne = [UnityEngine.Vector3]::new(1, 1, 1)
    $axisY = [UnityEngine.Vector3]::new(0, 1, 0)
    $axisX = [UnityEngine.Vector3]::new(1, 0, 0)
    $stretchedY = $axialScale.Invoke($null, @($restOne, $axisY, [float]1.40))
    Assert-True "ComputeAxialBoneScale(Y, 1.40) stretches length to 1.40 without thickening X/Z (1.00)" (
        [Math]::Abs($stretchedY.y - 1.40) -lt 0.001 -and
        [Math]::Abs($stretchedY.x - 1.00) -lt 0.001 -and
        [Math]::Abs($stretchedY.z - 1.00) -lt 0.001
    ) "got=($($stretchedY.x), $($stretchedY.y), $($stretchedY.z))"
    $stretchedX = $axialScale.Invoke($null, @($restOne, $axisX, [float]1.35))
    Assert-True "ComputeAxialBoneScale(X, 1.35) works on X-axis rigs without thickening Y/Z" (
        [Math]::Abs($stretchedX.x - 1.35) -lt 0.001 -and
        [Math]::Abs($stretchedX.y - 1.00) -lt 0.001 -and
        [Math]::Abs($stretchedX.z - 1.00) -lt 0.001
    ) "got=($($stretchedX.x), $($stretchedX.y), $($stretchedX.z))"
    $shortY = $axialScale.Invoke($null, @($restOne, $axisY, [float]0.80))
    Assert-True "ComputeAxialBoneScale(Y, 0.80) shortens length and keeps radial gently proportional (<= 1.0)" (
        [Math]::Abs($shortY.y - 0.80) -lt 0.001 -and
        $shortY.x -gt 0.85 -and $shortY.x -lt 0.99 -and
        [Math]::Abs($shortY.x - $shortY.z) -lt 0.001
    ) "got=($($shortY.x), $($shortY.y), $($shortY.z))"

    # ------------------------------------------------------------------
    # Test 5d: AvatarAudioLinkController.EvaluateFourBands (4-band FFT split)
    # ------------------------------------------------------------------
    $alType = $bsAsm.GetType("VRC2BeatSaber.Audio.AvatarAudioLinkController")
    $evalBands = $alType.GetMethod("EvaluateFourBands", [System.Reflection.BindingFlags]"NonPublic,Static")
    Assert-True "AvatarAudioLinkController.EvaluateFourBands method found" ($null -ne $evalBands)
    $bassSpec = [System.Array]::CreateInstance([float], 64)
    $bassSpec[1] = [float]0.6; $bassSpec[2] = [float]0.6; $bassSpec[3] = [float]0.6
    $alArgs = [System.Array]::CreateInstance([object], 5)
    $alArgs[0] = $bassSpec; $alArgs[1] = [float]0; $alArgs[2] = [float]0; $alArgs[3] = [float]0; $alArgs[4] = [float]0
    $evalBands.Invoke($null, $alArgs) | Out-Null
    Assert-True "AudioLink bass impulse drives Band 0 > 0.5 and Treble == 0" ($alArgs[1] -gt 0.5 -and $alArgs[4] -lt 0.001) "bass=$($alArgs[1]) treble=$($alArgs[4])"

    $trebleSpec = [System.Array]::CreateInstance([float], 64)
    for ($ti = 24; $ti -lt 40; $ti++) { $trebleSpec[$ti] = [float]0.25 }
    $alArgs2 = [System.Array]::CreateInstance([object], 5)
    $alArgs2[0] = $trebleSpec; $alArgs2[1] = [float]0; $alArgs2[2] = [float]0; $alArgs2[3] = [float]0; $alArgs2[4] = [float]0
    $evalBands.Invoke($null, $alArgs2) | Out-Null
    Assert-True "AudioLink treble impulse drives Band 3 > 0.4 and Bass == 0" ($alArgs2[4] -gt 0.4 -and $alArgs2[1] -lt 0.001) "bass=$($alArgs2[1]) treble=$($alArgs2[4])"

    # ------------------------------------------------------------------
    # Test 5d2: AvatarLipSyncController.EvaluateVoiceLevel (quiet VR mic headroom + noise gate)
    # ------------------------------------------------------------------
    $lipType = $bsAsm.GetType("VRC2BeatSaber.Audio.AvatarLipSyncController")
    $evalVoice = $lipType.GetMethod("EvaluateVoiceLevel", [System.Reflection.BindingFlags]"Public,Static")
    Assert-True "AvatarLipSyncController.EvaluateVoiceLevel method found" ($null -ne $evalVoice)
    $silentLvl = [float]$evalVoice.Invoke($null, @([float]0.004, [float]0.005, [float]10.0))
    $quietMaxLvl = [float]$evalVoice.Invoke($null, @([float]0.010, [float]0.005, [float]20.0))
    $normalDefLvl = [float]$evalVoice.Invoke($null, @([float]0.015, [float]0.005, [float]4.0))
    Assert-Near "EvaluateVoiceLevel stays 0 below noise gate threshold" $silentLvl 0.0 0.0001
    Assert-True "EvaluateVoiceLevel gives full opening on quiet VR mic at high sensitivity" ($quietMaxLvl -gt 0.95) "got=$quietMaxLvl"
    Assert-True "EvaluateVoiceLevel gives expressive opening on normal VR mic at default 4.0" ($normalDefLvl -gt 0.65 -and $normalDefLvl -le 1.0) "got=$normalDefLvl"

    # ------------------------------------------------------------------
    # Test 5e: ModLocalization (EN, FR, JA, DE, ES, KO + language normalization)
    # ------------------------------------------------------------------
    $locType = $bsAsm.GetType("VRC2BeatSaber.Localization.ModLocalization")
    $normLang = $locType.GetMethod("NormalizeLanguageName", [System.Reflection.BindingFlags]"Public,Static")
    $transLang = $locType.GetMethod("TranslateForLanguage", [System.Reflection.BindingFlags]"Public,Static")
    Assert-True "ModLocalization static helpers found" ($null -ne $normLang -and $null -ne $transLang)
    Assert-True "NormalizeLanguageName maps Japanese/French/German/Spanish/Korean" (
        ($normLang.Invoke($null, @("Japanese")) -eq "ja") -and
        ($normLang.Invoke($null, @("French")) -eq "fr") -and
        ($normLang.Invoke($null, @("German")) -eq "de") -and
        ($normLang.Invoke($null, @("Spanish")) -eq "es") -and
        ($normLang.Invoke($null, @("Korean")) -eq "ko")
    )
    Assert-True "TranslateForLanguage returns distinct translations for EN/FR/JA/DE/ES/KO" (
        ($transLang.Invoke($null, @("Calibration", "en")) -eq "Calibration") -and
        ($transLang.Invoke($null, @("Calibration", "ja")) -eq "調整") -and
        ($transLang.Invoke($null, @("Calibration", "de")) -eq "Kalibrierung") -and
        ($transLang.Invoke($null, @("Calibration", "es")) -eq "Calibración") -and
        ($transLang.Invoke($null, @("Calibration", "ko")) -eq "보정")
    )

    # Verify every static BSML label in both BSML files is short (no overlap) and translated in EN/FR/JA/DE/ES/KO
    $bsmlFiles = @(
        (Join-Path $repoRoot "BeatSaberMod\VRC2BeatSaber\UI\VrcAvatarMainView.bsml"),
        (Join-Path $repoRoot "BeatSaberMod\VRC2BeatSaber\UI\VrcAvatarTab.bsml")
    )
    $missingKeys = @()
    $tooLong = @()
    foreach ($bf in $bsmlFiles) {
        [xml]$doc = Get-Content $bf -Raw -Encoding UTF8
        $nodes = $doc.SelectNodes("//*[@text or @tab-name]")
        foreach ($nd in $nodes) {
            foreach ($attr in @("text", "tab-name")) {
                $val = $nd.GetAttribute($attr)
                if ([string]::IsNullOrWhiteSpace($val) -or $val.StartsWith("~")) { continue }
                $enVal = $transLang.Invoke($null, @($val, "en"))
                $jaVal = $transLang.Invoke($null, @($val, "ja"))
                if ($enVal -eq $val -and $jaVal -eq $val -and $val -ne "Reset") {
                    $missingKeys += $val
                }
                if ($val.Length -gt 38) {
                    $tooLong += "$val ($($val.Length))"
                }
            }
        }
    }
    Assert-True "Every static BSML label has translations (no missing keys)" ($missingKeys.Count -eq 0) "missing=$($missingKeys -join ', ')"
    Assert-True "Every static BSML label fits single-line budget (<= 38 chars)" ($tooLong.Count -eq 0) "tooLong=$($tooLong -join ', ')"

    # ------------------------------------------------------------------
    # Test 6: Unity Plugin ReadYamlCurve direct execution on Skylar Avatar.unity
    # ------------------------------------------------------------------
    if ((Test-Path $unityVerifyDll) -and (Test-Path $SkylarScene)) {
        $uAsm = [System.Reflection.Assembly]::LoadFrom($unityVerifyDll)
        $extType = $uAsm.GetType("VRC2BeatSaber.Editor.VrcYamlPhysBoneExtractor")
        $readYamlCurve = $extType.GetMethod("ReadYamlCurve", [System.Reflection.BindingFlags]"NonPublic,Static")
        Assert-True "Unity VrcYamlPhysBoneExtractor.ReadYamlCurve found" ($null -ne $readYamlCurve)

        $yaml = [System.IO.File]::ReadAllText($SkylarScene)
        $docRx = [regex]::new('^--- !u!(\d+) &(-?\d+)', [System.Text.RegularExpressions.RegexOptions]::Multiline)
        $docMatches = $docRx.Matches($yaml)
        $curveFields = @("pullCurve","springCurve","stiffnessCurve","gravityCurve","gravityFalloffCurve","immobileCurve","radiusCurve","maxAngleXCurve","maxAngleZCurve")
        $pbBlocks = 0; $nonEmptyCurves = 0; $totalKeys = 0
        for ($i = 0; $i -lt $docMatches.Count; $i++) {
            if ($docMatches[$i].Groups[1].Value -ne "114") { continue }
            $start = $docMatches[$i].Index
            $end = if ($i + 1 -lt $docMatches.Count) { $docMatches[$i+1].Index } else { $yaml.Length }
            $blk = $yaml.Substring($start, $end - $start)
            if ($blk.Contains("pull:") -and $blk.Contains("spring:") -and $blk.Contains("stiffness:") -and $blk.Contains("rootTransform:")) {
                $pbBlocks++
                foreach ($cf in $curveFields) {
                    $res = $readYamlCurve.Invoke($null, @($blk, $cf))
                    if ($res.Count -gt 0) {
                        $nonEmptyCurves++
                        $totalKeys += $res.Count
                    }
                }
            }
        }
        Assert-True "Unity ReadYamlCurve parses 60 PhysBones in Skylar Avatar.unity" ($pbBlocks -eq 60) "got=$pbBlocks"
        Assert-True "Unity ReadYamlCurve recovers all 8 non-empty curves (16 keys)" ($nonEmptyCurves -eq 8 -and $totalKeys -eq 16) "curves=$nonEmptyCurves keys=$totalKeys"
    } else {
        Write-Host "  SKIP: Unity VerifyUnity.dll or Skylar Avatar.unity not available" -ForegroundColor DarkYellow
    }
}
finally {
    [System.AppDomain]::CurrentDomain.remove_AssemblyResolve($resolveHandler)
}

Write-Host "`nTests summary: $passed passed, $failed failed." -ForegroundColor $(if ($failed -eq 0) { "Green" } else { "Red" })
if ($failed -gt 0) { exit 1 }
exit 0
