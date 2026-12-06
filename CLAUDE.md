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
- Controls must stay minimal. Since 2026-11-11 (team decision after the supervisor's "as few buttons as possible"):
  per controller, side button (grip) = hear that side's artifact, top-back button (trigger) = choose it. No reaching,
  no stick (the game teleports the player). A = skip narration (playtest only).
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
- 2026-11-11: Shorter narration recordings copied over the old files (old names + .meta/GUIDs kept, so scene references
  still work). Old long versions backed up in `Assets/Audio/Narration/Old long audios~` (Unity ignores `~` folders).
- 2026-11-11: Story sound effects ("lydrum"), `Assets/Audio/Sound effects/<room>`. `RoomSoundscape` (next to each
  ArtifactRoom) plays timed 3D cues when the artifact intro starts (`ArtifactRoom.IntroStarted`): position relative to the
  player's head turned with the room (x right, y up, z forward), optional From -> To movement (e.g. the Uroksen arrow flies
  left ear -> aurochs on the right), stops on narrator skip (`MuseumNarrator.Skipped`) or when solved. Gizmos show the cues.
  Defaults via **MED5 > Set Up Story Sounds** (also sets each room's `ambienceClip` loop; replaces cues, asks first).
  Cue times were taken from the "... opdateret" files = sound designer's premix of ambience + effects (no speech), found by
  cross-correlation; cues marked "(ikke i mixet)" weren't in the premix and were placed by guess. No HRTF spatializer is
  installed: built-in 3D audio only pans left/right + distance, so effects are built mostly on left/right.
- 2026-11-11: Teleport whoosh removed (too loud, unnecessary): `GuidedNavigation.teleportSound` toggle, off by default;
  teleport haptic stays.
- 2026-11-11: `DesktopPlaytest` (auto-added to the narrator's object at Play when no headset is active; `mode` Auto/On/Off):
  left / right click = choose left (A) / right (B) artifact of the active room (or press the tutorial orb), 1 / 2 = hear
  left / right description, W/S teleport, Space skip, hold middle mouse = look. Mimics headset floor tracking: Camera Offset
  y = 0, camera local y = `eyeHeight` 1.6 m (without a headset XR Origin keeps its 1.36 m offset; stacking both put the head
  ~3 m up and the body capsule got pushed onto the geometry).
  Hooks: `ArtifactRoom.ChooseFromDesktop/DescribeFromDesktop`, `ControllerTutorial.PressPracticeFromDesktop`.
- 2026-11-11: Bug fix: "Can not play a disabled audio source" every frame after solving a room. The ambience AudioSource
  lived on `display`, which is hidden on solve. It now lives on its own "Ambience" child of the room (at the display's position).
- 2026-11-11: The game teleports the player (team decision): `GuidedNavigation.autoTeleport` (default on) moves to the first
  room after the game intro/tutorial (tutorial's stick step is skipped) and to the next stop `autoTeleportDelay` 1.5 s after
  a correct choice (+ waits for the narrator). `manualTeleport` (default OFF) re-enables stick / W-S teleporting.
- 2026-11-11: Story sound timing: the premixes (20-28 s) are longer than the new intros (13-17 s), so cues played after the
  narration. `RoomSoundscape.fitToIntro` squeezes cue times so the last sound ends `endMargin` before the intro ends;
  `fadeOutWhenIntroEnds` fades remaining sounds when the intro clip stops (`MuseumNarrator.CurrentClip`). `logCues` writes
  "[Story] Room_N t s: label" to the Console for tuning. Exact sync to the spoken words still needs a human listen.
- 2026-11-11: Atmosphere vs story beats (user: keep the "being there" sounds, but footsteps after the story are confusing
  for blind players, who might think they're moving). `RoomSoundscape.Cue.atmosphere`: atmosphere cues (aurochs, arrow,
  whale, water splash, creaking trees, crowds) play to their end after the intro and then come back at random
  (`atmosphereGap` 6-14 s, `atmosphereVolume` 0.6, random left/right mirror) only while nobody talks
  (`ArtifactRoom.IsTalking`), ducked if talking starts, until the room is solved (then fade). Story beats (footsteps,
  voices, suit, coffin, beheading...) only play during the intro and fade when it ends / is skipped.
  Re-run **MED5 > Set Up Story Sounds** to get the marks (Guldhornene has none: its wind ambience covers it).
- 2026-11-11: DesktopPlaytest shows the last action in its help box + Console (e.g. why a description didn't play).
- 2026-11-11: No choosing during the story: `ArtifactRoom.StoryFinished` becomes true once the narrator has finished (or
  skipped) the room's artifact intro + Room intro; `Choose()` and the desktop describe/choose ignore input until then.
  In VR, reaching during the story still queues the description (it plays after the story).
- 2026-11-11: New default control scheme `MuseumControls.ArtifactControlScheme.SideListenTopChoose` (enum value 0; the scene
  had no saved value). Left controller = left artifact, right = right (`ArtifactRoom.SideArtifact(hand)`, by position, not
  A/B name). Grip = play that artifact's description from the start (other voice stops, light buzz in that hand); trigger =
  choose it. Before the story is finished both give `notYetHaptic` (two soft taps). No reaching / proximity guide / grabbing
  in this scheme. Events `ListenPressed` / `ChoosePressed` (+ `SimulateListen/Choose` for desktop). `ControllerTutorial`
  in this scheme: press both side buttons (practice hum from that side), then a top button (chime); prompts
  `listenPrompt` / `choosePrompt` not recorded yet. DesktopPlaytest: 1 / 2 = side buttons, left / right click = top buttons.
- RULE (user): an artifact's description (real/fake story) may only start after the room's introduction is finished
  (`StoryFinished`: artifact intro + Room intro done or skipped; room intros themselves wait for the game intro + tutorial).
  Enforced in every scheme: side buttons, OneButton's queued reach description, desktop keys.
- 2026-11-11: Breathing room (user: game intro ran straight into the first artifact intro). `GuidedNavigation
  .pauseBeforeFirstTeleport` 2 s of quiet after the game intro/tutorial before the auto teleport; `ArtifactRoom.introDelay`
  1.5 s after arriving before the artifact intro (ambience fades in meanwhile). Room intros also wait while
  `WaitingForFirstTeleport` (so the first story can't start at the start stop and get cut by the teleport).
- 2026-11-11: Bug fix: Uroksen drowning splash inaudible. (1) fitToIntro scaled start times only, so long late clips ran
  past the intro and got faded; now scale = min over cues of (available - clip length) / time, so each whole clip ends
  before the intro does. (2) It was ~16 m away (log rolloff -> ~10 % volume): moved to (5, -1, 7), blend 0.7, and
  `RoomSoundscape.minDistance` default 1.5 -> 3 m (set by the setup menu). Re-run **MED5 > Set Up Story Sounds**.
- 2026-11-12: Bug fix: no proximity haptics in the SideListenTopChoose scheme (ArtifactRoom only called `Guide()` in the
  reach schemes; the buzz the user felt "near the head" was XRI's own SimpleHapticFeedback hover haptic on the big 0.5 m
  grab sphere). New `MuseumControls.SideGuide()`: while a room waits for a choice, the LEFT controller pulses toward the
  left artifact and the RIGHT toward the right one (distance hand -> that artifact's colliders): faint + slow at/after
  `sideGuideRange` 1.2 m, faster + stronger closer in (`sideGuideCurve`), near-continuous buzz when touching. Runs during
  narration too (`pauseSideGuideWhileNarrating` off). `muteXriHaptics` (default on) disables the rig's SimpleHapticFeedback.
  User: vibration must be VERY obvious. Defaults raised: far = amplitude 0.55, 0.15 s pulses every 0.5 s; close = 1.0,
  0.08 s pulses every 0.06 s (steady buzz when touching); linear curve. Not yet saved in the scene, so code defaults apply.
- 2026-11-12: ROOT CAUSE of "no vibration at all" (also the old correct/wrong pulses): the Starter Assets controllers start
  INACTIVE (XRInputModalityManager enables them once tracked) and `GetComponentInParent<HapticImpulsePlayer>()` skips
  inactive objects, so `MuseumControls.haptics[]` stayed null for the whole session. Now `GetComponentInParent(true)`.
  All haptics go through `MuseumControls.SendImpulse()`, which sends via the HapticImpulsePlayer AND directly to the
  `UnityEngine.XR.InputDevices` device of that hand (`XRNode.LeftHand/RightHand`). `logHaptics` writes the path used
  ("[MuseumControls] Left controller vibration: ...") when it changes. Context menu **Test Vibration (both controllers)**
  on the MuseumControls component (Play mode) = 0.5 s full buzz.
- 2026-11-12: Side guide changed after playtest (user: wants the vibration STRENGTH to follow distance, continuous, not
  pulses/waves): one steady buzz, re-sent every `sideGuideRefresh` 0.05 s with 0.1 s impulses (overlap = no gaps),
  amplitude `sideGuideFarStrength` 0.15 (at/after `sideGuideRange` 1.2 m) -> `sideGuideNearStrength` 1.0 when touching.
  Pulse interval/duration fields removed.
- 2026-11-12: Side guide too strong (user felt it already at the game intro, before the first teleport): it now only runs
  once the room's intro has started (`ArtifactRoom.introPlayed`, i.e. the player has arrived). Ramp: `sideGuideFarStrength`
  0.03 beyond `sideGuideRange` 0.7 m, `sideGuideRampCurve` 3 (stays weak most of the way, shoots up close to the artifact).
  User: drop-off 4x stronger -> `sideGuideRampCurve` 3 -> 12 (range 0.7 m kept): ~0.08 at 15 cm, ~0.18 at 10 cm,
  ~0.43 at 5 cm, 1.0 touching.
- 2026-11-12: Side guide threshold (user still felt a faint buzz far away): `sideGuideRange` 0.7 m is now a hard cutoff,
  no vibration at all beyond it; `sideGuideFarStrength` default 0 (fades in from nothing); buzzes below
  `sideGuideMinFelt` 0.02 aren't sent (with curve 12 the buzz is effectively felt from ~20 cm).
- 2026-11-17: Struensee øksen story sounds finished in the friend's "pause the narrator" style (`RoomSoundscape
  .pauseNarrationForCues`: voice pauses at a sentence break, the cue group plays in order, voice resumes). Pauses measured
  in "Struense audio intro": 3.12-3.68 s and 8.94-9.52 s (cues at 3.39 / 9.30 s). The new single crowd recording
  `Struensee/Folkemængde.mp3` (23.6 s, replaces Folkemænge 1 / Folkemængde 2) is the room's ambience loop, like the other
  rooms' background sounds. Footsteps use `fodtrin lyd struense kort.wav` (first 4 s of the 10.7 s clip, faded) so the
  voice isn't paused too long. `StorySoundsSetup.Load` accepts an explicit extension (".wav").
- 2026-11-17: Quest 2 ran at ~10 fps: the scene had ~16.5 M triangles (Quest 2 budget ~1 M). Nine models were 0.7-1.9 M
  each (Meshy FBX artifacts: Guldhornene, Urokse skeleton, Egtved hearth, Hvalfanger suit; Ice glbs: umiak, drying rack,
  ice display, avataq; heidenreich smelting); the "_remesh" glbs are ~30k and fine. **MED5 > Optimize Heavy Models (Quest)**
  (`QuestModelOptimizer.cs`) reduces every model file used in the scene above 150k tris to ~40k: raw mesh data (Unity
  local space, no FBX/glTF re-export, so size/orientation can't change) -> Blender 5.1 headless `Tools/decimate_meshes.py`
  (weld seams, Collapse decimate, original normals transferred back) -> new mesh assets in
  `Assets/3D Models/Optimized (Quest)` swapped onto MeshFilter / SkinnedMeshRenderer / MeshCollider. Originals untouched;
  **MED5 > Restore Original Models** swaps them back. Quest render settings (Mobile_RPAsset + "Mobile" quality level, only
  used by Android): HDR off, shadows off (distance 10 m if re-enabled), LOD cross-fade off, light cookies off.
- 2026-11-17: Story sounds too quiet next to the narrator on Quest (full volume). Measured (after Unity's peak
  normalize): narrator is leveled to RMS 0.1 and 2D, but effects ranged RMS 0.024-0.32 as recorded (belt plate, footsteps,
  axe sharpening, suit, bow ~0.03-0.05) and are 3D (panning/distance lower them more). `RoomSoundscape.levelLoudness`
  (default on) + `soundLoudness` (default 0.15) level every cue with `AudioLevel.Leveled(clip, targetRms)` (new overload,
  own cache), pre-leveled in Start. Loud clips (aurochs roar, whale, head landing) come DOWN to the same level. Room
  ambience loops are not affected. Raise/lower `soundLoudness` per room in the inspector to taste.
- 2026-11-17: Pilot test 1 fixes (user keeps haptics as strong as they are). Teleport sound back on, but gentle:
  `PlaceholderAudio.Arrive` (two soft low bell notes G4 -> C5, slow attack, no noise) at `teleportVolume` 0.25, instead
  of the loud whoosh. Wrong choice: soft tone + haptic, then the narrator says `Narration/Incorrect.mp3` ("Hov, det er
  vidst ikke helt rigtigt", 2.6 s) via `ArtifactRoom.tryAgainClip`; no new choice is accepted until it has finished.
  **MED5 > Set Up Feedback Sounds** assigns both in the scene (save afterwards). Still open from the pilot: controls
  forgotten (tape on buttons / reminder), "choose" instructions repeated every room, no "your turn" signal after the story.
- 2026-11-23: Supervisor meeting 18 Nov: test seated, log presses + time per room/total, game is for sighted AND blind.
  `SessionLogger` (Museum root; auto-added at Play if missing, **MED5 > Add Session Logger** to set participant ID /
  group / note in the inspector). Two CSVs per session in `Application.persistentDataPath/Logs` (Quest:
  `/sdcard/Android/data/com.UnityTechnologies.com.unity.template.urpblank/files/Logs`, PC: **MED5 > Open Log Folder**):
  `<date_time>_S<nnn>-<device>_events.csv` (timeline, flushed every row) and `_summary.csv` (per room + TOTAL, rewritten
  after each solved room / pause / quit). Session number auto-increments per device (PlayerPrefs). Rooms report via
  `SessionLogger.Press(room, kind, hand, Real/Fake, outcome)` / `RoomEvent(room, Arrived|StoryStarted|StoryFinished|Solved)`;
  outcomes Played / Correct / Wrong / BlockedStory / BlockedNotArrived / BlockedWait. Presses no room handled are logged
  with context (GameIntro / Tutorial / BetweenRooms / GameFinished). Also narration start/end/skip, teleports, height
  calibration, app pause. Summary times: room_total (arrival -> solved), story_s, choice_time_s (= active time, story
  finished -> solved). Time = real time since session start.
- 2026-11-23: Seated play: `GuidedNavigation.calibrateEyeHeight` (default on, headset only): after recenter (start + every
  headset recenter) the Camera Offset is moved so the eyes are at `targetEyeHeight` 1.6 m; re-applied if XR Origin resets
  the offset; keyboard H recalibrates. Seat the player BEFORE starting (or recenter the headset after they sit).
- 2026-11-23: End quiz (`EndQuiz`, Museum root; auto-added at Play if missing; **MED5 > Set Up End Quiz** adds it +
  assigns clips from `Assets/Audio/Narration/Quiz` by name "Quiz intro/outro", "Quiz N spørgsmål/venstre/højre").
  Purpose: did players learn about the artifacts. Starts after every room is solved + the auto teleport to the final stop
  (`GuidedNavigation.StopCount`) + `startDelay`. 5 easy two-choice questions (one per artifact, correct side alternates
  L,R,R,L,R), written from general facts, NOT checked against the recorded narration (no transcripts exist; no Danish TTS
  voice / Whisper on this PC). Text + script: `Docs/Quiz manuskript.md`. Question -> left answer (3D, from the left)
  -> right answer; then side button = replay that answer, top button = choose (before that: notYet taps). No right/wrong
  feedback by default (`revealAnswer` off). Unrecorded question = soft bell + `readAloudTime` 8 s for the facilitator to
  read it aloud. Logged: QuizPress / QuizAnswer rows, `<session>_quiz.csv`, "# quiz score" line in the summary.
  DesktopPlaytest shows the current question text.
- 2026-11-24: Logging extended to the supervisor's log-data list (test plan PDF, section 5). PC logs:
  `C:\Users\<user>\AppData\LocalLow\Gruppe 6\MED 5 Project\Logs`. New: `Haptic` row for every vibration pattern
  (pattern name via `MuseumControls.PatternName`, Delivered/NotDelivered); side guide `GuideFelt`/`GuideLost` and
  `Touch`/`TouchEnd` per hand (`SessionLogger.HandDistance`, called from `ArtifactRoom.UpdateSideGuide`); choose rows
  carry time since guide felt / touch; `StorySound` (bearing from head) + `StorySoundResponse` (head turned toward /
  away / none within `turnWindow` 2 s); `_motion.csv` at 10 Hz (head + hands in the museum path frame, yaw/pitch,
  hand -> own-artifact distance, guide buzz strength, narration clip); facilitator keys F1-F8 = `Observation` rows
  (help given, asked for help, hesitates, disoriented, frustrated, engaged, discomfort, other; keyboard only, so not on
  standalone Quest); SessionStart logs test conditions (side guide settings, story-sound / ambience / beacon rooms,
  vision profile, condition text). Summary gained first press after story, first listen side, attempts, haptic cues,
  guide/touch times, guide/touch -> choice, head turn / look-aways, turned toward sounds, help counts; skips column
  removed. `Group` enum got Blind / LowVision / SightedBlindfolded (appended). Narration skip is Editor-only now
  (`MuseumNarrator.skipInBuilds` off): not a feature of the participant build.
- 2026-11-24: End quiz changed to TRUE / FALSE (team decision): per question the narrator reads the question + ONE
  answer (`EndQuiz.statements`: question, answer, isTrue; clips "Quiz N spørgsmål" + "Quiz N svar"); top button of
  `trueHand` (Right) = Sandt, other hand = Falsk; side button (either) = hear question + answer again. Order S,F,S,F,S;
  false answers from the team's script (regnfrakke, solgt på DBA). Field renamed `questions` -> `statements`, so the
  scene's old saved questions are ignored (re-run **MED5 > Set Up End Quiz** after recording). Quiz intro now ends the
  story ("én sidste prøve" before the artifacts go back into the exhibition) and explains right = true, left = false.
  `_quiz.csv` columns: question, answer_text, answer_is_true, answered_true, hand, correct, answer_time_s, replays.
- 2026-11-24: Quiz recordings in `Assets/Audio/Narration/Final Quiz` ("Intro til sidste spørgerunde", "Outro", and per
  artifact folder Uroksen / Hvalfanger / Egtvedpigen / Guldhornene / Struensee: "Sidste spørgsmål rigtig / forkert /
  slutning"). EndQuiz field now `artifactQuestions` (artifact folder, question, trueText, falseText, isTrue, trueClip,
  falseClip, endingClip): plays the true OR false version, then the ending; `randomizeVersions` (off) picks per session.
  **MED5 > Set Up End Quiz** assigns by folder + "rigtig/forkert/slutning" (run + saved; EndQuiz is now in the scene).
  `GuidedNavigation.nextRoomClip` = "Voiceover der fører dig til nyt rum", said before EVERY automatic teleport (first
  room, after each solve, and to the final quiz room); the teleport waits for it. Assigned by **MED5 > Set Up Feedback
  Sounds** (run + saved).
- 2026-11-24: Quiz order fixed: "slutning" is the QUESTION and plays first, then the true/false statement (rigtig /
  forkert); replay = same order. Room intros: `MuseumNarrator.TakeRoomIntro()` gives the full "Room intro" (explains the
  controls) only in the first room; rooms 2-5 get `shortRoomIntroClip` = "Vælg imellem de to genstande" (2.4 s; user:
  the full one was too long + repetitive). Assigned by **MED5 > Set Up Feedback Sounds** (run + saved).
- 2026-11-24: Clearer "it worked" buzzes (classmate feedback: a press should be felt, not just made). `listenHaptic`
  0.2/0.05 s -> 0.5/0.1 s (felt on top of the side guide), `pressHaptic` 0.4/0.05 s -> 0.5/0.08 s. Choose presses while
  the result / "Hov, det er vidst..." still plays (BlockedWait) now give the `notYetHaptic` taps instead of nothing, so
  no press is ever silent. Scene doesn't save these fields, so the code defaults apply.
- 2026-11-25: Teleport arrival chime removed again (`GuidedNavigation.teleportSound` off in code, scene and **MED5 > Set Up
  Feedback Sounds**): the "Voiceover der fører dig til nyt rum" clip (`nextRoomClip`) before every teleport replaces it.
  Teleport haptic stays.
- 2026-11-25: "Det var korrekt" (`Narration/Det var korrekt.mp3`) after every correct choice: rooms via
  `ArtifactRoom.encouragementClip` (after the chime; **MED5 > Set Up Feedback Sounds**), end quiz via
  `EndQuiz.correctAnswerClip` (after the click, even with `revealAnswer` off, next question waits for it; wrong answers get
  `wrongAnswerClip` = Incorrect, like the rooms; **MED5 > Set Up End Quiz**). All assigned in the scene.
- 2026-11-25: Narration skip back in builds for testing (`MuseumNarrator.skipInBuilds` on in code + scene; right A).
  Turn it off again before the participant build.
- 2026-11-25: Supervisor playtest feedback (recording list: `Docs/Lydfiler feedback 25 nov.md`; quiz: `Docs/Quiz manuskript.md`):
  - Quiz per room (team choice): `EndQuiz.timing` = **AfterEachRoom** (default; AtEnd = old behaviour). After a room's
    "Det var korrekt" (`pauseBeforeRoomQuestion`) that artifact's question is asked (statement matched to the room by
    `artifact` word in `ArtifactRoom.ArtifactName`); `EndQuiz.HoldsTeleport` makes `GuidedNavigation`'s auto teleport
    wait, and `narrator.HoldRoomIntros` is set meanwhile. Final room: score clip + outro (intro clip only in AtEnd).
    `questionIntroClip` ("Quiztid", no buttons) before EVERY question; the buttons are said once per question, only in
    the reminder after the statement (user).
  - `answerReminderClip` ("Husk knapperne") after EVERY statement + on replay; answers are accepted during it.
  - Points: `pointsPerCorrect` 1000, `Points`; optional `pointsGainedClip` after a correct answer; `scoreClips[n]`
    ("Point 0".."Point 5000") at the end, else the score is shown in Console / desktop help box. Logged in QuizFinished +
    summary "# quiz score".
  - `GuidedNavigation.firstRoomClip` / `finalRoomClip` ("Voiceover første historie" / "Voiceover sidste rum" in
    Narration, assigned by **Set Up Feedback Sounds**) replace `nextRoomClip` for the first / final teleport.
  - **Set Up End Quiz** also assigns "Quiztid", "Husk knapperne", "Plus point", "Point N" (Final Quiz root).
  - Artifacts too close: `ArtifactRoom.modelPushBack` 0.25 m moves only the 3D MODELS (children of the artifact
    objects) away along the path in Play mode (live-tunable; hitbox collider, voice + side guide stay); warns if a model
    then overlaps the door. `ArtifactRoom.playerStepBack` 0.1 m puts the auto teleport stop further back than
    `standDistance`. New fields aren't in the scene yet, so these code defaults apply.
  - Still audio-only (team): "Vælg imellem de to genstande" + "Room intro" should say one artifact left / one right,
    "mærk med controllerne", side button = hear; more realistic false quiz statements (suggestions in the manuscript;
    also update EndQuiz False Text in the scene); check question clips don't say "sidste".
- 2026-11-25: No final quiz any more (user): ONE question per artifact right after its room is the only quiz.
  `EndQuiz.timing` / AtEnd / `introClip` removed. After the last artifact's question the game ends where the player
  is: `pauseBeforeOutro` 1 s, then `outroClip` ("Tak fordi du hjalp Nationalmuseet...") -> `scoreClips[n]` ("Du fik N
  point... tag headsettet af"); `HoldsTeleport` stays on. `GuidedNavigation.teleportToFinalRoom` (default off) skips
  the auto teleport to the final (empty) room; `finalRoomClip` / "Voiceover sidste rum" removed.
- 2026-11-25: Group decision: the button reminder comes BEFORE the question: Quiztid -> "Husk knapperne"
  (`answerReminderClip`) -> question -> statement (answers accepted from here). Replay (side button) = question +
  statement only. (Supersedes "reminder after every statement" above.)
- 2026-11-25: Artifact distance reworked (user): `modelPushBack` / `playerStepBack` REPLACED by a target,
  `ArtifactRoom.modelDistance` (0.8 m; now `artifactViewDistance`, see below): the nearest part of the two 3D models (renderer bounds below the artifact
  objects, along the path) must be at least that far in front of the player's stop. The scene has NO Pedestal/Divider
  objects, so the base stop is the fallback Display z - 1 m, which put the player level with the models (a fixed
  0.25 m shift did nothing visible). `GetTeleportStop` = base stop - extra, extra = max(0, modelDistance - (model front
  - base stop)); `ApplyModelDistance()` (called once from `GuidedNavigation.BuildStops`, Play mode) shifts every box /
  sphere / capsule collider of both artifacts the same extra toward the player (collider `center`), so the hitboxes
  keep their place relative to the player (same reach + side guide) while models + voices stay put. Console per room:
  "[ArtifactRoom] Room_N: models are X m in front of the original stop; stop Y m back ...". Not used with
  `teleportStop`. Motion logs (S014 vs S008): the head stood 2.1 / 1.0 / 0.9 m further back in rooms 1 / 2 / 3, but
  S014-S018 all had the SAME stop (room 1 head z 2.346) although the default went 0.8 -> 1.3 -> 2.5: Unity gives a NEW
  field the code default once, when it first recompiles with the scene open; later default changes don't reach the open
  scene's components, even if the scene was never saved. So every run used 0.8 m. Field renamed to
  `artifactViewDistance` (default 2.5 m) to pick up the new default. LESSON: to change a value that's already been
  compiled once, set it in the inspector (and save the scene), or rename the field.
  User: 0.8 m still too close -> default 1.3 m, and LIVE-tunable in Play mode: changing Model
  Distance re-applies only the difference to the hitboxes, fires `ArtifactRoom.StopMoved`, and GuidedNavigation
  recomputes that stop and moves the player along if standing there (`PlaceHeadAt`, no haptic / Teleported event).
  Field not saved in the scene yet.
- 2026-11-25: All five FALSE quiz statements rewritten (user: all of them, realistic + a bit harder; one wrong detail
  each): Uroksen "døde på stedet", Hvalfanger "kun til fest", Egtved "birkestamme", Guldhorn "Christiansborg brændte",
  Struensee "livgarde ved parader". In EndQuiz defaults + docs; the scene still has the old False Text saved (update it
  in the inspector) and the "... forkert" clips must be re-recorded.
- 2026-11-25: Idle reminder (user liked it): `ArtifactRoom.idleReminderDelay` 15 s: after the story, no button press while
  nobody talks (voices, results and the "Hov" cooldown restart the count) -> the narrator repeats
  `idleReminderClip` (empty = `MuseumNarrator.ReminderClip` = the short room intro "Vælg imellem de to genstande", which
  the team re-records with left/right + controllers + buttons). Max `idleReminderMax` 3 per room; a side-button press
  interrupts it. Logged as room event `IdleReminder` (events CSV only, no summary column). Code defaults apply.
- 2026-11-25: New recordings from `Narration/New Audios 25-11-2026` put in place (folder removed). Re-recorded (copied
  over the old files, old .meta/GUID kept, old versions backed up in `Narration/Old audios 25-11-2026~`): "Vælg imellem
  de to genstande", "Room intro", the five "Sidste spørgsmål forkert ..." and Final Quiz "Outro". New (moved with their
  .meta): `Narration/Voiceover første historie`, `Final Quiz/Quiztid`, "Husk knapperne", "Plus point", "Point 0".."Point
  5000". `EndQuiz.DefaultStatements()` holds the quiz texts; **MED5 > Set Up End Quiz** now also copies question / true /
  false text from it into the scene (matched by Artifact; Is True untouched). Run Set Up Feedback Sounds + Set Up End
  Quiz and save the scene.
- 2026-11-25: Supervisor: the controls are only explained in the first TWO rooms. `MuseumNarrator.TakeRoomIntro()`:
  room 1 = full "Room intro", rooms 2..`controlsIntroRooms` (2) = `shortRoomIntroClip` "Vælg imellem de to genstande"
  (left/right + buttons), later rooms = `choosePromptClip` "Vælg nu en af genstandene" (no controls) = the OLD 2.4 s
  "Vælg imellem..." recording, restored from `Old audios 25-11-2026~` as its own file (own GUID, Decompress On Load).
  The idle reminder (`ReminderClip`) stays the short line WITH the controls in every room. Assigned by **MED5 > Set Up
  Feedback Sounds** (run + save the scene).
- 2026-11-30: Uneven volume (user: some sounds barely audible, others very loud). Measured every clip (Blender `aud`,
  after Unity's peak normalize): the voice recordings are all ~equal; the unevenness came from playback. Fixes:
  (1) `AudioLevel` now levels by the RMS of the AUDIBLE parts (50 ms blocks within 30 dB of the loudest), not the whole
  clip incl. silence, which boosted mostly-silent effects (belt plate 19 % sound, coffin, blacksmith, beheading) far too
  loud. (2) Artifact descriptions were 3D with minDistance 1 m while the player stands ~2.5-3 m away (~9 dB under the
  narrator): `ArtifactRoom.artifactVoiceFullVolumeDistance` 5 m. (3) Story sounds: logarithmic rolloff made the far
  cues (aurochs, whale, drowning, 8-9 m) ~1/3 volume; now a custom curve: full up to `minDistance`, linear to
  `RoomSoundscape.farVolume` 0.7 at `farDistance` 10 m. (4) Room ambience loops weren't leveled (Guldhornene wind ~8 dB
  under the Uroksen background): leveled to `ArtifactRoom.ambienceLoudness` 0.1, then `ambienceVolume`. New fields, so
  code defaults apply. Not yet listened to in the headset.
- 2026-11-30: Start button (user: the game started the moment the app opened). `MuseumNarrator.waitForStartButton`
  (default on): from Awake the game waits silently (`WaitingForStart`; `IsGameIntroPlaying` is already true, so rooms,
  tutorial and teleports wait; room ambience stays silent) until the RIGHT controller's top button (trigger) is pressed
  (desktop: right click; context menu **Start Game**), then `GameStarted` fires and the game intro plays.
  `MuseumControls` swallows every button press while waiting (and in the start press's frame), so the start press is
  never seen as a choice / logged press; it gives the press buzz. `SessionLogger` writes a `GameStarted` row and
  RESTARTS its clock there: all times (arrived_s, TOTAL session time, motion) count from the start press; the rows
  written while waiting (SessionStart, HeightCalibrated) keep their since-app-open times. Recenter / height
  calibration still work while waiting, so seat the player, recenter, then press start.
- 2026-11-30: New recordings from `Narration/New audios (fixed)` copied over the old files (old .meta/GUIDs kept; old
  versions backed up in `Narration/Old audios 30-11-2026~`): the five fake descriptions ("Egtvedpigen / Guldhornene /
  Hvalfanger / Struensee / Uroksen Falsk") and `Final Quiz/Uroksen/Sidste spørgsmål rigtig`. The "New audios (fixed)"
  folder is still there (delete it in Unity).
- 2026-11-30: Controls only explained twice (user). Bug: in rooms 2-5 the idle reminder (WITH the controls) fired the
  moment the story ended, because the previous room's quiz answer press also reached the next room and set
  `lastActivity` (S003 log: IdleReminder 0.01 s after StoryFinished in every room). `UpdateIdleReminder` now resets the
  count until the story is finished, so it only plays after 15 s of real inactivity. Quiz: `EndQuiz
  .controlsReminderQuestions` (2): "Husk knapperne" only before the first 2 questions; "Quiztid" still before every one.
  Rooms were already right (`controlsIntroRooms` 2). The idle reminder still says the controls in every room when
  someone is stuck (earlier decision).
- 2026-11-30: Struensee hitboxes unreachable (playtest: players reached behind their back). Scene data: both are thin
  boxes (0.98 x 2.33 x 0.22 m) at room-local x -1.09 / +1.02, z 4.24 / 4.31, i.e. 0.05-0.13 m BEHIND the base stop
  (display z 5.665 - 1 - standDistance 0.3 = 4.365); the view-distance shift keeps that relative position, so they stay
  behind the head (Uroksen's boxes are 1.5 m deep, so it wasn't noticed there). New per-room `ArtifactRoom.hitboxForward`
  / `hitboxInward` (m, Play mode, live-tunable, applied in `ApplyModelDistance` via `ApplyHitboxNudge`): move only the
  hitboxes (collider centers) forward / toward the path center; models + voices stay. Suggested Room_5: forward 0.45
  (centers ~0.35 m in front of the head), inward 0.35 (centers at x ~0.7). Set in the inspector + save the scene.
- 2026-11-30: Audio cleanup (user). NEW LAYOUT (older log entries above use the old paths):
  `Assets/Audio/Narration/Game` (game intro, Room intro, "Vælg ...", voiceovers, "Det var korrekt", Incorrect),
  `Narration/Artifacts/<Uroksen|Hvalfanger|Egtvedpigen|Guldhornene|Struensee>` (artifact intro + Korrekt + Falsk),
  `Narration/Quiz` (Quiztid, Husk knapperne, Plus point, Outro, Point N) + `Quiz/<artifact>` (spørgsmål clips),
  `Sound effects/<room>` (unchanged). Files moved with their .meta (GUIDs kept; all 78 clips the scene uses verified
  present after the move). Setup menus point at the new folders (Set Up Feedback Sounds: Narration/Game; Set Up End
  Quiz: Narration/Quiz; Set Up Grabbing + Narration: intros from Narration/Artifacts). Deleted (verified unused: no
  scene / prefab / asset reference, not loaded by any setup menu): "New audios (fixed)", the three "~" backup folders
  (Old long audios~, Old audios 25-11-2026~, Old audios 30-11-2026~), Quiz "Intro til sidste spørgerunde", and sound
  effects: the five "... opdateret" premixes, "Egtvedpigen intro" + "Struense audio intro" premixes, "lyden af fundne
  guldhorn", Guldhornene "fodspor", the long "fodtrin lyd struense" (the 4 s "kort" cut is used). Every file left in
  Assets/Audio is used by PlayScene.
- 2026-12-02: Egtvedpigen quiz "Sidste spørgsmål rigtig (4)" re-recorded (Egtved's true statement, used because
  `isTrue` = 1). The old file was deleted in Unity and the new one added under the same name, so Unity gave it a NEW GUID
  and the scene's `trueClip` went missing; the old GUID (56d5a3bd...) was put back in the .meta. LESSON: to replace a clip,
  overwrite the file outside Unity (keep the .meta), don't delete + re-add.
- 2026-12-06: Wall / lane-edge bump THUD sound removed completely (user). `GuidedNavigation.Bump` / `BlockedFeedback`
  now only send the bump haptic; `bumpClip` / `bumpVolume` fields deleted (`PlaceholderAudio.Thud` is unused now).
