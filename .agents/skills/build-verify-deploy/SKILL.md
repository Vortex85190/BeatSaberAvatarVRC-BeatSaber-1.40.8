---
name: build-verify-deploy
description: >-
  Compile and verify both the Beat Saber 1.40.8 mod (VRC2BeatSaber.dll) and the
  Unity 2022.3.22f1 exporter plugin, validate embedded BSIPA/BSML resources and
  manifest sync, deploy safely to Beat Saber 1.40.8, and inspect live Beat Saber logs.
  Use after any code edit or when troubleshooting runtime issues in Beat Saber.
---

# Build, Verify & Deploy — VRC2BeatSaber

## 1. Full Verification (Always Run After Edits)
Run [verify-all.ps1](../../../scripts/verify-all.ps1):
```powershell
powershell -ExecutionPolicy Bypass -File "C:\Users\megab\VRC2BeatSaber\scripts\verify-all.ps1"
```
This verifies:
- `BeatSaberMod\VRC2BeatSaber\VRC2BeatSaber.csproj` compiles in `Release` against Beat Saber `1.40.8` with **0 errors**.
- `UnityPlugin\com.vrc2beatsaber.exporter` (`Runtime/*.cs` + `Editor/*.cs`) compiles against Unity `2022.3.22f1` Managed DLLs with **0 errors**.
- `VRC2BeatSaber.dll` embeds `VRC2BeatSaber.manifest.json`, `VRC2BeatSaber.UI.VrcAvatarTab.bsml`, and `VRC2BeatSaber.UI.VrcAvatarMainView.bsml`.
- Unity & Beat Saber `VrcBsAvatarManifest` JSON field names match 100%.

## 2. Deploy to Beat Saber 1.40.8
Run [deploy-mod.ps1](../../../scripts/deploy-mod.ps1):
```powershell
powershell -ExecutionPolicy Bypass -File "C:\Users\megab\VRC2BeatSaber\scripts\deploy-mod.ps1"
```
- If Beat Saber is **closed**: copies directly to `D:\steam\steamapps\common\Beat Saber\Plugins\VRC2BeatSaber.dll`.
- If Beat Saber is **running**: stages into `D:\steam\steamapps\common\Beat Saber\IPA\Pending\Plugins\VRC2BeatSaber.dll` for automatic BSIPA swap on restart.

## 3. Inspect Runtime Logs After User Testing
Run [inspect-bs-logs.ps1](../../../scripts/inspect-bs-logs.ps1):
```powershell
powershell -ExecutionPolicy Bypass -File "C:\Users\megab\VRC2BeatSaber\scripts\inspect-bs-logs.ps1"
```
Checks the newest Beat Saber 1.40.8 log for `VRC2BeatSaber` load status, PhysBone/LipSync/Clothing merge counts, `CustomAvatarsBridge` events, and any `BSML` / `Zenject` / `UnityEngine` exceptions.
