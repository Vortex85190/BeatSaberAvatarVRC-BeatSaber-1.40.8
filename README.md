# BeatSaberAvatarVRC->BeatSaber 1.40.8

**Unity Exporter Plugin + Beat Saber 1.40.8 Mod** to bring VRChat-optimized avatars (furry & humanoid, full-body VRChat PhysBones, Poiyomi / lilToon / Standard shaders, AudioLink, and Mic LipSync) directly into **Beat Saber 1.40.8** — with high VR FPS and **zero Full-Body Tracking required**.

> Built specifically for solo Beat Saber gameplay: faithful VRChat physics, shaders, AudioLink, and 1st/3rd-person comfort, with inter-avatar VRChat interactions (grabbing, posing, contacts) stripped for maximum VR performance.

---

## Features

### Unity Exporter Plugin (`UnityPlugin/com.vrc2beatsaber.exporter`)
- **Non-destructive Unity 2022.3.22f1 UPM Package** — clones your avatar to a temporary folder and never mutates your original VRChat project.
- **VRChat PhysBones Recovery (Live + YAML)** — extracts `VRCPhysBone` chains (including all 9 `AnimationCurve`s, `Angle`/`Hinge`/`Polar` limits, `integrationType`, and `VRCPhysBoneCollider`s) even when the VRChat SDK is not installed (recovering *Missing Script* components directly from `.unity` scenes and nested `.prefab` files).
- **VRChat-to-Beat-Saber Shader Optimization** — converts Poiyomi Toon/Pro, lilToon, MToon, UTS2, and Standard materials to lightweight Single-Pass Instanced VR shaders (`VRCBS/BeatSaberToon` & `VRCBS/BeatSaberToonTransparent`) with HDR `half4` emission, Beat Saber bloom alpha, and AudioLink waves.
- **Smart Clothing Armature Rebinding & Constraint Baking** — binds duplicate outfit armatures safely to the main humanoid skeleton and bakes static `VRCParentConstraint` accessories.
- **Single-File `.vrcbs` Bundle Export** — packs the optimized prefab + `vrcbs_manifest.json` directly into Beat Saber's `VrcAvatars` folder.

### Beat Saber 1.40.8 Mod (`BeatSaberMod/VRC2BeatSaber`)
- **3-Point Procedural VR IK (No FBT)** — tracks Beat Saber's live `SaberManager` handles in gameplay & `MenuPlayerController` in menu, rig-agnostic saber hand grip & automatic 5-finger curl, `±55°` free head rotation, live dynamic arm reach stretch (so hands never detach from sabers), procedural walk animation, and natural FPFC A-pose.
- **Unified Timed T-Pose Calibration (4s)** — single-button height + arm-span + auto-floor calibration with individual left/right saber lost-tracking detection.
- **True Headless 1st-Person View + Camera2** — removes head/snout/ear/neck-seam triangles for VR HMD & 1st-person PC cameras while rendering the complete avatar (full head, ears, visor, LipSync) in Camera2 3rd-person & 3D Mirror, plus a `VisibleInVR` toggle.
- **Full-Body VRChat PhysBones Engine (0-GC)** — simulates all 9 `AnimationCurve`s, `Simplified`/`Advanced` integration, `Angle`/`Hinge`/`Polar` limits, colliders, tail floor-sliding collision, live in-game tail pitch/yaw offsets, and repeating procedural tail wag.
- **Map-Reactive AudioLink (No Hard Dependency)** — 0-GC 64-bin FFT 4-band Beat Saber music analyzer driving VRChat-style dark-to-HDR neon flashes, Beat Saber bloom halos, colored neon rim light, and a built-in **128 BPM Menu Demo Test** + live VU meter.
- **Live Quality Presets (`Basse` / `Moyenne` / `Haute` / `Ultra`)** — dynamically scales 3D mirror resolution/MSAA/Hz, `SkinQuality`, texture anisotropy/mip bias, and PhysBones cadence without reloading the avatar.
- **Dedicated 4-Tab BSML Menu + Isolated 3D Mirror + Rotating T-Pose Miniature Preview** — accessible from the Beat Saber **Mods** column, `GameplaySetup`, and `BSMLSettings`.
- **Microphone LipSync & Auto Eye Blink** — 30 Hz zero-stall mic sampling mapped to VRChat visemes (`vrc.v_*`) or jaw bone.
- **Bidirectional `CustomAvatars` Bridge** — automatically disables `CustomAvatar` when `VRC2BeatSaber` is active and vice versa (zero hard dependency).

---

## Dependencies & Compatibility

