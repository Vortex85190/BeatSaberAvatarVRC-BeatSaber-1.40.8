---
description: Operating manual for AI coding agents working on VRC2BeatSaber (Unity Exporter + Beat Saber 1.40.8 Mod).
---

# AGENTS.md — VRC2BeatSaber

> **The chat is temporary; `specs/` is permanent.** Treat `specs/` as the single source of truth for requirements, contracts, and acceptance criteria.

## 0. Project Mission (Read First)

**Goal**: Bring an avatar **originally optimized for VRChat** (furry avatar, VRChat shaders, full-body `VRCPhysBone` & colliders) cleanly into **Beat Saber 1.40.8**, with maximum VR performance and visual fidelity.

- **What matters most**:
  1. **Faithful VRChat Physics** across the entire body (tail, ears, fluff, cheeks, hair, clothing, bags/belts) — including **in-game tail controls** (adjustable tail rest position/angle + customizable repeating automatic tail wagging layered smoothly with PhysBones).
  2. **Clean VR Visuals & High FPS**: Automatic conversion of heavy VRChat shaders (Poiyomi/lilToon/Standard) to lightweight Beat Saber Toon shaders, clean headless 1st-person view (VR HMD + PC camera), full head in 3rd-person Camera2 and the 3D Menu Mirror.
  3. **Simple, Practical VR Body & Calibration**: Lightweight 3-point VR tracking by default (with optional zero-dependency, 0-GC Full-Body Tracking opt-in toggle `EnableFullBodyTracking`), automatic floor leveling, timed height/T-pose calibration, and optional saber-aligned closed hands.
- **Explicit Non-Goals (Keep Scope Lean)**:
  - **No inter-avatar / multiplayer VRChat interactions** — Beat Saber is a solo game, so VRChat inter-avatar interactions are useless: NO PhysBone grabbing/posing/stretch-squish, NO `VRCContactSender`/`VRCContactReceiver` (headpats, boops, etc.); strip contact-only GameObjects during Unity export.
  - **No complex hand gesture systems / VRChat FX hand animations / finger tracking** — hands only need simple static/relaxed saber grip alignment, never complex VRChat hand pose layers.
  - **No heavy external IK/FBT DLL dependencies** (`FinalIK.dll`, `OpenVR.dll`) — FBT MUST stay opt-in (`false` by default), zero-dependency (`UnityEngine.XR`), and allocation-free so 90–144 Hz VR FPS is never compromised.

## 1. Executable Commands (Run First)

All scripts run in Windows PowerShell 5.1 from `C:\Users\megab\VRC2BeatSaber\`:

```powershell
# Build & verify BOTH Beat Saber 1.40.8 mod AND Unity 2022.3.22f1 plugin + embedded resources
powershell -ExecutionPolicy Bypass -File .\scripts\verify-all.ps1

# Deploy compiled mod DLL to Beat Saber 1.40.8 (handles running game via IPA\Pending\Plugins\)
powershell -ExecutionPolicy Bypass -File .\scripts\deploy-mod.ps1

