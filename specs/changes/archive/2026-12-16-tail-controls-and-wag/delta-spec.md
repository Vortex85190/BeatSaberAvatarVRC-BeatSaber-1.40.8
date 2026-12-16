# Delta Spec: Tail Position, Auto-Wag & Furry Physics Fallback

**Affects Capability**: `specs/capabilities/beatsaber-runtime.md`, `specs/capabilities/beatsaber-ui-and-interop.md`

## ADDED Requirements

### R5b. Runtime Furry Physics Fallback (Tail / Ears / Fluff)
- **WHEN** `VrcPhysBoneSimulator.Initialize` runs on an avatar whose `manifest.physBones` does not include a tail chain (or ear/cheekfluff chains), **THE SYSTEM SHALL** scan the avatar skeleton for bone chains matching `tail`/`queue`, `ear`, and `cheekfluff`/`fluff` and synthesize default VRChat-tuned PhysBone chains so tail/ear physics work without requiring a Unity re-export.

### R5c. Live Tail Position & Repeating Auto-Wag
- **THE SYSTEM SHALL** compute rig-agnostic local pitch (`avatar.right`) and yaw (`avatar.up`) axes for every bone in any detected tail chain at initialization.
- **WHEN** stepping `VrcPhysBoneSimulator`, **THE SYSTEM SHALL** apply `TailPitchOffset` (`-60°..+60°`) and `TailYawOffset` (`-60°..+60°`) to the tail base rest pose before Verlet physics integration.
- **WHEN** `EnableTailWag` is true, **THE SYSTEM SHALL** apply a continuous repeating traveling-wave wag along all tail segments (`sin(wagPhase - i * 0.55f) * TailWagAmplitude` on yaw + `sin((wagPhase - i * 0.55f) * 2f) * TailWagVertical` on pitch, normalized across segment count) BEFORE Verlet PhysBone integration so PhysBones spring, gravity, and inertia remain fully active on top of the wagging motion.
- **THE SYSTEM SHALL** expose `TailPitchOffset`, `TailYawOffset`, `EnableTailWag`, `TailWagSpeed`, `TailWagAmplitude`, and `TailWagVertical` in the Beat Saber **PhysBones & Visuel** tab.

## Verification Plan
- [ ] `.\scripts\verify-all.ps1` passes with 0 errors.
- [ ] `.\scripts\deploy-mod.ps1` deploys cleanly to Beat Saber 1.40.8.
- [ ] Reconcile specs into `specs/capabilities/*.md`, archive change folder, and commit to Git.
