using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// MED5 > Move Museum To New Area: moves the museum's rooms into the domes of the MED5_Map_Objects area
// (Area_1..5 = Room_1..5, Area_6 = empty final room; Room_0_Start is switched off). The Museum root is placed at Area_1's center, facing Area_2, so the
// guided path (root's local Z) runs along the new floor strip and through the tunnels.
// Each room keeps its display, doors and ArtifactRoom logic; the old placeholder floors, walls and carpet
// are switched off (not deleted). Doors move to each dome's exit, displays right in front of them.
// The player rig is moved to the start dome. Safe to run again.
public static class MuseumAreaMover
{
    const string MapName = "MED5_Map_Objects";
    const string MuseumName = "Museum";
    const float DisplayBackFromDoor = 0.45f; // as in the builder: half wall + gap + half pedestal

    [MenuItem("MED5/Move Museum To New Area")]
    static void Move()
    {
        // Accept renamed copies such as "MED5_Map_Objects (1)" (only active ones).
        var map = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
            .Where(t => t.name.StartsWith(MapName))
            .OrderBy(t => t.parent == null ? 0 : 1)
            .Select(t => t.gameObject).FirstOrDefault();
        var museum = GameObject.Find(MuseumName);
        if (map == null || museum == null)
        {
            EditorUtility.DisplayDialog("Move Museum", $"Need both '{MapName}' and '{MuseumName}' in the scene.", "OK");
            return;
        }

        // The map must not sit inside the museum, or moving the museum would drag the map along.
        if (map.transform.IsChildOf(museum.transform))
        {
            var mapRoot = map.transform;
            while (mapRoot.parent != museum.transform) mapRoot = mapRoot.parent;
            Undo.SetTransformParent(mapRoot, null, "Move Museum");
            Debug.Log($"[Move Museum] Moved '{mapRoot.name}' out of '{MuseumName}' (it would have moved with it).");
        }

        var parts = map.GetComponentsInChildren<Transform>(true);
        var areas = Enumerable.Range(1, 6).Select(i => parts.FirstOrDefault(t => t.name == $"Area_{i}")).ToArray();
        if (areas.Any(a => a == null))
        {
            EditorUtility.DisplayDialog("Move Museum", "Could not find Area_1..Area_6 inside the map.", "OK");
            return;
        }

        var bounds = areas.Select(Bounds).ToArray();
        var floor = parts.FirstOrDefault(t => t.name == "Floor");
        float floorY = floor != null ? Bounds(floor).max.y : bounds[0].min.y;

        var forward = bounds[1].center - bounds[0].center;
        forward.y = 0f;
        forward.Normalize();
        var origin = new Vector3(bounds[0].center.x, floorY, bounds[0].center.z);

        Undo.RecordObject(museum.transform, "Move Museum");
        museum.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(forward, Vector3.up));

        // The domes have no colliders on import; the player needs at least the floor to stand on.
        foreach (var mf in map.GetComponentsInChildren<MeshFilter>(true))
            if (mf.GetComponent<Collider>() == null)
                Undo.AddComponent<MeshCollider>(mf.gameObject);

        float lastZ = 0f, lastHalf = 0f, firstHalf = 0f;
        // No start room any more: Area_1..5 = Room_1..5, Area_6 = the (for now empty) final room.
        // The player starts in Area_1, i.e. directly in Room_1.
        var startRoom = museum.transform.Find("Room_0_Start");
        if (startRoom != null)
            SetActive(startRoom.gameObject, false);

        for (int i = 0; i < 6; i++)
        {
            var room = i < 5 ? museum.transform.Find($"Room_{i + 1}") : null;

            float z = Vector3.Dot(bounds[i].center - origin, forward);
            float sideways = Vector3.Dot(bounds[i].center - origin, Vector3.Cross(Vector3.up, forward));
            if (Mathf.Abs(sideways) > 0.5f)
                Debug.LogWarning($"[Move Museum] Area_{i + 1} is {sideways:F2} m off the straight path from Area_1 to Area_2; " +
                                 "the guided path is a straight line, so the player may walk into its wall.");
            var ext = bounds[i].extents;
            float half = Mathf.Abs(ext.x * forward.x) + Mathf.Abs(ext.z * forward.z); // dome radius along the path
            if (i == 0) firstHalf = half;
            lastZ = z; lastHalf = half;
            if (room == null)
                continue;

            Undo.RecordObject(room, "Move Museum");
            room.localPosition = new Vector3(0f, 0f, z);
            room.localRotation = Quaternion.identity;

            HideChild(room, "Floor");
            HideChild(room, "Wall_Left");
            HideChild(room, "Wall_Right");
            HideChild(room, "Wall_Back");

            var front = room.Find("Wall_Front");
            if (front != null)
            {
                var door = front.Find("Door");
                if (door == null)
                    SetActive(front.gameObject, false); // solid end wall: the dome closes the room
                else
                {
                    Undo.RecordObject(front, "Move Museum");
                    front.localPosition = new Vector3(front.localPosition.x, front.localPosition.y, half);
                    // Keep only the door (and the Doorway marker); the tunnel is the doorway now.
                    HideChild(front, "Left");
                    HideChild(front, "Right");
                    HideChild(front, "Lintel");
                    foreach (var c in front.GetComponents<Renderer>()) { Undo.RecordObject(c, "Move Museum"); c.enabled = false; }
                    foreach (var c in front.GetComponents<Collider>()) { Undo.RecordObject(c, "Move Museum"); c.enabled = false; }
                }
            }

            var display = room.Find("Display");
            if (display != null)
            {
                Undo.RecordObject(display, "Move Museum");
                display.localPosition = new Vector3(0f, 0f, half - DisplayBackFromDoor);
            }
        }

        HideChild(museum.transform, "Path_Carpet"); // the new Floor strip replaces it

        var guided = museum.GetComponent<GuidedNavigation>();
        if (guided != null)
        {
            var so = new SerializedObject(guided);
            so.FindProperty("laneGizmoZRange").vector2Value = new Vector2(-firstHalf, lastZ + lastHalf);
            so.ApplyModifiedProperties();
        }

        var rig = Object.FindFirstObjectByType<XROrigin>();
        if (rig != null)
        {
            Undo.RecordObject(rig.transform, "Move Museum");
            rig.transform.SetPositionAndRotation(origin, museum.transform.rotation);
        }

        EditorSceneManager.MarkSceneDirty(museum.scene);
        Selection.activeGameObject = museum;
        Debug.Log($"[Move Museum] Moved to {MapName}: start {origin}, facing {forward}.");
    }

    static void HideChild(Transform parent, string name)
    {
        var t = parent.Find(name);
        if (t != null)
            SetActive(t.gameObject, false);
    }

    static void SetActive(GameObject go, bool active)
    {
        Undo.RecordObject(go, "Move Museum");
        go.SetActive(active);
    }

    static Bounds Bounds(Transform t)
    {
        var renderers = t.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return new Bounds(t.position, Vector3.zero);
        var b = renderers[0].bounds;
        foreach (var r in renderers)
            b.Encapsulate(r.bounds);
        return b;
    }
}
