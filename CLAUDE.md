# MED-5 Project — Accessible VR Museum (Nationalmuseet)

Semester project: a VR museum experience built in collaboration with the Danish **Nationalmuseet**.
Designed first and foremost for **blind / visually impaired players**, but also playable by sighted players.

## Concept
- 6 rooms: a starting area + 5 artifact rooms (one real Nationalmuseet artifact per room).
- In each room the player hears the artifact's story and a description of how it looks/feels.
- The "game": each room contains a **real** and a **fake** version of the artifact. The player must pick the real one.
  Each candidate has its own description, so blind players can choose correctly if they listened to the story.
- Correct choice -> player is guided to the next room.
- Guidance uses **multimodal feedback** (spatial audio, haptics, etc.) so it works without vision.

## Design principles
- Never rely on visuals alone: every interaction/state change needs an audio and/or haptic equivalent.
- Locomotion must be usable without seeing a target (so continuous move + snap turn is the primary scheme;
  teleport is optional / sighted-only).

## Tech
- Unity **6000.6.0f1** (Unity 6.6), URP, new Input System.
- XR: **XR Interaction Toolkit 3.6.1**, **OpenXR 1.18.0**, XR Plugin Management 4.6.1.
- Player rig: `XR Origin (XR Rig)` prefab from XRI "Starter Assets" sample.
- Scenes: `Assets/Scenes/PlayScene.unity` (main working scene), `SampleScene.unity` (template leftover).
- Target headset: TBD (if Meta Quest standalone: Android build support module must be installed — currently only Windows + WebGL are).

## Progress log
- 2026-10-08: Added XRI / OpenXR / XR Management packages. Next: import Starter Assets, put XR rig in PlayScene, configure locomotion.
