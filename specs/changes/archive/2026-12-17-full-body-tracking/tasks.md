# Tasks: Opt-In Full-Body Tracking (FBT)

- [x] Create SDD change spec (`proposal.md`, `delta-spec.md`, `tasks.md`)
- [x] Add `PluginConfig.EnableFullBodyTracking` (default `false`)
- [x] Implement `IK/FullBodyTrackerManager.cs` (0-GC XR tracker discovery, RoomAdjust transform, name + spatial role auto-assignment, standing/T-Pose offset calibration)
- [x] Integrate opt-in FBT into `IK/AvatarIKController.cs` (waist, spine aiming, tracked feet/knees/chest, T-Pose calibration hook, live FBT status readout)
- [x] Add BSML toggle in `UI/VrcAvatarMainView.bsml` (Tab 2) and `UI/VrcAvatarTab.bsml` (Quick Access) + bindings in `VrcAvatarMainViewController.cs` and `VrcAvatarUI.cs`
- [x] Add all 6-language translations (`EN`, `FR`, `JA`, `DE`, `ES`, `KO`) in `Localization/ModLocalization.cs`
- [x] Add automated FBT regression tests to `scripts/run-tests.ps1`
- [x] Run `scripts/verify-all.ps1` (60/60 passed) and `scripts/deploy-mod.ps1` (local only, NOT pushed to GitHub)
- [x] Reconcile `specs/capabilities/*.md` and `AGENTS.md`, archive change folder
