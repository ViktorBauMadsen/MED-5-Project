using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

// MED5 > Optimize Heavy Models (Quest): the Meshy / Ice models had 0.7-1.9 M triangles each (Quest 2 budget is
// ~1 M for the whole frame). This makes a reduced copy of every heavy mesh used in the open scene and swaps it onto
// the scene objects (MeshFilter / SkinnedMeshRenderer / MeshCollider). Nothing else changes: same objects, transforms,
// materials and textures, and the original model files are untouched (MED5 > Restore Original Models puts them back).
// The triangle reduction runs in Blender (Tools/decimate_meshes.py) on the raw mesh data in Unity's own local space,
// so there is no FBX/glTF re-export and no unit/axis conversion that could change size or orientation.
public static class QuestModelOptimizer
{
    const string BlenderExe = @"C:\Program Files\Blender Foundation\Blender 5.1\blender.exe";
    const string ScriptPath = "Tools/decimate_meshes.py";
    const string WorkDir = "Temp/QuestMeshOpt";
    const string OutputFolder = "Assets/3D Models/Optimized (Quest)";
    const int HeavyModelTris = 150000;   // a model file above this (all its meshes in the scene together) is reduced
    const int TargetModelTris = 40000;   // ... to about this many triangles

    [MenuItem("MED5/Optimize Heavy Models (Quest)")]
    static void OptimizeMenu()
    {
        var plan = Plan(out string summary);
        if (plan.Count == 0) { EditorUtility.DisplayDialog("Optimize Heavy Models", "No heavy models in the open scene.", "OK"); return; }
        if (!EditorUtility.DisplayDialog("Optimize Heavy Models (Quest)",
                summary + "\nReduced copies go to \"" + OutputFolder + "\"; the originals are not changed.", "Optimize", "Cancel"))
            return;
        Run(plan);
    }

