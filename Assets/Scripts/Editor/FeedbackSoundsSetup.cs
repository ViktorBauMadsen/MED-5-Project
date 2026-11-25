using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// MED5 > Set Up Feedback Sounds (after pilot test 1):
// - every ArtifactRoom: wrong choice -> narrator says Narration/Incorrect ("Hov, det er vidst ikke helt rigtigt")
//   after the soft wrong tone (tryAgainClip);
// - GuidedNavigation: teleport arrival chime off; the "Voiceover der fører dig til nyt rum" clip (nextRoomClip),
//   said before every automatic teleport, replaces it.
// Safe to run again. Save the scene afterwards.
public static class FeedbackSoundsSetup
{
    const string IncorrectPath = "Assets/Audio/Narration/Incorrect.mp3";
    const string NextRoomPath = "Assets/Audio/Narration/Voiceover der fører dig til nyt rum.mp3";
    const string ShortRoomIntroPath = "Assets/Audio/Narration/Vælg imellem de to genstande.mp3";

    [MenuItem("MED5/Set Up Feedback Sounds")]
    static void Setup()
    {
        var log = new System.Text.StringBuilder();
        var incorrect = AssetDatabase.LoadAssetAtPath<AudioClip>(IncorrectPath);
        if (incorrect == null) log.AppendLine("Missing " + IncorrectPath + " (wrong-choice voice not set).");

        var rooms = Object.FindObjectsByType<ArtifactRoom>(FindObjectsInactive.Include);
        foreach (var room in rooms)
        {
            if (incorrect == null) break;
            var so = new SerializedObject(room);
            so.FindProperty("tryAgainClip").objectReferenceValue = incorrect;
            so.ApplyModifiedProperties();
            log.AppendLine($"{room.name}: wrong choice -> \"{incorrect.name}\"");
        }

        var narrator = Object.FindAnyObjectByType<MuseumNarrator>(FindObjectsInactive.Include);
        var shortIntro = AssetDatabase.LoadAssetAtPath<AudioClip>(ShortRoomIntroPath);
        if (narrator != null)
        {
            var so = new SerializedObject(narrator);
            so.FindProperty("shortRoomIntroClip").objectReferenceValue = shortIntro;
            so.ApplyModifiedProperties();
            log.AppendLine(shortIntro != null ? $"Rooms 2-5: \"{shortIntro.name}\" instead of the full room intro."
                                              : "Missing " + ShortRoomIntroPath + " (full room intro in every room).");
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
