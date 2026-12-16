# Change Proposal: Tail Position, Auto-Wag & Full Furry Physics Guarantee

- **Slug**: `tail-controls-and-wag`
- **Status**: In Progress
- **Target Component(s)**: Beat Saber Mod (`VrcPhysBoneSimulator`, `PluginConfig`, `VrcAvatarMainView`)

## 1. Problem & Motivation
- The project's primary goal is bringing a VRChat-optimized furry avatar into Beat Saber 1.40.8 with faithful physics (especially the tail, ears, and fluff) rather than complex hand animations.
- Users need direct in-game controls to adjust the **tail's rest position** (raise/lower pitch & left/right yaw) and enable a **repeating automatic tail wag** (adjustable speed, horizontal sway amplitude, and subtle vertical wave) that works together with PhysBones physics.
- Even on `.vrcbs` bundles exported before full YAML PhysBone recovery, the runtime should auto-detect `Tail` / `Ear` / `CheekFluff` bone chains if missing from `manifest.physBones` so physics and tail wagging always work immediately.

## 2. Scope
- **In Scope**:
  - Auto-detect tail chain (and missing ear/cheekfluff PhysBone chains) at runtime if not already present in `manifest.physBones`.
  - Add in-game persistent settings: `TailPitchOffset`, `TailYawOffset`, `EnableTailWag`, `TailWagSpeed`, `TailWagAmplitude`, `TailWagVertical`.
  - Apply tail rest-angle offsets and a smooth progressive traveling sine-wave wag across all tail segments BEFORE Verlet PhysBone integration so spring/inertia/colliders layer naturally on top.
  - Expose all tail sliders & toggles cleanly inside the Beat Saber **PhysBones & Visuel** tab (observable live in the 3D Mirror!).
- **Out of Scope**:
  - No breaking changes to `.vrcbs` manifest format (`formatVersion = 1`).
