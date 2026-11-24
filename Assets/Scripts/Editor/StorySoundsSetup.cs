using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// MED5 > Set Up Story Sounds:
// - each artifact room gets a RoomSoundscape with story sound effects placed around the player (3D, some moving)
// - each room's ArtifactRoom.ambienceClip is set to its background loop
// Clips come from Assets/Audio/Sound effects/<room folder>. Cue times follow the "... opdateret" mixes from the
// sound files (seconds after the artifact intro starts); positions are relative to the player's head
// (x = right, y = up, z = forward). Running it again REPLACES the cues (asks first if a room already has some).
public static class StorySoundsSetup
{
    const string Root = "Assets/Audio/Sound effects/";

    // Shorthand: label, folder/file, time, from, to (null = stays put), moveTime, volume, spatialBlend, doppler,
    // atm = atmosphere (comes back now and then after the story; footsteps / voices / one-off events never do)
    static RoomSoundscape.Cue C(string label, string file, float time, Vector3 from, Vector3? to = null,
                                float move = 0f, float vol = 0.8f, float blend = 1f, float doppler = 0f, bool atm = false, bool listenerRelative = false) =>
        new RoomSoundscape.Cue
        {
            label = label, clip = Load(file), time = time, from = from, to = to ?? from,
            moveTime = move, volume = vol, spatialBlend = blend, doppler = doppler, atmosphere = atm,
            listenerRelative = listenerRelative,
        };

    static AudioClip Load(string file)
    {
        // ".mp3" by default; pass an explicit extension (e.g. ".wav") for other formats.
        string path = Root + file + (System.IO.Path.HasExtension(file) ? "" : ".mp3");
        var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        if (clip == null) Debug.LogWarning($"[Set Up Story Sounds] Missing clip: {path}");
        return clip;
    }

    static Vector3 V(double x, double y, double z) => new Vector3((float)x, (float)y, (float)z);

