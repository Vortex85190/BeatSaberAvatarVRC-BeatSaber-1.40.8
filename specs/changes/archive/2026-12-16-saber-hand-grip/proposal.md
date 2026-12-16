# Change Proposal: Saber Hand Alignment & Closed Finger Grip

- **Slug**: `saber-hand-grip`
- **Status**: In Progress
- **Target Component(s)**: Beat Saber Mod (`AvatarIKController`, `PluginConfig`, `VrcAvatarMainView`)

## 1. Problem & Motivation
- Avatar hands stayed open instead of gripping the Beat Saber saber handles.
- Wrist pivot was positioned directly at the controller origin instead of offsetting the wrist backward so the **palm center** wraps cleanly around the saber handle.
- In T-pose, Beat Saber sabers point outward along the extended arms (`-X` left, `+X` right); using the avatar's actual finger/knuckle bones (`index`, `middle`, `little`, `thumb`) gives an exact, rig-agnostic palm & wrist basis for any VRChat furry/humanoid avatar.

## 2. Scope
- **In Scope**:
  - Auto-discover all 30 finger bones (`thumb`, `index`, `middle`, `ring`, `little`/`pinky` × 3 phalanges) directly under `LeftHand` / `RightHand` (works on already-exported `.vrcbs` without Unity re-export).
  - Measure exact `fingerDir`, `thumbSideUp`, `palmNormal`, and `wristToPalmDistance` from actual finger knuckles in T-pose.
  - Shift the hand IK target backward along controller `-Z` (and slightly toward back-of-hand) so the **closed palm/fingers** wrap directly around the saber handle while the saber extends cleanly outward in T-pose.
  - Rig-agnostic finger grip curl (`CloseHandsOnSabers` + `FingerGripStrength` + `AlignPalmToSaber`) — closed around sabers in Gameplay & VR Menu (or relaxed natural curl in FPFC), with dynamic VR grip/trigger responsiveness when holding pointers.
- **Out of Scope**:
  - No breaking changes to `vrcbs_manifest.json` (`formatVersion` stays `1`).
