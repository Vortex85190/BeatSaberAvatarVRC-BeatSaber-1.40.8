---
name: sdd-feature
description: >-
  Run a full Spec-Driven Development (SDD) feature cycle in VRC2BeatSaber:
  draft proposal and EARS delta-spec, clarify open questions with the user,
  break down tasks, implement across Unity/Beat Saber, verify, and reconcile living specs.
  Use when adding a non-trivial feature or modifying .vrcbs format, IK, PhysBones, shaders, or UI.
---

# SDD Feature Workflow — VRC2BeatSaber

## Steps

1. **Load Current Source of Truth**:
   - Read [CONSTITUTION.md](../../../specs/CONSTITUTION.md) and [ARCHITECTURE.md](../../../specs/ARCHITECTURE.md).
   - Read the relevant capability spec(s) in `specs/capabilities/`.

2. **Create Change Workspace**:
   - Copy `specs/changes/_TEMPLATE/` to `specs/changes/<kebab-case-slug>/`.
   - Fill `proposal.md` (motivation, in-scope / out-of-scope, open questions) and `delta-spec.md` using EARS notation (`WHEN <condition>, THE SYSTEM SHALL <behavior>`).

3. **Clarify Before Coding**:
   - If any ambiguity affects UX, avatar compatibility, or `.vrcbs` manifest compatibility, ask the user before editing code.

4. **Plan & Decompose (`tasks.md`)**:
   - List small, independently verifiable tasks covering:
     1. Manifest contract updates (both Unity & Beat Saber if touched)
     2. Unity Plugin implementation (non-destructive!)
     3. Beat Saber 1.40.8 Mod implementation (0-GC runtime!)
     4. Verification & live log check

5. **Implement & Verify**:
   - Check [.agents/rules/unity-beatsaber-pitfalls.md](../../rules/unity-beatsaber-pitfalls.md) before editing BSML, Zenject, IK, or YAML code.
   - Run `powershell -ExecutionPolicy Bypass -File .\scripts\verify-all.ps1`.
   - Deploy with `powershell -ExecutionPolicy Bypass -File .\scripts\deploy-mod.ps1`.

6. **Reconcile Specs & Archive**:
   - Merge accepted requirements from `delta-spec.md` into `specs/capabilities/*.md` (and `specs/ARCHITECTURE.md` if architecture changed).
   - Move `specs/changes/<kebab-case-slug>/` into `specs/changes/archive/YYYY-MM-DD-<slug>/`.