    // Artifact name (as in ArtifactRoom) -> ambience loop + story cues.
    static (string ambience, List<RoomSoundscape.Cue> cues)? Preset(string artifact)
    {
        switch (artifact)
        {
            // The aurochs is out to the RIGHT, the hunters sneak up on the LEFT; the arrow flies from the
            // hunter's bow at your left ear past your face to the aurochs on the right. It runs off and drowns in the lake.
            case "Uroksen fra Vig":
                // Short Uroksen intro: sentence 1 ends at 3.877 s; sentence 2 starts at 4.398 s.
                // Sentence 2 ends at 7.838 s; sentence 3 starts at 8.378 s.
                // Shared timestamps group the sounds in the quiet gaps after those sentences.
                return ("Uroksen/uroksen baggrundslyd", new List<RoomSoundscape.Cue>
                {
                    C("Uroksen brøler ude til højre", "Uroksen/Urokse lyd 1", 4.1f, V(6, 0, 5), vol: 1f, atm: true),
                    C("Jægerne lister op på venstre side", "Uroksen/jægerfodspor", 4.1f, V(-3, -1.4, -2), V(-1, -1.4, 0.5), vol: 1f),
                    C("Jægeren spænder buen ved dit venstre øre", "Uroksen/charging bow", 4.1f, V(-0.6, -0.1, 0.2), vol: 1f),
                    C("Pilen flyver fra venstre øre mod højre", "Uroksen/shooting bow", 8.1f, V(-1.5, 0, 0.15), V(1.5, 0, 0.15),
                      move: 0.8f, vol: 1f, doppler: 0f, atm: true, listenerRelative: true),
                    C("Uroksen rammes og vakler væk", "Uroksen/Urokse lyd 3", 8.1f, V(6, 0, 4.5), V(8, 0, 8), vol: 1f),
                    C("Jægerne råber (ikke i mixet)", "Uroksen/Jægere", 8.1f, V(-2, 0, 0.5), vol: 0.9f),
                    C("Uroksen flygter (ikke i mixet)", "Uroksen/Urokse lyd 2", 8.1f, V(7, 0, 5.5), V(6, 0, 8), vol: 0.9f, atm: true),
                    C("Uroksen går i søen og drukner (ikke i mixet)", "Uroksen/Urokse rammer vandet", 8.1f, V(5, -1, 7), vol: 1f, blend: 0.7f),
                });

            // The sea is in front. The whale surfaces far out to the LEFT; you put the suit on (sounds on your own body);
            // the hunter jumps into the water in front of you; the whale answers close by on the RIGHT.
            case "Hvalfangerdragten":
                // Sentence gaps: 3.270-3.770 s and 7.410-7.870 s.
                // Final sentence ends at 13.750 s; pause in its tail before the 13.949 s clip ends.
                // Group 1: whale. Group 2: suit. Group 3: splash, then nearby whale.
                return ("Hvalfangerdragt/Baggrunds lyd hav", new List<RoomSoundscape.Cue>
                {
                    C("Hvalen dukker op langt ude til venstre", "Hvalfangerdragt/Hval lyd 1", 3.52f, V(-6, -1.5, 6), V(-4, -1.5, 7), vol: 1f, atm: true),
                    C("Dragten tages på (højre side af kroppen)", "Hvalfangerdragt/Getting in suit", 7.64f, V(0.4, -0.4, 0.1), vol: 1f, blend: 0.7f),
                    C("Dragten strammes (venstre side)", "Hvalfangerdragt/Tightening the suit", 7.64f, V(-0.4, -0.3, 0.2), vol: 1f, blend: 0.7f),
                    C("Fangeren springer i vandet foran dig", "Hvalfangerdragt/Falling in water", 13.82f, V(0, 0, 0.5), V(0, -1.5, 2.5),
                      move: 0.6f, vol: 1f, blend: 0.6f, atm: true),
                    C("Hvalen tæt på til højre", "Hvalfangerdragt/Hval lyd 2", 13.82f, V(4, -1.5, 4), vol: 1f, atm: true),
                });

            // The coffin opens, the bag of bones is heard, then trees creak overhead.
            // The belt plate follows its description later in the narration.
            case "Egtvedpigen":
                // Burial sentence ends at 4.698 s; the next sentence starts at 5.198 s.
                // The belt-plate sentence ends at 14.597 s; the clip ends at 14.838 s.
                return ("Egtvedpigen/Egtved pigen natur ambience", new List<RoomSoundscape.Cue>
                {
                    C("Egekisten åbnes foran dig", "Egtvedpigen/kisten åbner", 4.95f, V(0, -0.9, 1.2), vol: 1f),
                    C("Posen med knogler", "Egtvedpigen/posen af knogler", 4.95f, V(-0.4, -0.9, 1.3), vol: 1f),
                    C("Træerne knirker over dig, venstre mod højre", "Egtvedpigen/knirkende træer", 4.95f, V(-4, 3, 2), V(4, 3, 2), blend: 0.8f, atm: true),
                    C("Hendes bælteplade (ikke i mixet)", "Egtvedpigen/hendes metal bælte ting", 14.70f, V(0.25, -0.6, 1.0), vol: 1f),
                });

            // Current short intro describes manufacture, the inscription, theft/melting, then copies.
            // It does not describe discovery: footsteps and finding sounds are intentionally omitted.
            case "Guldhornene":
                // Current recording transcript: sentence 1 ends at 6.610 s; sentence 2 starts at 7.130 s.
                // Theft/melting sentence ends at 13.250 s; copies sentence starts at 13.729 s.
                // Pause inside those gaps; burglary and melting share one sequential sound group.
                return ("Guldhornene/vind på mark", new List<RoomSoundscape.Cue>
                {
                    C("Smeden hamrer (værksted til højre)", "Guldhornene/blacksmithing", 6.87f, V(2, -0.3, 1.5), vol: 1f, listenerRelative: true),
                    C("Indbrud til venstre", "Guldhornene/indbrud", 13.49f, V(-3, 0, -0.5), vol: 1f, listenerRelative: true),
                    C("Hornene smeltes om (værksted til højre)", "Guldhornene/nedsmeltning", 13.49f, V(2, -0.3, 1.5), vol: 1f, listenerRelative: true),
                });

            // Current short intro: establish the scaffold, then enact the execution.
            // Keep the final sentence about the museum axe's uncertain provenance uninterrupted.
            case "Struensee øksen":
                // Current recording transcript: sentence 1 ends at 3.070 s; sentence 2 starts at 3.710 s.
                // Sentence 2 ends at 9.030 s; the final sentence starts at 9.570 s.
                // Same pattern as the other rooms: the crowd (Folkemængde) is the room's background loop and the
                // short effects play in the sentence pauses (3.12-3.68 s and 8.94-9.52 s measured in the recording).
                // Group 1: Struensee walks up + the axe is sharpened. Group 2: execution, head lands, gasp.
                // The footsteps are a 4 s cut of "fodtrin lyd struense" (10.7 s) so the voice isn't paused too long.
                return ("Struensee/Folkemængde", new List<RoomSoundscape.Cue>
                {
                    C("Struensee går op på skafottet fra venstre", "Struensee/fodtrin lyd struense kort.wav", 3.39f, V(-3, -1.4, 1), V(0.3, -1.4, 1.5), vol: 1f, listenerRelative: true),
                    C("Bødlen sliber øksen til højre", "Struensee/Axe sharpening", 3.39f, V(1.5, -0.3, 1.5), vol: 1f, listenerRelative: true),
                    C("Halshugningen foran dig", "Struensee/halshugning", 9.30f, V(0, -0.2, 1.3), vol: 1f, listenerRelative: true),
                    C("Hovedet lander", "Struensee/Hoved lander", 9.30f, V(0.4, -1.5, 1.1), vol: 1f, listenerRelative: true),
                    C("Folkemængden gisper bag dig", "Struensee/Gasp", 9.30f, V(-2, 0, -1.5), vol: 1f, blend: 0.5f, listenerRelative: true),
                });
        }
        return null;
    }

