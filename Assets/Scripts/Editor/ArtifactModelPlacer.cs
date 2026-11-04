using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// MED5 > Place Artifact Models: puts each artifact's 3D model (already in the scene) on BOTH pedestals
// of its room (a copy is made for the second one). Each model becomes a child of its orb, so it keeps the
// orb's interaction, audio and hiding logic. The orb's sphere is hidden and its collider replaced by a box
// fitted to the model. ArtifactRoom tints the fake copy red. Safe to run again (reuses models already placed).
public static class ArtifactModelPlacer
{
    // Artifact name (as in ArtifactRoom) -> part of the model's object name in the scene.
    static readonly (string artifact, string modelKey)[] Models =
    {
        ("Uroksen fra Vig", "Prehistoric_Giant_Horned_Skeleton"),
        ("Hvalfangerdragten", "Hollow_Man_Suit"),
        ("Egtvedpigen", "Ancient_Fur_Lined_Hearth"),
        ("Guldhornene", "Gilded_Horns_of_Heritage"),
        ("Struensee øksen", "struensee_axe"),
    };

    const float MaxFootprint = 0.45f; // pedestal top is 0.5 x 0.5 m
    const float MaxHeight = 0.7f;

    [MenuItem("MED5/Place Artifact Models")]
    static void PlaceModels() => PlaceModels(null, "Place Artifact Models");

    // Only the Struensee room: the other rooms' models are left exactly as they are.
    [MenuItem("MED5/Place Struensee Axe Only")]
    static void PlaceStruenseeAxe() => PlaceModels("Struensee øksen", "Place Struensee Axe Only");

    // onlyArtifact = null -> every room.
    static void PlaceModels(string onlyArtifact, string title)
    {
        var log = new System.Text.StringBuilder();
        var rooms = Object.FindObjectsByType<ArtifactRoom>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (var room in rooms)
        {
            var so = new SerializedObject(room);
            string name = so.FindProperty("artifactName").stringValue;
            if (onlyArtifact != null && name != onlyArtifact)
                continue;
            var entry = Models.FirstOrDefault(m => m.artifact == name);
            if (entry.modelKey == null)
            {
                log.AppendLine($"{room.name} ({name}): no model yet, skipped.");
                continue;
            }

            Transform source = null;
            foreach (var prop in new[] { "artifactA", "artifactB" })
            {
                var orb = so.FindProperty(prop).objectReferenceValue as XRBaseInteractable;
                if (orb == null)
                {
                    log.AppendLine($"{room.name}: {prop} not assigned, skipped.");
                    continue;
                }

                var model = FindModel(entry.modelKey, orb.transform);
                if (model == null && source != null)
                    model = Duplicate(source);
                if (model == null)
                {
                    log.AppendLine($"{room.name}: no object containing '{entry.modelKey}' in the scene.");
                    break;
                }
                source = model;

                Place(model, orb);
                log.AppendLine($"{room.name}: placed {model.name} on {orb.name}.");
            }
            room.SetArtifactName(name); // re-apply labels + fake tint to the new models
        }

        if (log.Length == 0)
            log.AppendLine($"No room with artifact '{onlyArtifact}' found.");
        EditorSceneManager.MarkAllScenesDirty();
        Debug.Log($"[{title}]\n" + log);
        EditorUtility.DisplayDialog(title, log.ToString(), "OK");
    }

    // Prefer a model already under the real orb (re-run), otherwise the first match in the scene.
    static Transform FindModel(string key, Transform realOrb)
    {
        foreach (Transform child in realOrb)
            if (child.name.Contains(key))
                return child;

        return Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID)
            .Where(t => t.name.Contains(key) && (t.parent == null || !t.parent.name.Contains(key))
                        && t.GetComponentInParent<XRBaseInteractable>(true) == null) // not on another pedestal
            .OrderBy(t => t.name.Length) // "Model" before "Model (1)"
            .FirstOrDefault();
    }

    // Second copy of a model for the fake pedestal (keeps the prefab link to the FBX).
    static Transform Duplicate(Transform model)
    {
        var asset = PrefabUtility.GetCorrespondingObjectFromOriginalSource(model.gameObject);
        var copy = asset != null
            ? (GameObject)PrefabUtility.InstantiatePrefab(asset, model.gameObject.scene)
            : Object.Instantiate(model.gameObject);
        copy.name = model.name;
        Undo.RegisterCreatedObjectUndo(copy, "Place Artifact Model");
        return copy.transform;
    }

    static void Place(Transform model, XRBaseInteractable real)
    {
        var orb = real.transform;
        Undo.SetTransformParent(model, orb, "Place Artifact Model");
        Undo.RecordObject(model, "Place Artifact Model");
        model.localPosition = Vector3.zero;
        model.localRotation = Quaternion.identity;
        model.localScale = Vector3.one;

        // Scale the model to fit the pedestal.
        var b = WorldBounds(model);
        float s = Mathf.Min(MaxFootprint / b.size.x, MaxFootprint / b.size.z, MaxHeight / b.size.y);
        model.localScale = Vector3.one * s;

        // Stand it on the pedestal top (= bottom of the orb), centered on the orb.
        b = WorldBounds(model);
        float pedestalTop = orb.position.y - orb.lossyScale.y * 0.5f;
        model.position += new Vector3(orb.position.x - b.center.x, pedestalTop - b.min.y, orb.position.z - b.center.z);
        b = WorldBounds(model);

        // Models only look; the orb object keeps all interaction.
        foreach (var c in model.GetComponentsInChildren<Collider>())
            Undo.DestroyObjectImmediate(c);

        // Hide the sphere and swap its collider for a box around the model.
        var orbRenderer = orb.GetComponent<MeshRenderer>();
        if (orbRenderer != null)
        {
            Undo.RecordObject(orbRenderer, "Place Artifact Model");
            orbRenderer.enabled = false;
        }
        foreach (var c in orb.GetComponents<Collider>())
            if (!(c is BoxCollider))
                Undo.DestroyObjectImmediate(c);
        var box = orb.GetComponent<BoxCollider>();
        if (box == null)
            box = Undo.AddComponent<BoxCollider>(orb.gameObject);
        Undo.RecordObject(box, "Place Artifact Model");
        box.center = orb.InverseTransformPoint(b.center);
        var ls = orb.lossyScale;
        box.size = new Vector3(b.size.x / ls.x, b.size.y / ls.y, b.size.z / ls.z);

        // Let the interactable pick up the new collider automatically.
        var iso = new SerializedObject(real);
        var colliders = iso.FindProperty("m_Colliders");
        if (colliders != null)
        {
            colliders.ClearArray();
            iso.ApplyModifiedProperties();
        }
    }

    static Bounds WorldBounds(Transform t)
    {
        var renderers = t.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
            return new Bounds(t.position, Vector3.one * 0.1f);
        var b = renderers[0].bounds;
        foreach (var r in renderers)
            b.Encapsulate(r.bounds);
        return b;
    }
}
