using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// MED5 > Set Up Feedback Sounds (after pilot test 1):
// - every ArtifactRoom: wrong choice -> narrator says Narration/Game/Incorrect ("Hov, det er vidst ikke helt rigtigt")
//   after the soft wrong tone (tryAgainClip); correct choice -> "Det var korrekt" after the chime (encouragementClip);
// - GuidedNavigation: teleport arrival chime off; the "Voiceover der fører dig til nyt rum" clip (nextRoomClip),
//   said before every automatic teleport, replaces it.
// Safe to run again. Save the scene afterwards.
public static class FeedbackSoundsSetup
{
    const string IncorrectPath = "Assets/Audio/Narration/Game/Incorrect.mp3";
    const string CorrectPath = "Assets/Audio/Narration/Game/Det var korrekt.mp3";
    const string NextRoomPath = "Assets/Audio/Narration/Game/Voiceover der fører dig til nyt rum.mp3";
    const string ShortRoomIntroPath = "Assets/Audio/Narration/Game/Vælg imellem de to genstande.mp3";
    const string FirstRoomName = "Voiceover første historie";
    const string ChoosePromptName = "Vælg nu en af genstandene"; // rooms 3-5: no controls any more

    // A clip directly in Assets/Audio/Narration/Game with this name (any audio format).
    static AudioClip FindNarration(string fileName)
    {
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Audio/Narration/Game" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (System.IO.Path.GetDirectoryName(path).Replace('\\', '/') == "Assets/Audio/Narration/Game"
                && System.IO.Path.GetFileNameWithoutExtension(path).Equals(fileName, System.StringComparison.OrdinalIgnoreCase))
                return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }
        return null;
    }

    [MenuItem("MED5/Set Up Feedback Sounds")]
    static void Setup()
    {
        var log = new System.Text.StringBuilder();
        var incorrect = AssetDatabase.LoadAssetAtPath<AudioClip>(IncorrectPath);
        if (incorrect == null) log.AppendLine("Missing " + IncorrectPath + " (wrong-choice voice not set).");

        var rooms = Object.FindObjectsByType<ArtifactRoom>(FindObjectsInactive.Include);
        var correctVoice = AssetDatabase.LoadAssetAtPath<AudioClip>(CorrectPath);
        if (correctVoice == null) log.AppendLine("Missing " + CorrectPath + " (correct-choice voice not set).");
        foreach (var room in rooms)
        {
            var so = new SerializedObject(room);
            if (incorrect != null) so.FindProperty("tryAgainClip").objectReferenceValue = incorrect;
            if (correctVoice != null) so.FindProperty("encouragementClip").objectReferenceValue = correctVoice;
            so.ApplyModifiedProperties();
            log.AppendLine($"{room.name}: wrong -> \"{(incorrect != null ? incorrect.name : "-")}\", " +
                           $"correct -> \"{(correctVoice != null ? correctVoice.name : "-")}\"");
        }

        var narrator = Object.FindAnyObjectByType<MuseumNarrator>(FindObjectsInactive.Include);
        var shortIntro = AssetDatabase.LoadAssetAtPath<AudioClip>(ShortRoomIntroPath);
        if (narrator != null)
        {
            var so = new SerializedObject(narrator);
            so.FindProperty("shortRoomIntroClip").objectReferenceValue = shortIntro;
            var choosePrompt = FindNarration(ChoosePromptName);
            so.FindProperty("choosePromptClip").objectReferenceValue = choosePrompt;
            int controlsRooms = so.FindProperty("controlsIntroRooms").intValue;
            so.ApplyModifiedProperties();
            log.AppendLine("Room 1: full room intro (controls).");
            log.AppendLine(shortIntro != null ? $"Rooms 2-{controlsRooms}: \"{shortIntro.name}\" (controls, short); also the idle reminder."
                                              : "Missing " + ShortRoomIntroPath + " (full room intro instead).");
            log.AppendLine(choosePrompt != null ? $"Rooms {controlsRooms + 1}-5: \"{choosePrompt.name}\" (no controls)."
                                                : $"No \"{ChoosePromptName}\" in Assets/Audio/Narration/Game (rooms {controlsRooms + 1}-5 get the short intro).");
        }

        var nav = Object.FindAnyObjectByType<GuidedNavigation>(FindObjectsInactive.Include);
        if (nav != null)
        {
            var so = new SerializedObject(nav);
            so.FindProperty("teleportSound").boolValue = false; // the nextRoomClip voiceover replaces it
            so.FindProperty("teleportClip").objectReferenceValue = null; // -> gentle arrival chime
            so.FindProperty("teleportVolume").floatValue = 0.25f;
            var nextRoom = AssetDatabase.LoadAssetAtPath<AudioClip>(NextRoomPath);
            so.FindProperty("nextRoomClip").objectReferenceValue = nextRoom;
            // Own version for the first story (supervisor feedback 25 Nov), once recorded.
            var firstRoom = FindNarration(FirstRoomName);
            if (firstRoom != null) so.FindProperty("firstRoomClip").objectReferenceValue = firstRoom;
            log.AppendLine(firstRoom != null ? $"Before the teleport to the first story: \"{firstRoom.name}\"."
                                             : $"No \"{FirstRoomName}\" in Assets/Audio/Narration/Game yet (first story: the normal voiceover).");
            so.ApplyModifiedProperties();
            log.AppendLine("Teleport: arrival chime off (the voiceover before each teleport replaces it).");
            log.AppendLine(nextRoom != null ? $"Before every automatic teleport: \"{nextRoom.name}\"."
                                            : "Missing " + NextRoomPath + " (no voice before teleports).");
        }
        else log.AppendLine("No GuidedNavigation in the scene.");

        if (rooms.Length > 0) EditorSceneManager.MarkSceneDirty(rooms[0].gameObject.scene);
        Debug.Log("[Set Up Feedback Sounds]\n" + log);
        EditorUtility.DisplayDialog("Set Up Feedback Sounds", log + "\nSave the scene to keep the changes.", "OK");
    }
}
