using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// MED5 > Set Up End Quiz: puts EndQuiz on the Museum root (if missing) and assigns the recorded clips from
// Assets/Audio/Narration/Final Quiz:
//   "Intro til sidste spørgerunde" -> intro, "Outro" -> outro,
//   <artifact folder>/"... rigtig ..." -> true version, "... forkert ..." -> false version, "... slutning ..." -> ending
//   (folder per question = EndQuiz question's Artifact field: Uroksen, Hvalfanger, Egtvedpigen, Guldhornene, Struensee).
// Clips that aren't found are left as they are (empty = the facilitator reads that part aloud).
// Safe to run again whenever new recordings are added. Save the scene afterwards.
public static class EndQuizSetup
{
    const string Folder = "Assets/Audio/Narration/Final Quiz";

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
        if (!AssetDatabase.IsValidFolder(Folder))
        {
            EditorUtility.DisplayDialog("Set Up End Quiz", $"No folder {Folder}.", "OK");
            return;
        }

        // Every clip in the folder, with its path relative to the folder (lower case).
        var clips = AssetDatabase.FindAssets("t:AudioClip", new[] { Folder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Select(p => (rel: p.Substring(Folder.Length + 1).ToLowerInvariant(), clip: AssetDatabase.LoadAssetAtPath<AudioClip>(p)))
            .Where(c => c.clip != null)
            .ToList();

        var so = new SerializedObject(quiz);
        var missing = new List<string>();
        void Assign(SerializedProperty prop, string label, System.Func<string, bool> match)
        {
            var found = clips.FirstOrDefault(c => match(c.rel)).clip;
            if (found != null)
            {
                prop.objectReferenceValue = found;
                log.AppendLine($"{label}: {found.name}");
            }
            else if (prop.objectReferenceValue == null)
                missing.Add(label);
        }
        static string FileName(string rel) => rel.Substring(rel.LastIndexOf('/') + 1);

        Assign(so.FindProperty("introClip"), "Intro", r => !r.Contains('/') && FileName(r).StartsWith("intro"));
        Assign(so.FindProperty("outroClip"), "Outro", r => !r.Contains('/') && FileName(r).StartsWith("outro"));
        var correctVoice = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Narration/Det var korrekt.mp3");
        so.FindProperty("correctAnswerClip").objectReferenceValue = correctVoice;
        log.AppendLine(correctVoice != null ? "Correct answer: Det var korrekt" : "Missing Narration/Det var korrekt.mp3");
        var wrongVoice = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Narration/Incorrect.mp3");
        so.FindProperty("wrongAnswerClip").objectReferenceValue = wrongVoice;
        log.AppendLine(wrongVoice != null ? "Wrong answer: Incorrect" : "Missing Narration/Incorrect.mp3");
        var questions = so.FindProperty("artifactQuestions");
        for (int i = 0; i < questions.arraySize; i++)
        {
            var q = questions.GetArrayElementAtIndex(i);
            string folder = q.FindPropertyRelative("artifact").stringValue.Trim().ToLowerInvariant() + "/";
            string name = $"Q{i + 1} {q.FindPropertyRelative("artifact").stringValue}";
            Assign(q.FindPropertyRelative("trueClip"), name + " rigtig", r => r.StartsWith(folder) && FileName(r).Contains("rigtig"));
            Assign(q.FindPropertyRelative("falseClip"), name + " forkert", r => r.StartsWith(folder) && FileName(r).Contains("forkert"));
            Assign(q.FindPropertyRelative("endingClip"), name + " slutning", r => r.StartsWith(folder) && FileName(r).Contains("slutning"));
        }
        so.ApplyModifiedProperties();

        if (missing.Count > 0)
            log.AppendLine("Not found: " + string.Join(", ", missing));
        EditorSceneManager.MarkSceneDirty(quiz.gameObject.scene);
        Selection.activeObject = quiz;
        Debug.Log("[Set Up End Quiz]\n" + log);
        EditorUtility.DisplayDialog("Set Up End Quiz", log + "\nSave the scene to keep the changes.", "OK");
    }
}