    // Unity -batchmode -executeMethod QuestModelOptimizer.BatchOptimize
    public static void BatchOptimize()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/PlayScene.unity");
        var plan = Plan(out string summary);
        Debug.Log("[QuestModelOptimizer] Plan:\n" + summary);
        Run(plan);
    }

    class ModelPlan { public string path; public List<Mesh> meshes = new(); public long tris; }

    static IEnumerable<Component> MeshUsers()
    {
        var scene = EditorSceneManager.GetActiveScene();
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var c in root.GetComponentsInChildren<MeshFilter>(true)) yield return c;
            foreach (var c in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) yield return c;
            foreach (var c in root.GetComponentsInChildren<MeshCollider>(true)) yield return c;
        }
    }

    static Mesh GetMesh(Component c) => c switch
    {
        MeshFilter f => f.sharedMesh,
        SkinnedMeshRenderer s => s.sharedMesh,
        MeshCollider m => m.sharedMesh,
        _ => null,
    };

    static void SetMesh(Component c, Mesh mesh)
    {
        Undo.RecordObject(c, "Optimize Heavy Models");
        switch (c)
        {
            case MeshFilter f: f.sharedMesh = mesh; break;
            case SkinnedMeshRenderer s: s.sharedMesh = mesh; break;
            case MeshCollider m: m.sharedMesh = mesh; break;
        }
        PrefabUtility.RecordPrefabInstancePropertyModifications(c);
        EditorUtility.SetDirty(c);
    }

    static long Tris(Mesh m)
    {
        long n = 0;
        for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i) / 3;
        return n;
    }

    static List<ModelPlan> Plan(out string summary)
    {
        var models = new Dictionary<string, ModelPlan>();
        foreach (var c in MeshUsers())
        {
            var mesh = GetMesh(c);
            if (mesh == null) continue;
            string path = AssetDatabase.GetAssetPath(mesh);
            if (!path.StartsWith("Assets/3D Models/") || path.StartsWith(OutputFolder)) continue;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext != ".fbx" && ext != ".glb" && ext != ".gltf") continue;
            if (!models.TryGetValue(path, out var p)) models[path] = p = new ModelPlan { path = path };
            if (!p.meshes.Contains(mesh)) { p.meshes.Add(mesh); p.tris += Tris(mesh); }
        }
        var heavy = models.Values.Where(p => p.tris > HeavyModelTris).OrderByDescending(p => p.tris).ToList();
        var sb = new StringBuilder();
        foreach (var p in heavy)
            sb.AppendLine($"{Path.GetFileName(p.path)}: {p.tris:N0} -> ~{TargetModelTris:N0} triangles");
        summary = sb.ToString();
        return heavy;
    }

    static void Run(List<ModelPlan> plan)
    {
        if (plan.Count == 0) return;
        if (!File.Exists(BlenderExe)) { Debug.LogError("[QuestModelOptimizer] Blender not found at " + BlenderExe); return; }
        if (Directory.Exists(WorkDir)) Directory.Delete(WorkDir, true);
        Directory.CreateDirectory(WorkDir);

        // 1. Write each heavy mesh (raw, Unity local space).
        var jobs = new Dictionary<string, Mesh>();
        var madeReadable = new List<ModelImporter>();
        try
        {
            int i = 0;
            foreach (var p in plan)
            {
                EditorUtility.DisplayProgressBar("Optimize Heavy Models", "Reading " + Path.GetFileName(p.path), i++ / (float)plan.Count);
                var keys = p.meshes.Select(Key).ToList(); // before a reimport recreates the mesh objects
                if (AssetImporter.GetAtPath(p.path) is ModelImporter mi && !mi.isReadable)
                {
                    mi.isReadable = true;
                    mi.SaveAndReimport();
                    madeReadable.Add(mi);
                }
                // Reimport may have recreated the mesh objects: look them up again by their asset ID.
                var reloaded = AssetDatabase.LoadAllAssetsAtPath(p.path).OfType<Mesh>().ToList();
                foreach (var key in keys)
                {
                    var mesh = reloaded.FirstOrDefault(m => Key(m) == key);
                    if (mesh == null) { Debug.LogError($"[QuestModelOptimizer] Mesh {key} not found in {p.path}, skipped."); continue; }
                    var readable = mesh.isReadable ? mesh : Object.Instantiate(mesh);
                    if (!readable.isReadable) { Debug.LogError($"[QuestModelOptimizer] Can't read {p.path} / {mesh.name}, skipped."); continue; }
                    float share = Tris(mesh) / (float)p.tris;
                    string id = "m" + jobs.Count;
                    WriteInput(Path.Combine(WorkDir, id + ".in.bin"), readable, Mathf.Max(500, Mathf.RoundToInt(TargetModelTris * share)));
                    jobs[id] = mesh;
                }
            }

            // 2. Reduce in Blender.
            EditorUtility.DisplayProgressBar("Optimize Heavy Models", "Reducing triangles in Blender (can take a few minutes)...", 0.5f);
            var psi = new ProcessStartInfo(BlenderExe,
                $"--background --factory-startup --python \"{Path.GetFullPath(ScriptPath)}\" -- \"{Path.GetFullPath(WorkDir)}\"")
            { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
            using (var proc = Process.Start(psi))
            {
                var stderr = proc.StandardError.ReadToEndAsync();
                string stdout = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit();
                var lines = string.Join("\n", stdout.Split('\n').Where(l => l.Contains("[decimate]")));
                Debug.Log("[QuestModelOptimizer] Blender:\n" + lines + (stderr.Result.Length > 0 ? "\n" + stderr.Result : ""));
            }

            // 3. Build the reduced meshes and swap them in.
            if (!AssetDatabase.IsValidFolder(OutputFolder)) AssetDatabase.CreateFolder("Assets/3D Models", "Optimized (Quest)");
            var replace = new Dictionary<Mesh, Mesh>();
            var report = new StringBuilder();
            foreach (var kv in jobs)
            {
                string outFile = Path.Combine(WorkDir, kv.Key + ".out.bin");
                var src = kv.Value;
                if (!File.Exists(outFile)) { report.AppendLine($"FAILED {src.name} (kept original)"); continue; }
                var low = ReadOutput(outFile, src);
                string folder = OutputFolder + "/" + Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(src));
                if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(OutputFolder, Path.GetFileName(folder));
                // glb meshes can have an empty name; fall back to the model file name + job id.
                string baseName = string.IsNullOrWhiteSpace(src.name) ? Path.GetFileName(folder) + "_" + kv.Key : src.name;
                if (string.IsNullOrWhiteSpace(src.name)) low.name = baseName + " (Quest)";
                string assetPath = folder + "/" + Sanitize(baseName) + ".asset";
                AssetDatabase.DeleteAsset(assetPath);
                AssetDatabase.CreateAsset(low, assetPath);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(src, out string guid, out long localId);
                var imp = AssetImporter.GetAtPath(assetPath);
                imp.userData = guid + ":" + localId; // for Restore Original Models
                imp.SaveAndReimport();
                low = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
                replace[src] = low;
                Vector3 a = src.bounds.size, b = low.bounds.size;
                report.AppendLine($"{src.name}: {Tris(src):N0} -> {Tris(low):N0} tris, size {a.x:F3} x {a.y:F3} x {a.z:F3} -> {b.x:F3} x {b.y:F3} x {b.z:F3}");
            }

            int swapped = SwapMeshes(replace);
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            if (Application.isBatchMode) EditorSceneManager.SaveOpenScenes();
            Debug.Log($"[QuestModelOptimizer] Swapped {swapped} components.\n" + report);
            if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("Optimize Heavy Models", report + $"\nSwapped on {swapped} components. Save the scene to keep it.", "OK");
        }
        finally
        {
            EditorUtility.ClearProgressBar();
            foreach (var mi in madeReadable) { mi.isReadable = false; mi.SaveAndReimport(); }
        }
    }

    // Asset GUID + local file ID: stable across reimports (unlike the Mesh object) and unique even when names are empty.
    static string Key(Mesh m) =>
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(m, out string guid, out long id) ? guid + ":" + id : "unsaved:" + m.name;

    static int SwapMeshes(Dictionary<Mesh, Mesh> replace)
    {
        var byKey = new Dictionary<string, Mesh>();
        foreach (var kv in replace) byKey[Key(kv.Key)] = kv.Value;
        int n = 0;
        foreach (var c in MeshUsers())
        {
            var m = GetMesh(c);
            if (m == null) continue;
            if (byKey.TryGetValue(Key(m), out var low)) { SetMesh(c, low); n++; }
        }
        return n;
    }

    [MenuItem("MED5/Restore Original Models (undo Quest optimize)")]
    static void Restore()
    {
        int n = 0;
        foreach (var c in MeshUsers())
        {
            var m = GetMesh(c);
            if (m == null) continue;
            string path = AssetDatabase.GetAssetPath(m);
            if (!path.StartsWith(OutputFolder)) continue;
            var parts = AssetImporter.GetAtPath(path).userData.Split(':');
            if (parts.Length != 2) continue;
            var original = AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(parts[0])).OfType<Mesh>()
                .FirstOrDefault(o => AssetDatabase.TryGetGUIDAndLocalFileIdentifier(o, out _, out long id) && id.ToString() == parts[1]);
            if (original == null) { Debug.LogWarning("[QuestModelOptimizer] Original not found for " + path); continue; }
            SetMesh(c, original);
            n++;
        }
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorUtility.DisplayDialog("Restore Original Models", $"Restored {n} components. Save the scene to keep it.", "OK");
    }

    static string Sanitize(string s) => string.Concat(s.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));

    static void WriteInput(string file, Mesh m, int targetTris)
    {
        var pos = m.vertices;
        var nrm = m.normals;
        if (nrm == null || nrm.Length != pos.Length)
        {
            var copy = Object.Instantiate(m);
            copy.RecalculateNormals();
            nrm = copy.normals;
        }
        var uv = m.uv;
        bool hasUV = uv != null && uv.Length == pos.Length;
        using var w = new BinaryWriter(File.Create(file));
        w.Write(targetTris); w.Write(pos.Length); w.Write(hasUV ? 1 : 0); w.Write(m.subMeshCount);
        for (int s = 0; s < m.subMeshCount; s++)
        {
            var idx = m.GetTriangles(s);
            w.Write(idx.Length);
            foreach (var i in idx) w.Write(i);
        }
        foreach (var v in pos) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        foreach (var v in nrm) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        if (hasUV) foreach (var v in uv) { w.Write(v.x); w.Write(v.y); }
    }

    static Mesh ReadOutput(string file, Mesh src)
    {
        using var r = new BinaryReader(File.OpenRead(file));
        int n = r.ReadInt32();
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>();
        var lookup = new Dictionary<(Vector3, Vector3, Vector2), int>();
        var subs = new List<int>[Mathf.Max(1, src.subMeshCount)];
        for (int s = 0; s < subs.Length; s++) subs[s] = new List<int>();
        for (int t = 0; t < n; t++)
        {
            int sub = Mathf.Clamp(r.ReadInt32(), 0, subs.Length - 1);
            for (int k = 0; k < 3; k++)
            {
                var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var nr = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                var uv = new Vector2(r.ReadSingle(), r.ReadSingle());
                var key = (p, nr, uv);
                if (!lookup.TryGetValue(key, out int vi))
                {
                    vi = verts.Count; lookup[key] = vi;
                    verts.Add(p); norms.Add(nr.normalized); uvs.Add(uv);
                }
                subs[sub].Add(vi);
            }
        }
        var mesh = new Mesh { name = src.name + " (Quest)" };
        mesh.indexFormat = verts.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);
        mesh.subMeshCount = subs.Length;
        for (int s = 0; s < subs.Length; s++) mesh.SetTriangles(subs[s], s);
        mesh.RecalculateTangents(); // for normal maps
        mesh.RecalculateBounds();
        mesh.UploadMeshData(false);
        return mesh;
    }
}
