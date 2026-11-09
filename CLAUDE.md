# MED-5 Project — Accessible VR Museum (Nationalmuseet)

Semester project: a VR museum experience built in collaboration with the Danish **Nationalmuseet**.
Designed first and foremost for **blind / visually impaired players**, but also playable by sighted players.

## Concept
- 6 rooms: a starting area + 5 artifact rooms (one real Nationalmuseet artifact per room).
- In each room the player hears the artifact's story and a description of how it looks/feels.
- The "game": each room contains a **real** and a **fake** version of the artifact. The player must pick the real one.
  Each candidate has its own description, so blind players can choose correctly if they listened to the story.
- Correct choice -> player is guided to the next room.
- The 5 artifacts, in room order: 1 **Uroksen fra Vig**, 2 **Hvalfangerdragten**, 3 **Egtvedpigen**, 4 **Guldhornene**, 5 **Struensee øksen**.
- Guidance uses **multimodal feedback** (spatial audio, haptics, etc.) so it works without vision.

## Design principles
- Never rely on visuals alone: every interaction/state change needs an audio and/or haptic equivalent.
- Locomotion must be usable without seeing a target. Since the 2026-11-09 supervisor feedback the primary scheme is
  teleporting between FIXED stops (stick forward/back), not free (aimed) teleport; continuous walking is the fallback.
- Controls must stay minimal: one main button (trigger OR grip, either hand) + stick forward/back. A = skip narration
  (playtest only).
