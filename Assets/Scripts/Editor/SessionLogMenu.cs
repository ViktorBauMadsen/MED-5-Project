using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// MED5 > Open Log Folder: the session logs written by SessionLogger in the Editor / PC build.
// (On the Quest they are in /sdcard/Android/data/<package name>/files/Logs.)
// MED5 > Add Session Logger: puts the SessionLogger on the Museum root, so participant ID / group / note can be set
// in the inspector (without it, one is added automatically at Play with empty fields). Save the scene afterwards.
public static class SessionLogMenu
{
    [MenuItem("MED5/Open Log Folder")]
    static void OpenLogFolder()
    {
        Directory.CreateDirectory(SessionLogger.LogFolder);
        EditorUtility.RevealInFinder(SessionLogger.LogFolder + Path.DirectorySeparatorChar);
    }

    [MenuItem("MED5/Add Session Logger")]
    static void AddLogger()
    {
        var existing = Object.FindAnyObjectByType<SessionLogger>(FindObjectsInactive.Include);
        if (existing != null)
        {
            Selection.activeObject = existing;
            EditorUtility.DisplayDialog("Add Session Logger", $"The scene already has a SessionLogger (on {existing.name}).", "OK");
            return;
        }
        var narrator = Object.FindAnyObjectByType<MuseumNarrator>(FindObjectsInactive.Include);
        if (narrator == null)
        {
            EditorUtility.DisplayDialog("Add Session Logger", "No MuseumNarrator (Museum root) in the open scene.", "OK");
            return;
        }
        var logger = Undo.AddComponent<SessionLogger>(narrator.gameObject);
        Selection.activeObject = logger;
        EditorSceneManager.MarkSceneDirty(narrator.gameObject.scene);
        EditorUtility.DisplayDialog("Add Session Logger",
            $"SessionLogger added to {narrator.name}. Set participant ID / group in the inspector if you want, then save the scene.", "OK");
    }
}
