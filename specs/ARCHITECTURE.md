# Architecture — VRC2BeatSaber

## 1. System Overview

```text
+--------------------------------------------------+
|  Unity Editor (2022.3.22f1 / Unity 6)            |
|  Package: com.vrc2beatsaber.exporter             |
|                                                  |
|  1. VrcYamlPhysBoneExtractor                     |
|     (Live components + YAML Missing Script rec.) |
|  2. VrcAvatarOptimizer                           |
|     - Apply VRCParentConstraints (eyeglasses)    |
|     - MergeClothingArmatures (nested/secondary)  |
|     - Strip clutter, optimize meshes/visemes     |
|  3. VrcShaderOptimizer                           |
|     - Poiyomi/lilToon/Std -> VRCBS/BeatSaberToon |
|  4. BuildPipeline (LZ4 StandaloneWindows64)      |
+------------------------+-------------------------+
                         |  .vrcbs (AssetBundle)
                         |   ├── AvatarRoot.prefab
                         |   └── vrcbs_manifest.json
                         v
+--------------------------------------------------+
|  Beat Saber 1.40.8 Mod (VRC2BeatSaber.dll)       |
|                                                  |
|  App Scope (Location.App):                       |
|   - CustomAvatarsBridge (bidirectional toggle)   |
|   - AvatarLoader (.vrcbs + runtime cloth merge)  |
|   - AvatarManager (lifecycle + Mirror/Miniature) |
|                                                  |
|  Runtime Components on DontDestroyOnLoad Avatar: |
|   - AvatarIKController (3-pt IK, Auto-Floor,     |
|       Timed Calibration, Headless 1P Mesh Swap)  |
|   - VrcPhysBoneSimulator (stepped AFTER IK)      |
|   - AvatarLipSyncController (Mic -> Visemes/Jaw) |
|                                                  |
|  Menu Scope (Location.Menu):                     |
|   - MenuAvatarBinder, VrcAvatarUI (MenuButton +  |
|     GameplaySetup + BSMLSettings)                |
|   - VrcAvatarFlowCoordinator + 4-tab MainView    |
|   - VrcAvatarMirror (3D RT) + MiniaturePreview   |
|                                                  |
|  Gameplay Scope (Location.Player):               |
|   - PlayerAvatarBinder (PlayerTransforms)        |
+--------------------------------------------------+
```

## 2. Shared Data Contract (`vrcbs_manifest.json`, `formatVersion = 1`)

Synchronized across:
- `UnityPlugin/com.vrc2beatsaber.exporter/Runtime/VrcBsAvatarManifest.cs`
- `BeatSaberMod/VRC2BeatSaber/Models/VrcBsManifest.cs`

Key sections:
- **Identity & Metrics**: `avatarName`, `author`, `targetBeatSaberVersion`, `prefabAssetName`, `avatarHeight`, `eyeHeight`, `armSpan`, `isDigitigrade`, `viewPosition`, hand offsets/rotations.
- **Humanoid Bone Paths (`bones`)**: relative paths from `AvatarRoot` (`hips`, `spine`, `chest`, `upperChest`, `neck`, `head`, `jaw`, shoulders/arms/hands, legs/feet/toes).
- **1st-Person Hide Hints**: `firstPersonHiddenBonePaths`, `firstPersonHiddenRendererPaths`.
- **Face Animation**: `blinkRendererPath`, `blinkBlendShapeNames`, `lipSyncRendererPath`, `visemes` (`aa`, `oh`, `ou`, `ih`, `ee`, `ch`, `ss`).
- **Physics**: `physBones[]` (VRC parameters: `rootTransformPath`, `ignoreTransformPaths`, `ignoreOtherPhysBones`, `endpointPosition`, `multiChildType`, `integrationType`, `pull`, `spring`, `stiffness`, `gravity`, `gravityFalloff`, `immobileType`, `immobile`, `allowCollision`, `radius`, `colliderIndices`, `limitType` [None/Angle/Hinge/Polar], `maxAngleX`, `maxAngleZ`, `limitRotation`, plus 9 optional `VrcBsCurveKey[]` curves: `pullCurve`, `springCurve`, `stiffnessCurve`, `gravityCurve`, `gravityFalloffCurve`, `immobileCurve`, `radiusCurve`, `maxAngleXCurve`, `maxAngleZCurve`; zero grab/pose/contact interaction fields) and `colliders[]` (`shapeType` Sphere/Capsule/Plane, `radius`, `height`, `position`, `rotationEuler`, `insideBounds`).

## 3. Per-Frame Runtime Execution Order

1. `AvatarIKController.LateUpdate()`:
   - Checks visibility (`Enabled`, `ShowInMenu`) and reads tracking pose (`PlayerTransforms` → `MenuPlayerController` → `XRNode`/`Camera.main`).
   - Detects FPFC / idle hands → applies relaxed A-pose + subtle breathing.
   - Computes target scale (`Height` / `ArmSpan` / `Manual`) and auto-leveled floor (`-_avatarLowestFootY * scale + FloorOffset`).
   - Restores base rest rotations on IK bones → solves pelvis/spine/neck/head → solves analytical 2-bone arms with rig-agnostic T-pose hand rest alignment → solves grounded 2-bone legs (plantigrade/digitigrade safe) → updates eye blink.
   - Explicitly calls `VrcPhysBoneSimulator.StepSimulation(Time.deltaTime)` **after** IK so all furry bones react to the final skeleton pose.
2. `AvatarLipSyncController.LateUpdate()`:
   - Reads ring buffer from `UnityEngine.Microphone` (16 kHz, 256 samples) → computes RMS + Zero-Crossing Rate → drives viseme blendshapes (or `Jaw` bone fallback).
3. `Camera.onPreCull` / `Camera.onPostRender` (per camera):
   - Exempts `VRC2BS_MirrorCamera`.
   - Identifies 1st-person cameras (`Camera.main`, `stereoEnabled`, distance `< 0.45m` to head, or `SmoothCamera`/`FirstPerson`).
   - Swaps shared Body `SkinnedMeshRenderer.sharedMesh` to pre-built `headlessMesh` and disables head-only renderers before culling; restores immediately in `onPostRender` so 3rd-person Camera2 renders the full head.
4. `VrcAvatarMirror.LateUpdate()` & `VrcAvatarMiniaturePreview.Update()` (Menu only; disabled in gameplay).