### Required Beat Saber 1.40.8 Dependencies
| Dependency | Version | Purpose |
|---|---|---|
| **Beat Saber** | `1.40.8` (Unity `2022.3.22f1`) | Target game runtime |
| **[BSIPA](https://github.com/bsmg/BeatSaber-IPA-Reloaded)** | `^4.3.0` | Mod loader, logging, and JSON config generation |
| **[SiraUtil](https://github.com/Auros/SiraUtil)** | `^3.1.0` | Zenject installers & Beat Saber runtime hooks |
| **[BeatSaberMarkupLanguage (BSML)](https://github.com/monkeymanboy/BeatSaberMarkupLanguage)** | `^1.11.0` | 4-tab mod menu, `GameplaySetup` tab, and `MenuButtons` |
| **Newtonsoft.Json** | Bundled with Beat Saber / BSIPA | `.vrcbs` manifest JSON serialization |

### Optional Beat Saber Mod Integrations *(zero hard dependency)*
| Mod | Integration |
|---|---|
| **[Camera2](https://github.com/kinsi55/BeatSaber_Camera2)** *(recommended)* | Renders full avatar (with head/visor/LipSync) in 3rd-person cameras while VR HMD stays headless |
| **[CustomAvatars](https://github.com/nicoco007/BeatSaberCustomAvatars)** | Bidirectional auto-disable/restore bridge via runtime reflection |
| **[AssetBundleLoadingTools](https://github.com/legoandmars/AssetBundleLoadingTools)** | Optional runtime fallback shader repair via reflection |

### Unity Exporter & Ecosystem Compatibility *(no SDK DLL required)*
| Tool / Ecosystem | Role |
|---|---|
| **Unity `2022.3.22f1`** *(recommended)* | Native AssetBundle compatibility with Beat Saber `1.40.8` & VRChat SDK3 |
| **.NET SDK / `.NET Framework 4.7.2` (`net472`)** | Building `VRC2BeatSaber.dll` |
| **VRChat SDK3 (`VRCPhysBone`, `VRCPhysBoneCollider`, `VRCParentConstraint`)** | Supported both live and via standalone YAML recovery without installing VRCSDK |
| **Poiyomi Toon/Pro, lilToon, MToon, UTS2, Standard** | Material & emission conversion to `VRCBS/BeatSaberToon` |
| **AudioLink (4-band reactivity concept)** | Inspired by VRChat's AudioLink 4-band architecture (Bass / LowMid / HighMid / Treble), implemented natively with zero hard dependency on `AudioLink.dll` |

---

## Installation

### 1. Unity Exporter Plugin (Unity 2022.3.22f1)
1. Open your avatar project in Unity `2022.3.22f1`.
2. Go to **`Window` → `Package Manager`**.
3. Click **`+`** (top-left) → **`Add package from disk...`**.
4. Select `UnityPlugin/com.vrc2beatsaber.exporter/package.json`.
5. Open **`Tools` → `VRC to Beat Saber Optimizer`**, drag your avatar root, click **Analyser**, review PhysBones & Shaders, and export your `.vrcbs` bundle to `<Beat Saber>\VrcAvatars\`.

### 2. Beat Saber 1.40.8 Mod
1. Install **BSIPA**, **SiraUtil**, and **BSML** in your Beat Saber **1.40.8** instance (e.g., via BSManager).
2. Copy `VRC2BeatSaber.dll` into `<Beat Saber>\Plugins\`.
3. Place exported `.vrcbs` files into `<Beat Saber>\VrcAvatars\`.
4. Launch Beat Saber and open **`VRC Avatar`** in the left **Mods** menu.

---

## Building & Verification

```powershell
# Build Beat Saber mod (Release)
dotnet build "BeatSaberMod\VRC2BeatSaber\VRC2BeatSaber.csproj" -c Release -p:BeatSaberDir="C:\Path\To\Beat Saber"

# Run full verification suite (mod build, BSML/manifest resources, Unity compile, JSON schema parity, 30 automated regression tests)
powershell -ExecutionPolicy Bypass -File ".\scripts\verify-all.ps1"

# Deploy DLL to Beat Saber 1.40.8
powershell -ExecutionPolicy Bypass -File ".\scripts\deploy-mod.ps1"
```

---

## Project Structure

- `BeatSaberMod/VRC2BeatSaber/` — Beat Saber 1.40.8 BSIPA/SiraUtil/BSML mod (`Avatar/`, `IK/`, `Physics/`, `Audio/`, `UI/`, `Integration/`, `Configuration/`, `Models/`).
- `UnityPlugin/com.vrc2beatsaber.exporter/` — Unity 2022.3 UPM exporter package (`Editor/`, `Runtime/`, `Shaders/`).
- `specs/` — Living Spec-Driven Development specifications (`CONSTITUTION.md`, `ARCHITECTURE.md`, `capabilities/`).
- `scripts/` — PowerShell build, verification, regression test, deployment, and log inspection scripts.

---

## Credits & AI Disclosure

- **Project Direction, Concept, Design & VR Testing:** **Vortex (`Vortex85190`)**
- **AI-Assisted Development:** This project (C# mod architecture, Unity Editor exporter & YAML parser, VR IK & PhysBones runtime engine, `VRCBS/BeatSaberToon` HLSL shaders, AudioLink reactivity, BSML UI, living SDD specifications, and automated test suite) was developed and iterated with **Google Antigravity** (powered by **Gemini / Google DeepMind**).
- **Community & Ecosystem Credits:** Thanks to the Beat Saber Modding Group (**BSMG** — BSIPA, SiraUtil, BSML, Camera2, CustomAvatars, AssetBundleLoadingTools), **VRChat** (PhysBones & Viseme conventions), **AudioLink**, and **Poiyomi** / **lilToon** shader communities whose ecosystems inspired this compatibility bridge.

---

## License

MIT License — see [LICENSE](LICENSE).