# Inspect latest Beat Saber 1.40.8 runtime log for VRC2BeatSaber / BSML / Camera2 / Exceptions
powershell -ExecutionPolicy Bypass -File .\scripts\inspect-bs-logs.ps1
```

## 2. Pinned Tech Stack & Machine Paths

| Component | Target / Version | Path |
| :--- | :--- | :--- |
| **Beat Saber Mod** | Beat Saber **1.40.8** (Unity `2022.3.22f1`, `.NET Framework 4.7.2`, C# 9) | `BeatSaberMod\VRC2BeatSaber\` |
| **Live Beat Saber 1.40.8** | Steam + BSManager (`BSIPA 4.3.6`, `SiraUtil 3.2.1`, `BSML 1.12.5`, `Camera2 0.6.118`, `CustomAvatar 5.4.10`) | `D:\steam\steamapps\common\Beat Saber` |
| **Unity Exporter Plugin** | Unity **2022.3.22f1** (primary, exact BS 1.40.8 + VRChat SDK3 parity) & Unity 6 compatible | `UnityPlugin\com.vrc2beatsaber.exporter\` |
| **Reference Test Avatar** | Furry VRChat avatar (`SkylarFox` + `Furality_Ultra` outfit, 60 YAML `VRCPhysBone`, 23 `VRCParentConstraint`, Poiyomi shaders) | `C:\Users\megab\fox BS\Assets\Skylar Avatar.unity` |
| **Avatar Output Folder** | `.vrcbs` LZ4 AssetBundles | `D:\steam\steamapps\common\Beat Saber\VrcAvatars\` (fallback `D:\BSManager\SharedContent\VrcAvatars\`) |

## 3. Repository Map

```text
VRC2BeatSaber/
├── AGENTS.md                                   # This file (always-on agent guide)
├── specs/
│   ├── CONSTITUTION.md                         # Non-negotiable architectural invariants
│   ├── ARCHITECTURE.md                         # .vrcbs bundle contract & runtime pipeline
│   ├── capabilities/                           # Living specs (EARS acceptance criteria)
│   │   ├── unity-exporter.md
│   │   ├── beatsaber-runtime.md
│   │   └── beatsaber-ui-and-interop.md
│   └── changes/
│       ├── _TEMPLATE/                          # Templates for new SDD feature changes
│       └── archive/                            # Historical change records
├── scripts/                                    # One-command verify, deploy, and log-inspect scripts
├── .agents/
│   ├── rules/                                  # SDD workflow + hard-won Unity/BSML/VR pitfalls
│   └── skills/                                 # On-demand runbooks (sdd-feature, build-verify-deploy)
├── UnityPlugin/com.vrc2beatsaber.exporter/     # UPM package (Shaders, Runtime, Editor)
└── BeatSaberMod/VRC2BeatSaber/                 # BSIPA + SiraUtil + BSML Beat Saber 1.40.8 mod
```

## 4. Behavioral Boundaries (Always / Ask First / Never)

### ALWAYS
- Read the relevant capability spec in `specs/capabilities/` before modifying behavior.
- Update the matching spec (and `specs/ARCHITECTURE.md` if `vrcbs_manifest.json` changes) alongside code edits so specs never drift.
- Run `.\scripts\verify-all.ps1` after every code change / milestone to verify **0 errors** on BOTH Beat Saber 1.40.8 and Unity 2022.3.22f1, manifest field parity, and all automated regression tests (`.\scripts\run-tests.ps1`), then validate live in Unity / Beat Saber at every milestone.
- Keep `VrcBsAvatarManifest` JSON fields 100% synchronized between `UnityPlugin/.../Runtime/VrcBsAvatarManifest.cs` and `BeatSaberMod/.../Models/VrcBsManifest.cs`.
- Keep runtime `LateUpdate` loops (IK, PhysBones, LipSync) allocation-free (no per-frame LINQ/new lists/closures).
- Deploy via `.\scripts\deploy-mod.ps1` so a running Beat Saber instance receives the DLL safely via `IPA\Pending\Plugins\`.

### ASK FIRST
- Before changing the `.vrcbs` bundle format version (`formatVersion`) or breaking backwards compatibility with already-exported `.vrcbs` files.
- Before adding a hard compile-time DLL dependency (e.g., `CustomAvatar.dll`, `FinalIK.dll`, `VRCSDK`, `Camera2.dll`).
- Before modifying anything inside the user's original Unity avatar project (`C:\Users\megab\fox BS\Assets\`).
- Before changing target Beat Saber version away from `1.40.8`.

### NEVER
- Never modify source avatar prefabs, materials, meshes, or textures in-place during Unity export (export MUST operate on a temporary clone and delete `Assets/_VRC2BS_TempBuild` in `finally`).
- Never introduce a MonoBehaviour script dependency across the `.vrcbs` AssetBundle boundary (all metadata MUST travel via `vrcbs_manifest.json`).
- Never leave Beat Saber 1st-person head triangles visible in VR HMD or PC 1st-person cameras.
- Never implement or preserve VRChat interaction mechanics (PhysBone grabbing/posing/stretch/squish, VRC Contacts).
- Never claim a build or fix works without running `.\scripts\verify-all.ps1` (and checking `.\scripts\inspect-bs-logs.ps1` after live tests).

## 5. Spec-Driven Development (SDD) Loop

For non-trivial features or architectural changes (skip ceremony for 1-line typos/trivial fixes):
1. **Specify**: Create `specs/changes/<slug>/` from `specs/changes/_TEMPLATE/` with EARS acceptance criteria (`WHEN <trigger>, THE SYSTEM SHALL <behavior>`). Resolve ambiguities with the user first.
2. **Plan**: Map file impacts across Unity Plugin, `vrcbs_manifest.json`, and Beat Saber Mod.
3. **Implement**: Edit code in small, reviewable slices following `.agents/rules/unity-beatsaber-pitfalls.md`.
4. **Verify**: Run `.\scripts\verify-all.ps1` and `.\scripts\deploy-mod.ps1`.
5. **Reconcile**: Merge delta requirements into `specs/capabilities/*.md` and move completed change folder to `specs/changes/archive/`.

## 6. Git Workflow & Commit Standards

- Use atomic conventional commits scoped to component:
  - `feat(unity): ...` / `fix(unity): ...`
  - `feat(bs): ...` / `fix(bs): ...`
  - `docs(spec): ...` / `chore(ax): ...`
- Always run `.\scripts\verify-all.ps1` before committing.
- Never commit build artifacts (`bin/`, `obj/`, `*.vrcbs`, `Assets/_VRC2BS_TempBuild/`).