    [MenuItem("MED5/Set Up Story Sounds")]
    static void Setup()
    {
        var rooms = Object.FindObjectsByType<ArtifactRoom>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .OrderBy(r => r.name).ToArray();
        if (rooms.Length == 0)
        {
            EditorUtility.DisplayDialog("Set Up Story Sounds", "No ArtifactRoom in the open scene.", "OK");
            return;
        }
        if (rooms.Any(r => r.TryGetComponent<RoomSoundscape>(out var s) && s.Cues.Count > 0) &&
            !EditorUtility.DisplayDialog("Set Up Story Sounds",
                "Some rooms already have story sounds. Replace them with the defaults (manual changes are lost)?",
                "Replace", "Cancel"))
            return;

        var log = new System.Text.StringBuilder();
        foreach (var room in rooms)
        {
            var so = new SerializedObject(room);
            string artifact = so.FindProperty("artifactName").stringValue;
            var preset = Preset(artifact);
            if (preset == null)
            {
                log.AppendLine($"{room.name}: no story sounds for \"{artifact}\"");
                continue;
            }

            if (preset.Value.ambience != null)
            {
                so.FindProperty("ambienceClip").objectReferenceValue = Load(preset.Value.ambience);
                so.ApplyModifiedProperties();
            }

            var scape = room.GetComponent<RoomSoundscape>();
            if (scape == null) scape = Undo.AddComponent<RoomSoundscape>(room.gameObject);
            Undo.RecordObject(scape, "Set Up Story Sounds");
            scape.Cues.Clear();
            scape.Cues.AddRange(preset.Value.cues);
            scape.PauseNarrationForCues = artifact == "Uroksen fra Vig" || artifact == "Hvalfangerdragten" || artifact == "Egtvedpigen" || artifact == "Guldhornene" || artifact == "Struensee øksen";
            scape.MinDistance = scape.PauseNarrationForCues ? 6f : 3f; // Keep distant effects audible in the authored story sequences.
            EditorUtility.SetDirty(scape);

            int missing = preset.Value.cues.Count(c => c.clip == null);
            log.AppendLine($"{room.name} ({artifact}): {preset.Value.cues.Count} sounds" +
                           (missing > 0 ? $" ({missing} MISSING, see Console)" : "") +
                           $", ambience = {(preset.Value.ambience != null ? preset.Value.ambience.Split('/')[1] : "none")}");
        }

        EditorSceneManager.MarkSceneDirty(rooms[0].gameObject.scene);
        Debug.Log("[Set Up Story Sounds]\n" + log);
        EditorUtility.DisplayDialog("Set Up Story Sounds", log + "\nSave the scene to keep it.", "OK");
    }
}
