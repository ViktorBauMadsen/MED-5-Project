using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// MED5 > Set Up End Quiz: puts EndQuiz on the Museum root (if missing) and assigns the recorded clips from
// Assets/Audio/Narration/Quiz by file name (any audio format):
//   "Quiz intro", "Quiz outro", "Quiz 1 spørgsmål", "Quiz 1 venstre", "Quiz 1 højre", ... "Quiz 5 højre"
// Clips that aren't found are left as they are (empty = the facilitator reads that part aloud).
// Safe to run again whenever new recordings are added. Save the scene afterwards.
public static class EndQuizSetup
{
    const string Folder = "Assets/Audio/Narration/Quiz";

    [MenuItem("MED5/Set Up End Quiz")]
    static void Setup()
    {
        var log = new System.Text.StringBuilder();
        var quiz = Object.FindAnyObjectByType<EndQuiz>(FindObjectsInactive.Include);
        if (quiz == null)
        {
            var narrator = Object.FindAnyObjectByType<MuseumNarrator>(FindObjectsInactive.Include);
            if (narrator == null)
            {
                EditorUtility.DisplayDialog("Set Up End Quiz", "No MuseumNarrator (Museum root) in the open scene.", "OK");
                return;
            }
            quiz = Undo.AddComponent<EndQuiz>(narrator.gameObject);
            log.AppendLine($"EndQuiz added to {narrator.name}.");
        }

        var clips = new Dictionary<string, AudioClip>();
        if (AssetDatabase.IsValidFolder(Folder))
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { Folder }))
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid));
                if (clip != null) clips[clip.name.Trim().ToLowerInvariant()] = clip;
            }
        else
            log.AppendLine($"No folder {Folder} yet: nothing recorded, the facilitator reads the quiz aloud.");

        var so = new SerializedObject(quiz);
        var missing = new List<string>();
        void Assign(SerializedProperty prop, string fileName)
        {
            if (clips.TryGetValue(fileName.ToLowerInvariant(), out var clip))
                prop.objectReferenceValue = clip;
            else if (prop.objectReferenceValue == null)
                missing.Add(fileName);
        }

        Assign(so.FindProperty("introClip"), "Quiz intro");
        Assign(so.FindProperty("outroClip"), "Quiz outro");
        var questions = so.FindProperty("questions");
        for (int i = 0; i < questions.arraySize; i++)
        {
            var q = questions.GetArrayElementAtIndex(i);
            Assign(q.FindPropertyRelative("questionClip"), $"Quiz {i + 1} spørgsmål");
            Assign(q.FindPropertyRelative("leftClip"), $"Quiz {i + 1} venstre");
            Assign(q.FindPropertyRelative("rightClip"), $"Quiz {i + 1} højre");
        }
        so.ApplyModifiedProperties();

        log.AppendLine($"Clips found in {Folder}: {clips.Count}.");
        if (missing.Count > 0)
            log.AppendLine("Not recorded yet: " + string.Join(", ", missing.Take(20)) + (missing.Count > 20 ? ", ..." : ""));
        EditorSceneManager.MarkSceneDirty(quiz.gameObject.scene);
        Selection.activeObject = quiz;
        Debug.Log("[Set Up End Quiz]\n" + log);
        EditorUtility.DisplayDialog("Set Up End Quiz", log + "\nSave the scene to keep the changes.", "OK");
    }
}