- Navigation design ("guided mode", for blind players): one straight path (Museum root's local Z, x = 0) runs through
  every doorway; stick-forward always = path-forward, no strafe/turn/free teleport, head clamped to a lane around the path,
  thud + haptic on bumps. The two artifacts stand side by side ACROSS the path (A left, B right) and block it, so the
  player always ends up right in front of them; they emit spatial hum pulses while their room is active. Selection is
  touch-only (far ray off). Correct choice hides the display + opens the door. A voice narrator is planned on top.

## Tech
- Unity **6000.6.0f1** (Unity 6.6), URP, new Input System.
- XR: **XR Interaction Toolkit 3.6.1**, **OpenXR 1.18.0**, XR Plugin Management 4.6.1.
- Player rig: `XR Origin (XR Rig)` prefab from XRI "Starter Assets" sample.
- Scenes: `Assets/Scenes/PlayScene.unity` (main working scene), `SampleScene.unity` (template leftover).
- **Enter Play Mode Options are on with domain + scene reload DISABLED** (EditorSettings `m_EnterPlayModeOptions: 3`).
  Static fields survive between Play sessions: never cache Unity objects in statics with `??=` (destroyed objects
  aren't C#-null); use Unity's `== null` check or reset statics via `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]`.
  Static event subscriptions must be removed in OnDestroy/OnDisable.
- Target headset: TBD (if Meta Quest standalone: Android build support module must be installed — currently only Windows + WebGL are).

## Progress log
- 2026-10-08: Added XRI / OpenXR / XR Management packages. OpenXR enabled (PC, Oculus Touch profile). Starter Assets imported;
  use `XR Origin (XR Rig)` from it (NOT the legacy `XRRig` prefab from Legacy Input Helpers).
- 2026-10-08: Placeholder layout generator: `Assets/Scripts/Editor/MuseumPlaceholderBuilder.cs`, menu **MED5 > Build Placeholder Museum**.
  Builds `Museum` root with Room_0_Start + Room_1..5 (8x8 m, along +Z, doorways between), each artifact room has
  Pedestal_A/B + Artifact_A/B spheres. Materials in `Assets/Materials/Placeholders`. Player start = origin (Room_0 center).
- 2026-10-08: Artifact choice: `Assets/Scripts/ArtifactRoom.cs` on each Room_1..5. Artifacts are `XRSimpleInteractable`
  (select = grip). `correctArtifact` = A / B / Random (builder pattern B,A,A,B,A). Correct -> spatial chime from the door +
  strong haptic + door SetActive(false) + `onSolved`; wrong -> low tone from artifact + short haptic + `onWrongChoice`.
  Placeholder sine tones generated in code until real clips are assigned. Room_0 -> Room_1 doorway has no door yet.
- 2026-10-08: `ArtifactRoom.artifactName` auto-names the orbs "(Real) <name>" / "(Fake) <name>" (OnValidate, "(?)" for Random
  until play). Menu **MED5 > Apply Artifact Names** applies the list to an existing museum without rebuilding.
- 2026-10-08: Testing aid: `ArtifactRoom.showRealFakeColors` (default on) tints real = green, fake = red, Random = grey
  via MaterialPropertyBlock (no material assets). Turn off when real 3D models replace the orbs.
- 2026-10-08: Blind navigation. `GuidedNavigation.cs` on Museum root (`guidedMode` toggle, live in Play mode): repoints
  the Starter Assets `DynamicMoveProvider.headTransform` to the museum root, disables strafe + Snap/Continuous Turn +
  Teleportation providers + NearFar far casting, clamps head to `laneHalfWidth` 0.5 m (LateUpdate, moves rig via
  CharacterController), bump feedback on lane edge / CharacterController side collisions. `ArtifactRoom` now has
  `previousRoom` chain -> `Activate()` starts alternating 3D pings from A/B until solved; hover (touch) = click + tick haptic.
  `PlaceholderAudio.cs` = procedural placeholder clips (Correct, Wrong, Hum, Thud, Touch).
  Beacons changed (user found pings annoying + couldn't tell 2 sources apart): low hum pulse (110 Hz + overtones,
  0.8 s swell in/out). Rounds: A pulses, B `beaconOffsetB` 0.2 s later at `beaconPitchB` 1.5 (higher), then
  `beaconPulseGap` 1 s silence (user said a continuous loop was too fast/constant).
- 2026-10-08: `GuidedNavigation.Recenter()`: once tracking is valid (and on XRInputSubsystem.trackingOriginUpdated, i.e.
  headset recenter), rotates the rig so head faces path-forward and shifts it so head x = 0 on the path. Fixes player
  standing off-center (headset offset within the real play area; moving XR Origin can't fix that).
  The old big `Cube` floor in PlayScene covers the room floors/carpet and should be deleted.
- 2026-10-08: Playtest: ±0.9 m pedestals needed too much reaching; user moved Room_1's to ±0.77 m. Builder now uses
  ±0.77 m and lane half-width 0.4 m.
- 2026-10-08: Layout change (user's idea): pedestals now side by side ACROSS the path at room center (x = ±0.3,
  `PedestalOffsetX`), grouped under `Room_N/Display`. They block the lane, so the player bumps into them (thud) and the
  orbs are right in front. `ArtifactRoom.display` is hidden `hideDisplayDelay` 0.5 s after the correct choice.
  "Apply Pedestal Spacing" menu removed (obsolete); this layout needs a rebuild.
- 2026-10-08: Display moved right in front of each room's exit door (0.1 m gap, `DisplayGapToDoor`), pedestals at
  x = ±0.4. A 0.8 m `Divider` fills the gap between them (rig CharacterController is 0.2 m wide, stepOffset 0.5).
  Visual-only `Path_Carpet`. Note: invisible collider walls were rejected because NearFar ray mask is Everything.
- 2026-10-08: Bug fix: from the 2nd Play session on, no sound + artifacts unselectable (MissingReferenceException on
  touchClip/correctClip). Cause: `PlaceholderAudio` cached clips in statics with `??=`; with domain reload disabled the
  destroyed clips were reused. Fixed with Unity `== null` checks.
- 2026-10-28: Real 3D models on both pedestals (fake tinted red via ArtifactRoom tint), menu **MED5 > Place Artifact Models**.
  Museum moved into friend's dome area (`MED5_Map_Objects`, Area_1..6 = Room_0..5) via **MED5 > Move Museum To New Area**
  (old placeholder walls/floors deactivated, doors at dome exits). Don't re-run Build Placeholder Museum.
- 2026-10-28: Narration (`Assets/Audio/Narration`). `MuseumNarrator` on Museum: plays "Introduktion til spil" at start with
  all LocomotionProviders off (look only). Entering an active room (head local z > `entryLocalZ`) plays "<artifact> Intro"
  then "Room intro". Artifacts are now `XRGrabInteractable` (kinematic): grip = pick up + play Korrekt/Falsk clip from start,
  release = clip stops + snap back to pedestal, **trigger while holding = choose**. Setup menu **MED5 > Set Up Grabbing + Narration**.
- 2026-11-04: New artifact intros in `Narration/Intros` (used by the rooms); old ones moved to `Narration/old intros`
  (ignored by the setup menu).
- 2026-11-04: Struensee axe (`struensee_axe_remesh.glb`) added to Place Artifact Models; all 5 rooms now have models.
  **MED5 > Place Struensee Axe Only** places it without touching the other rooms (full menu resets every model's transform).
- 2026-11-05: Fell through the map after the intro: re-saving `MED5_Map_Objects.blend` reimported it and wiped the
  MeshColliders the Move Museum menu had added (gravity only starts once the intro re-enables locomotion). Fixed with
  **Generate Colliders** on in the .blend import settings, so re-exports keep them.
- 2026-11-05: Playtest skip: `MuseumNarrator.skipAction` (right A / keyboard Space, `allowSkip` toggle) stops the current
  narration clip; the sequence moves on, and skipping the game intro unlocks movement.
- 2026-11-05: Jump removed (`GuidedNavigation` keeps every JumpProvider disabled). Guided mode also locks the rig's
  sideways position (`lockedRigX`): collisions (e.g. walking into an artifact) can no longer slide the player sideways;
  only the lane clamp and Recenter change it. Turn/teleport are re-disabled each frame (narrator restores providers).
- 2026-11-05: Map rearranged: no start room any more. Move Museum To New Area now maps Area_1..5 = Room_1..5,
  Area_6 = empty final room, switches Room_0_Start off; player starts in Area_1 (Room_1). Finds the map by name prefix
  (e.g. "MED5_Map_Objects (1)") and moves it out of Museum if it was parented there.
- 2026-11-05: **MED5 > Match Doors To Room_1** copies Room_1's hand-sized door (and Wall_Front scale) to Room_2..5;
  Room_5 (Struensee) had no doorway, so it gets a copy of Room_1's Wall_Front + Door, assigned as its ArtifactRoom.door.
- 2026-11-05: Voice loudness leveling: `AudioLevel.Leveled(clip)` makes a cached copy scaled to the same RMS
  (`MuseumNarrator.targetLoudness`, default 0.1) with a soft limiter. Used for narrator clips + artifact Korrekt/Falsk
  clips; rooms pre-level their clips in Activate(). Clips must stay Load Type = Decompress On Load.
- 2026-11-05: Guided mode enlarges each hand's near grab sphere (`GuidedNavigation.grabRadius`, 0.3 m; XRI default 0.1)
  so artifacts can be picked up without leaning far; restored in free mode.
- 2026-11-05: Grab radius raised to 0.5 m. `ArtifactRoom.hidePedestals` (default on) disables the Pedestal_* / Divider
  renderers in Play mode; colliders stay so bumps still work.
- 2026-11-09: Supervisor feedback implemented (scripts only; run **MED5 > Set Up Controls + Tutorial** and save the scene):
  - `MuseumControls` (Museum root; auto-added at runtime if missing): main button = trigger OR grip per hand (+ Q/E/Enter
    on keyboard), stick actions (+ W/S, arrows), reach detection (hand's XRI near-caster sphere = `grabRadius`, distance to
    artifact colliders, hysteresis), and ALL haptic patterns (reach, pick up, press, correct = 3 pulses, wrong = 1 soft,
    teleport). `artifactControls`: **OneButton** (default: reach = click + buzz + that artifact's description, which waits
    for the narrator; main button = choose; XRI grabbing blocked by a select filter) or **GripToHoldTriggerToChoose** (old).
  - `GuidedNavigation.locomotion`: **TeleportStops** (default) or WalkAlongPath. Stops = start, one per room
    (`standDistance` 0.3 m in front of the pedestals, or `ArtifactRoom.teleportStop`), final room (`finalStop`, else one
    room-spacing after Room_5). Forward only once the current room is solved (else thud). Whoosh + haptic, faces forward,
    floor raycast. Console warns if an artifact is out of reach from its stop. `Teleported` event, `TeleportBlocked` flag.
  - Choosing: tick + buzz ("registered"), `resultDelay` 0.2 s, then correct (chime from door, 3 pulses, optional
    `encouragementClip`) or wrong (gentle tone, soft pulse, optional `tryAgainClip`, `wrongChoiceCooldown`).
  - Audio: narrator `IsSpeaking`/`SpeechStarted`; artifact voices stop when the narrator starts; beacons + optional room
    `ambienceClip` fade in/out and duck to `duckWhileTalking` while anyone talks. Voices are 3D with log rolloff.
  - Optional info: `ArtifactRoom.extendedInfoClip` (+ `extendedInfoOfferClip`): offered after solving; main button = play,
    teleport / walking on = skip. Empty until recorded.
  - `ControllerTutorial` (Museum root): after the game intro, a humming practice orb in front of the player: reach it,
    press, then (TeleportStops) stick forward. Room intros wait (`MuseumNarrator.HoldRoomIntros`). Prompt clips are empty
    until recorded. NOTE: "Introduktion til spil" / "Room intro" may still describe the old grip/trigger/walk controls.
- 2026-11-09: Team decision: artifacts are found by HAPTICS instead of sound. `MuseumControls.Guide()` = proximity
  "Geiger counter": within `guideRange` (0.5 m) outside a hand's reach sphere the controller ticks, slow + soft far away,
  fast + strong close by (`guideSlow/FastInterval`, `guideMin/MaxAmplitude`); silent once in reach (reach buzz takes
  over), while other haptic patterns play, and while the narrator talks (`pauseGuideWhileNarrating`). Used by
  ArtifactRoom (nearest artifact) and the tutorial practice orb. Hum beacons now off by default
  (`ArtifactRoom.soundBeacons`, `ControllerTutorial.humSound`).
