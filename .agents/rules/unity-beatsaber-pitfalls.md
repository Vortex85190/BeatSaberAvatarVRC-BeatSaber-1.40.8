---
description: Domain-specific Unity 2022.3, VRChat furry avatar, BSML, BSIPA, and Beat Saber 1.40.8 pitfalls to never regress.
---

# Unity & Beat Saber 1.40.8 Pitfalls (Do Not Regress)

## Beat Saber 1.40.8 / BSIPA / BSML
1. **BSIPA Manifest Resource Name**: `AssemblyName` and `RootNamespace` MUST both be `VRC2BeatSaber` so the embedded manifest resource is `VRC2BeatSaber.manifest.json` (and BSML views are `VRC2BeatSaber.UI.*.bsml`).
2. **`BeatSaberUI.CreateFlowCoordinator<T>()` + `[Inject]`**: NEVER put `[Inject]` on a manual `Construct(...)` / `Setup(...)` method of a `FlowCoordinator` or `ViewController` that is NOT bound in Zenject — Zenject runs during `CreateFlowCoordinator` and throws `ZenjectException`. Pass dependencies via a plain `Setup(...)` method.
3. **BSML `<tab>` Overlays**: In BSML, `<tab>` stretches 100% over its parent container and will overlay `<tab-selector>` and block clicks if placed as siblings in the same `<vertical>`. ALWAYS place `<tab-selector>` in the top band (`anchor-min-y="0.88" anchor-max-y="0.98"`) and wrap all `<tab>` elements in a separate lower `<bg anchor-min-y="0.02" anchor-max-y="0.84">`.
4. **BSML `DropDownListSetting` Dynamic Choices**: Assigning a list property + `NotifyPropertyChanged` does NOT refresh dropdown options in BSML 1.12. ALWAYS bind `[UIComponent("...")] private DropDownListSetting _dd;`, assign `_dd.Values = list;` (capital `V`!), call `_dd.UpdateChoices();`, and set `_dd.Value = current;`.
5. **Required Managed References for UI / Mirror / Mic**:
   - `ViewController` / `FlowCoordinator` require `BeatSaber.ViewSystem.dll` + `HMUI.dll`.
   - `UnityEngine.Microphone` requires `UnityEngine.AudioModule.dll`.
   - `UnityEngine.Collider` requires `UnityEngine.PhysicsModule.dll`.
6. **Live Game File Lock**: When Beat Saber is running, `Plugins\VRC2BeatSaber.dll` is locked by Windows. Deploy to `IPA\Pending\Plugins\VRC2BeatSaber.dll` (handled automatically by `.\scripts\deploy-mod.ps1`).

## VR First-Person View & Camera2
7. **Never Use Only `head.localScale = 0` for Shared Furry Meshes**: Shrinking the Head bone stretches Neck-to-Head blend weights into a polygon curtain in VR and can be ignored by Single-Pass Instanced skinning. ALWAYS use the pre-built `headlessMesh` index-buffer swap (`BuildHeadlessMesh`) + hiding separate head renderers in `Camera.onPreCull` / restoring in `Camera.onPostRender`.
8. **Hide Head on PC First-Person Cameras Too**: Camera2 FirstPerson and Beat Saber `SmoothCamera` have `stereoEnabled == false` and `cam != Camera.main`. Check camera distance `< 0.45m` to head AND exempt `VRC2BS_MirrorCamera`.
9. **Rig-Agnostic Hand Alignment**: NEVER hardcode `Euler(0, ±90, 0)` for hand bones (Blender/VRChat rigs have arbitrary bone roll). Compute `_leftHandRestOffset` / `_rightHandRestOffset` from the avatar's T-pose arm vector (`Quaternion.LookRotation(armDir, transform.forward)`) at `CaptureRestPose`.

## Unity VRChat Avatar Extraction & Clothing Merging
10. **Nested Clothing Armatures & `Physic` Holder Name Collisions (`Furality_Ultra/Physic/Bag_Physic` vs `Ultra_Armature/.../Bag_Physic`)**: Clothing prefabs can be nested *inside* `head` and contain utility folders (`Physic/Bag_Physic` at `(0,0,0)`) sharing the **exact same name** as real bones (`upperchest/Bag_Physic` at `y=1.4m`). When building `mainBoneSet`, STOP at secondary `*Armature*`, duplicate `hips`, enclosing clothing containers (parents of secondary armatures), `Physic`/`Physics`/`Colliders`/`Contact*` folders, and `Renderer` objects — AND enforce a **world-space proximity guard (`Vector3.Distance(b.position, match.position) < 0.25f`)** before rebinding `bones[i] = match`.
11. **Multi-Level Unique Clothing Bones (`Bag_Physic -> upperchest`, `FlagJig -> Ultra_Armature`)**: Walk UP the entire ancestor chain until hitting the nearest secondary bone that matches a canonical main bone within `< 0.25m` (or `mainUpperChest` if directly under a secondary `*Armature*`), then reparent the top unique ancestor (`SetParent(targetMainParent, true)`). Always run `AvatarLoader.RebindDuplicateClothingArmatures(...)` on BOTH the live avatar and `VrcAvatarMiniaturePreview`.
12. **YAML Missing-Script Recovery for Stripped PrefabInstances**: In Unity scenes, `VRCPhysBone.rootTransform` points to a `--- !u!4 &<sceneId> stripped` Transform whose `m_CorrespondingSourceObject: {fileID: <signedLongId>, guid: <assetGuid>}` can be **negative** (`long`, NEVER `ulong`!). Always resolve stripped `Transform`/`GameObject` blocks via `PrefabUtility.GetCorrespondingObjectFromSource` + `AssetDatabase.TryGetGUIDAndLocalFileIdentifier` matched by `(guid, signed long fileID)`, plus `m_LocalIdentfierInFile` (`InspectorMode.Debug`) for non-prefab scene objects.
