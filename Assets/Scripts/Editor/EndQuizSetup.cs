using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// MED5 > Set Up End Quiz: puts EndQuiz on the Museum root (if missing) and assigns the recorded clips from
// Assets/Audio/Narration/Quiz:
//   "Outro" -> outro (end of the game),
//   <artifact folder>/"... rigtig ..." -> true version, "... forkert ..." -> false version, "... slutning ..." -> ending
//   (folder per question = EndQuiz question's Artifact field: Uroksen, Hvalfanger, Egtvedpigen, Guldhornene, Struensee),
//   "Quiztid" -> before every question, "Husk knapperne" -> button reminder after every statement,
//   "Plus point" -> after a correct answer, "Point 0" ... "Point 5000" -> the score said at the end.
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

        Assign(so.FindProperty("outroClip"), "Outro", r => !r.Contains('/') && FileName(r).StartsWith("outro"));
        // Supervisor feedback 25 Nov (Docs/Lydfiler feedback 25 nov.md):
        Assign(so.FindProperty("questionIntroClip"), "Quiztid",
               r => !r.Contains('/') && FileName(r).StartsWith("quiztid"));
        Assign(so.FindProperty("answerReminderClip"), "Husk knapperne",
               r => !r.Contains('/') && FileName(r).StartsWith("husk knapperne"));
        Assign(so.FindProperty("pointsGainedClip"), "Plus point",
               r => !r.Contains('/') && FileName(r).StartsWith("plus point"));
        // "Point 0" ... "Point 5000" -> score clip [points / pointsPerCorrect].
        var scoreClips = so.FindProperty("scoreClips");
        int perCorrect = Mathf.Max(1, so.FindProperty("pointsPerCorrect").intValue);
        scoreClips.arraySize = Mathf.Max(scoreClips.arraySize, so.FindProperty("artifactQuestions").arraySize + 1);
        var pointFile = new Regex(@"^point (\d+)");
        foreach (var c in clips.Where(c => !c.rel.Contains('/')))
        {
            var m = pointFile.Match(FileName(c.rel));
            if (!m.Success) continue;
            int points = int.Parse(m.Groups[1].Value);
            if (points % perCorrect != 0 || points / perCorrect >= scoreClips.arraySize)
            {
                log.AppendLine($"Skipped {c.clip.name}: {points} isn't 0..{(scoreClips.arraySize - 1) * perCorrect} in steps of {perCorrect}.");
                continue;
            }
            scoreClips.GetArrayElementAtIndex(points / perCorrect).objectReferenceValue = c.clip;
            log.AppendLine($"Score {points}: {c.clip.name}");
        }
        for (int i = 0; i < scoreClips.arraySize; i++)
            if (scoreClips.GetArrayElementAtIndex(i).objectReferenceValue == null)
                missing.Add($"Point {i * perCorrect}");
        var correctVoice = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Narration/Game/Det var korrekt.mp3");
        so.FindProperty("correctAnswerClip").objectReferenceValue = correctVoice;
        log.AppendLine(correctVoice != null ? "Correct answer: Det var korrekt" : "Missing Narration/Game/Det var korrekt.mp3");
        var wrongVoice = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Narration/Game/Incorrect.mp3");
        so.FindProperty("wrongAnswerClip").objectReferenceValue = wrongVoice;
        log.AppendLine(wrongVoice != null ? "Wrong answer: Incorrect" : "Missing Narration/Game/Incorrect.mp3");
        var questions = so.FindProperty("artifactQuestions");
        // Texts (question / true / false) from the code (EndQuiz.DefaultStatements = Docs/Quiz manuskript.md), so the
        // scene's log texts match the recordings. Is True stays as set in the scene.
        foreach (var d in EndQuiz.DefaultStatements())
        {
            for (int i = 0; i < questions.arraySize; i++)
            {
                var q = questions.GetArrayElementAtIndex(i);
                if (!string.Equals(q.FindPropertyRelative("artifact").stringValue.Trim(), d.artifact,
                                   System.StringComparison.OrdinalIgnoreCase)) continue;
                bool changed = q.FindPropertyRelative("falseText").stringValue != d.falseText
                               || q.FindPropertyRelative("trueText").stringValue != d.trueText
                               || q.FindPropertyRelative("question").stringValue != d.question;
                q.FindPropertyRelative("question").stringValue = d.question;
                q.FindPropertyRelative("trueText").stringValue = d.trueText;
                q.FindPropertyRelative("falseText").stringValue = d.falseText;
                if (changed) log.AppendLine($"Texts updated: {d.artifact} (false: \"{d.falseText}\")");
            }
        }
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
