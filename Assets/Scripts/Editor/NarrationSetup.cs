using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// MED5 > Set Up Grabbing + Narration:
// - turns every artifact into an XRGrabInteractable (picked up with grip, snapped back by ArtifactRoom on release)
// - adds a MuseumNarrator to the Museum root with "Introduktion til spil" + "Room intro"
// - assigns each room's "<artifact> Intro / Korrekt / Falsk" clips from Assets/Audio/Narration/Artifacts/<artifact>
// Safe to run again.
public static class NarrationSetup
{
    const string ClipFolder = "Assets/Audio/Narration";
    const string IntroFolder = ClipFolder + "/Artifacts"; // Artifacts/<artifact>: intro + Korrekt + Falsk
    const string OldIntroFolder = ClipFolder + "/old intros";

    // Artifact name (as in ArtifactRoom) -> start of its clip file names.
    static readonly (string artifact, string clipKey)[] ClipKeys =
    {
        ("Uroksen fra Vig", "uroksen"),
        ("Hvalfangerdragten", "hvalfanger"),
        ("Egtvedpigen", "egtvedpigen"),
        ("Guldhornene", "guldhornene"),
        ("Struensee øksen", "struense"), // matches "Struensee ..." and the new "Struense audio intro"
    };

    [MenuItem("MED5/Set Up Grabbing + Narration")]
    static void Setup()
    {
        var log = new System.Text.StringBuilder();
        // Skips "old intros"; artifact intros come only from the "Artifacts" folder.
        var clips = AssetDatabase.FindAssets("t:AudioClip", new[] { ClipFolder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(p => !p.StartsWith(OldIntroFolder + "/"))
            .Select(p => (path: p, name: Path.GetFileNameWithoutExtension(p).ToLowerInvariant(), clip: AssetDatabase.LoadAssetAtPath<AudioClip>(p)))
            .ToArray();
        AudioClip Find(string start, string contains) =>
            clips.FirstOrDefault(c => c.name.StartsWith(start) && (contains == null || c.name.Contains(contains))
                                      && (contains != "intro" || c.path.StartsWith(IntroFolder + "/"))).clip;

        // Narrator on the museum root.
        var museum = GameObject.Find("Museum");
        if (museum == null)
        {
            EditorUtility.DisplayDialog("Set Up Narration", "No 'Museum' object in the scene.", "OK");
            return;
        }
        var narrator = museum.GetComponent<MuseumNarrator>();
        if (narrator == null)
            narrator = Undo.AddComponent<MuseumNarrator>(museum);
        var nso = new SerializedObject(narrator);
        nso.FindProperty("gameIntroClip").objectReferenceValue = Find("introduktion til spil", null);
        nso.FindProperty("roomIntroClip").objectReferenceValue = Find("room intro", null);
        nso.ApplyModifiedProperties();
        log.AppendLine($"Narrator: game intro = {Name(nso, "gameIntroClip")}, room intro = {Name(nso, "roomIntroClip")}");

        foreach (var room in Object.FindObjectsByType<ArtifactRoom>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                     .OrderBy(r => r.name))
        {
            var so = new SerializedObject(room);
            string artifactName = so.FindProperty("artifactName").stringValue;

            foreach (var prop in new[] { "artifactA", "artifactB" })
            {
                var p = so.FindProperty(prop);
                var grab = MakeGrabbable(p.objectReferenceValue as XRBaseInteractable);
                if (grab != null)
                    p.objectReferenceValue = grab;
            }

            var key = ClipKeys.FirstOrDefault(k => k.artifact == artifactName).clipKey;
            if (key != null)
            {
                so.FindProperty("artifactIntroClip").objectReferenceValue = Find(key, "intro");
                so.FindProperty("realClip").objectReferenceValue = Find(key, "korrekt");
                so.FindProperty("fakeClip").objectReferenceValue = Find(key, "falsk");
            }
            so.ApplyModifiedProperties();
            log.AppendLine($"{room.name} ({artifactName}): intro = {Name(so, "artifactIntroClip")}, " +
                           $"real = {Name(so, "realClip")}, fake = {Name(so, "fakeClip")}");
        }

        EditorSceneManager.MarkSceneDirty(museum.scene);
        Debug.Log("[Set Up Grabbing + Narration]\n" + log);
        EditorUtility.DisplayDialog("Set Up Grabbing + Narration", log.ToString(), "OK");
    }

    static string Name(SerializedObject so, string prop)
    {
        var o = so.FindProperty(prop).objectReferenceValue;
        return o != null ? o.name : "MISSING";
    }

    // Replaces an XRSimpleInteractable with an XRGrabInteractable on the same object.
    static XRGrabInteractable MakeGrabbable(XRBaseInteractable interactable)
    {
        if (interactable == null)
            return null;
        if (interactable is XRGrabInteractable existing)
            return existing;

        var go = interactable.gameObject;
        Undo.DestroyObjectImmediate(interactable);

        var body = go.GetComponent<Rigidbody>();
        if (body == null)
            body = Undo.AddComponent<Rigidbody>(go);
        Undo.RecordObject(body, "Make Grabbable");
        body.isKinematic = true; // stays on the pedestal; never falls or gets knocked off
        body.useGravity = false;

        var grab = Undo.AddComponent<XRGrabInteractable>(go);
        grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
        grab.throwOnDetach = false;
        grab.useDynamicAttach = true; // held where the hand touched it
        grab.retainTransformParent = true;
        return grab;
    }
}
