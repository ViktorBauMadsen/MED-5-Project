using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// MED5 > Set Up Controls + Tutorial: adds MuseumControls (one-button input + haptic patterns) and
// ControllerTutorial to the Museum root, so their settings can be tuned in the Inspector. Safe to run again.
// (MuseumControls is also added automatically at runtime if it's missing, with default settings.)
public static class ControlsSetup
{
    [MenuItem("MED5/Set Up Controls + Tutorial")]
    static void Setup()
    {
        var museum = GameObject.Find("Museum");
        if (museum == null)
        {
            EditorUtility.DisplayDialog("Set Up Controls", "No 'Museum' object in the scene.", "OK");
            return;
        }

        var log = new System.Text.StringBuilder();
        if (museum.GetComponent<MuseumControls>() == null)
        {
            Undo.AddComponent<MuseumControls>(museum);
            log.AppendLine("Added MuseumControls (main button = trigger or grip, haptic patterns).");
        }
        else log.AppendLine("MuseumControls already there.");

        if (museum.GetComponent<ControllerTutorial>() == null)
        {
            Undo.AddComponent<ControllerTutorial>(museum);
            log.AppendLine("Added ControllerTutorial (practice object after the game intro).");
        }
        else log.AppendLine("ControllerTutorial already there.");

        EditorSceneManager.MarkSceneDirty(museum.scene);
        Debug.Log("[Set Up Controls + Tutorial]\n" + log);
        EditorUtility.DisplayDialog("Set Up Controls + Tutorial", log + "\nSave the scene to keep the changes.", "OK");
    }
}
