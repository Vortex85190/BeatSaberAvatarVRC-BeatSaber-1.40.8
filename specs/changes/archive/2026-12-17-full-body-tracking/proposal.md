# Change Proposal: Opt-In Full-Body Tracking (FBT) Toggle

**Date:** 2026-12-17  
**Status:** In Progress  
**Scope:** Beat Saber 1.40.8 Mod (`Configuration/`, `IK/`, `UI/`, `Localization/`), zero `.vrcbs` bundle format changes, zero external DLL dependencies.

## Why
Users with Vive Trackers, Tundra Trackers, SlimeVR, HaritoraX, or Virtual Desktop Body Tracking (VDXR) want to enable Full-Body Tracking (waist + feet + optional knees/chest) directly inside VRC2BeatSaber with a simple opt-in toggle, while keeping 3-point users at zero overhead (90–144 Hz VR FPS).

## Design Summary
1. Add `PluginConfig.EnableFullBodyTracking` (`bool`, default `false`) — opt-in so 3-point mode has 0 CPU/GC overhead when disabled.
2. Add zero-dependency, allocation-free `IK/FullBodyTrackerManager.cs` using built-in `UnityEngine.XR.InputDevices` (with `InputTracking.GetNodeStates(XRNode.HardwareTracker)` fallback), exact XR-to-Beat-Saber-world RoomAdjust transform alignment, name-based + standing spatial auto-assignment (Waist, Left Foot, Right Foot, Left Knee, Right Knee, Chest), persistent tracker ID locking, and automatic standing/T-Pose tracker orientation & position offset calibration.
3. Integrate FBT cleanly into `AvatarIKController.LateUpdate`:
   - Tracked Waist drives hips position/rotation + smooth torso aiming toward head (with spine-tether safety clamp).
   - Tracked Feet override procedural walk for tracked legs, enforce floor height clamping, drive foot 3D orientation, and steer knee poles naturally (or use tracked Knees when available).
   - Tracked Chest blends into upper-chest orientation.
   - Graceful partial-FBT & zero-tracker fallback (if enabled with 0 trackers, runs normal 3-point IK + walk).
4. Expose the `Suivi corps entier (Full Body)` toggle in Tab 2 (`Calibration`) and Quick Access (`VrcAvatarTab.bsml`), plus live FBT tracker status in `CalibrationLiveText`, translated across all 6 supported languages (`EN`, `FR`, `JA`, `DE`, `ES`, `KO`).
5. Add automated unit tests in `scripts/run-tests.ps1` verifying tracker role classification, spatial auto-assignment, XR-to-world RoomAdjust transform math, and orientation offset calibration.
