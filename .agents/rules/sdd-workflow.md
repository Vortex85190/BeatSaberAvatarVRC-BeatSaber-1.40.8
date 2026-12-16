---
description: Spec-Driven Development (SDD) workflow rules for VRC2BeatSaber.
---

# Spec-Driven Development (SDD) Rules

1. **Read Specs Before Editing**: Before changing behavior in the Unity Plugin or Beat Saber Mod, read the matching file under `specs/capabilities/` (`unity-exporter.md`, `beatsaber-runtime.md`, or `beatsaber-ui-and-interop.md`) and respect `specs/CONSTITUTION.md`.
2. **Proportional Rigor**:
   - **Trivial 1-file bugfix or UI label tweak**: Implement directly, run `.\scripts\verify-all.ps1`, and update the affected capability spec if a requirement changed.
   - **New feature, format change, or multi-file behavior change**: Activate the `sdd-feature` skill and create `specs/changes/<slug>/` (`proposal.md`, `delta-spec.md`, `tasks.md`) with EARS criteria (`WHEN ..., THE SYSTEM SHALL ...`) before coding.
3. **Clarify Ambiguities Early**: If a requirement has open design choices (e.g. VR pose behavior, shader look, UI placement, breaking `.vrcbs` changes), ask the user with concise options before writing code.
4. **Contract Synchronization**: Any change to `vrcbs_manifest.json` MUST be updated simultaneously in:
   - `UnityPlugin/com.vrc2beatsaber.exporter/Runtime/VrcBsAvatarManifest.cs`
   - `BeatSaberMod/VRC2BeatSaber/Models/VrcBsManifest.cs`
   - `specs/ARCHITECTURE.md`
5. **Reconcile on Completion**: After `.\scripts\verify-all.ps1` passes, update `specs/capabilities/*.md` so specs always match the live code, and archive completed change folders in `specs/changes/archive/`.
