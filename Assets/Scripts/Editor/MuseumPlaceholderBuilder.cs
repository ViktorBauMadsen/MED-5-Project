using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// Builds a placeholder museum layout in the open scene: 6 rooms in a row along +Z
// (Room_0 = start area, Room_1..5 = artifact rooms), connected by doorways.
// Each artifact room gets a "Display": two pedestals side by side ACROSS the path, each with a selectable
// sphere on top (real/fake artifact placeholders). The display blocks the path, so a blind player walking
// forward always ends up right in front of the artifacts (left hand = A, right hand = B). Choosing the real
// one hides the display and opens the door to the next room (ArtifactRoom component).
// Run via the menu: MED5 > Build Placeholder Museum
public static class MuseumPlaceholderBuilder
{
    const string RootName = "Museum";
    const string MaterialFolder = "Assets/Materials/Placeholders";

    const int RoomCount = 6;
    const float RoomWidth = 8f;      // X
    const float RoomLength = 8f;     // Z
    const float WallHeight = 3f;
    const float WallThickness = 0.2f;
    const float FloorThickness = 0.1f;
    const float DoorWidth = 1.5f;
    const float DoorHeight = 2.2f;

    // The two pedestals stand side by side across the path, right in front of the room's exit door (A left, B right).
    // Together they are wider than the guided lane (+ ~0.1 m body radius), so the player can't walk past them,
    // and both artifacts end up within easy reach in front of the player (sides at ±0.9 m needed too much reaching).
    // A lower divider fills the gap between them: the rig's body is only 0.2 m wide and can step up 0.5 m.
    const float PedestalOffsetX = 0.4f;     // each pedestal's distance from the path's center line
    const float DisplayGapToDoor = 0.1f;    // space between the pedestals' back and the front wall
    const float DividerHeight = 0.8f;
    const float LaneHalfWidth = 0.4f;
    const float CarpetWidth = 1f;
    const float PedestalSize = 0.5f;
    const float PedestalHeight = 1f;
    const float ArtifactDiameter = 0.3f;

    // Which artifact is the real one in Room_1..5. Can be changed per room afterwards on its ArtifactRoom component.
    static readonly ArtifactRoom.Choice[] CorrectPattern =
    {
        ArtifactRoom.Choice.B, ArtifactRoom.Choice.A, ArtifactRoom.Choice.A, ArtifactRoom.Choice.B, ArtifactRoom.Choice.A
    };

    // Nationalmuseet artifacts for Room_1..5, in order.
    static readonly string[] ArtifactNames =
    {
        "Uroksen fra Vig", "Hvalfangerdragten", "Egtvedpigen", "Guldhornene", "Struensee øksen"
    };

    [MenuItem("MED5/Build Placeholder Museum")]
    static void Build()
    {
        var existing = GameObject.Find(RootName);
        if (existing != null)
        {
            if (!EditorUtility.DisplayDialog("Rebuild museum?",
                    $"A '{RootName}' object already exists in the scene. Delete it and build a new one?",
                    "Rebuild", "Cancel"))
                return;
            Undo.DestroyObjectImmediate(existing);
        }

        var floorMat = GetOrCreateMaterial("Floor", new Color(0.35f, 0.33f, 0.3f));
        var wallMat = GetOrCreateMaterial("Wall", new Color(0.85f, 0.83f, 0.78f));
        var pedestalMat = GetOrCreateMaterial("Pedestal", new Color(0.2f, 0.2f, 0.22f));
        var artifactMat = GetOrCreateMaterial("Artifact", new Color(0.85f, 0.65f, 0.2f));
        var doorMat = GetOrCreateMaterial("Door", new Color(0.4f, 0.25f, 0.15f));
        var carpetMat = GetOrCreateMaterial("Carpet", new Color(0.45f, 0.08f, 0.1f));

        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Build Placeholder Museum");

        // Guided path along the root's local Z axis, through every doorway.
        float pathStartZ = -RoomLength / 2f;
        float pathEndZ = (RoomCount - 0.5f) * RoomLength;
        var guided = root.AddComponent<GuidedNavigation>();
        var guidedSo = new SerializedObject(guided);
        guidedSo.FindProperty("laneHalfWidth").floatValue = LaneHalfWidth;
        guidedSo.FindProperty("laneGizmoZRange").vector2Value = new Vector2(pathStartZ, pathEndZ);
        guidedSo.ApplyModifiedPropertiesWithoutUndo();

        // Visual-only carpet marking the path for sighted players (no collider, so it can't trip the player).
        var carpet = CreateBox("Path_Carpet", root.transform,
            new Vector3(0f, 0.005f, (pathStartZ + pathEndZ) / 2f),
            new Vector3(CarpetWidth, 0.01f, pathEndZ - pathStartZ), carpetMat);
        Object.DestroyImmediate(carpet.GetComponent<Collider>());

        ArtifactRoom previousRoom = null;
        for (int i = 0; i < RoomCount; i++)
        {
            string roomName = i == 0 ? "Room_0_Start" : $"Room_{i}";
            var room = new GameObject(roomName);
            room.transform.SetParent(root.transform, false);
            room.transform.localPosition = new Vector3(0f, 0f, i * RoomLength);

            // Floor (top surface at y = 0)
            CreateBox("Floor", room.transform,
                new Vector3(0f, -FloorThickness / 2f, 0f),
                new Vector3(RoomWidth, FloorThickness, RoomLength), floorMat);

            // Side walls
            float halfW = RoomWidth / 2f;
            float halfL = RoomLength / 2f;
            CreateBox("Wall_Left", room.transform,
                new Vector3(-halfW, WallHeight / 2f, 0f),
                new Vector3(WallThickness, WallHeight, RoomLength + WallThickness), wallMat);
            CreateBox("Wall_Right", room.transform,
                new Vector3(halfW, WallHeight / 2f, 0f),
                new Vector3(WallThickness, WallHeight, RoomLength + WallThickness), wallMat);

            // Back wall only for the first room; every other room shares the previous room's front wall.
            if (i == 0)
                CreateSolidWall("Wall_Back", room.transform, -halfL, wallMat);

            // Front wall: doorway into the next room, solid for the last room.
            // The start room's doorway has no door for now (to be opened by the intro later).
            GameObject door = null;
            if (i < RoomCount - 1)
                door = CreateDoorwayWall("Wall_Front", room.transform, halfL, wallMat, i > 0 ? doorMat : null);
            else
                CreateSolidWall("Wall_Front", room.transform, halfL, wallMat);

            if (i > 0)
            {
                var display = new GameObject("Display");
                display.transform.SetParent(room.transform, false);
                display.transform.localPosition = new Vector3(0f, 0f, halfL - WallThickness / 2f - DisplayGapToDoor - PedestalSize / 2f);
                var artifactA = CreatePedestal("Pedestal_A", display.transform, -PedestalOffsetX, pedestalMat, artifactMat);
                var artifactB = CreatePedestal("Pedestal_B", display.transform, PedestalOffsetX, pedestalMat, artifactMat);
                float dividerWidth = 2f * PedestalOffsetX - PedestalSize;
                if (dividerWidth > 0f)
                    CreateBox("Divider", display.transform,
                        new Vector3(0f, DividerHeight / 2f, 0f),
                        new Vector3(dividerWidth, DividerHeight, PedestalSize * 0.6f), pedestalMat);

                var artifactRoom = room.AddComponent<ArtifactRoom>();
                var so = new SerializedObject(artifactRoom);
                so.FindProperty("artifactA").objectReferenceValue = artifactA;
                so.FindProperty("artifactB").objectReferenceValue = artifactB;
                so.FindProperty("display").objectReferenceValue = display;
                so.FindProperty("correctArtifact").enumValueIndex = (int)CorrectPattern[(i - 1) % CorrectPattern.Length];
                so.FindProperty("door").objectReferenceValue = door;
                so.FindProperty("previousRoom").objectReferenceValue = previousRoom;
                so.ApplyModifiedPropertiesWithoutUndo();
                artifactRoom.SetArtifactName(ArtifactNames[(i - 1) % ArtifactNames.Length]);
                previousRoom = artifactRoom;
            }
        }

        Selection.activeGameObject = root;
        EditorSceneManager.MarkSceneDirty(root.scene);
    }

    // Applies ArtifactNames to an already-built museum (Room_1..5) without rebuilding it.
    [MenuItem("MED5/Apply Artifact Names")]
    static void ApplyArtifactNames()
    {
        var root = GameObject.Find(RootName);
        if (root == null)
        {
            EditorUtility.DisplayDialog("No museum found", $"No '{RootName}' object in the scene. Build it first.", "OK");
            return;
        }

        for (int i = 1; i < RoomCount; i++)
        {
            var room = root.transform.Find($"Room_{i}");
            var artifactRoom = room != null ? room.GetComponent<ArtifactRoom>() : null;
            if (artifactRoom == null)
                continue;

            Undo.RecordObject(artifactRoom, "Apply Artifact Names");
            foreach (var interactable in room.GetComponentsInChildren<XRSimpleInteractable>())
                Undo.RecordObject(interactable.gameObject, "Apply Artifact Names");
            artifactRoom.SetArtifactName(ArtifactNames[(i - 1) % ArtifactNames.Length]);
        }

        EditorSceneManager.MarkSceneDirty(root.scene);
    }

    static XRSimpleInteractable CreatePedestal(string name, Transform parent, float x, Material pedestalMat, Material artifactMat)
    {
        var pedestal = CreateBox(name, parent,
            new Vector3(x, PedestalHeight / 2f, 0f),
            new Vector3(PedestalSize, PedestalHeight, PedestalSize), pedestalMat);

        // Parent the artifact next to the pedestal (not under it) so it isn't affected by the pedestal's scale.
        var artifact = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        artifact.name = name.Replace("Pedestal", "Artifact");
        artifact.transform.SetParent(parent, false);
        artifact.transform.localPosition = new Vector3(x, PedestalHeight + ArtifactDiameter / 2f, 0f);
        artifact.transform.localScale = Vector3.one * ArtifactDiameter;
        artifact.GetComponent<Renderer>().sharedMaterial = artifactMat;
        artifact.transform.SetSiblingIndex(pedestal.transform.GetSiblingIndex() + 1);
        return artifact.AddComponent<XRSimpleInteractable>();
    }

    static void CreateSolidWall(string name, Transform room, float z, Material mat)
    {
        CreateBox(name, room,
            new Vector3(0f, WallHeight / 2f, z),
            new Vector3(RoomWidth, WallHeight, WallThickness), mat);
    }

    // Returns the door, or null when doorMat is null (open doorway).
    static GameObject CreateDoorwayWall(string name, Transform room, float z, Material mat, Material doorMat)
    {
        var wall = new GameObject(name);
        wall.transform.SetParent(room, false);
        wall.transform.localPosition = new Vector3(0f, 0f, z);

        float sideWidth = (RoomWidth - DoorWidth) / 2f;
        float sideX = DoorWidth / 2f + sideWidth / 2f;
        CreateBox("Left", wall.transform,
            new Vector3(-sideX, WallHeight / 2f, 0f),
            new Vector3(sideWidth, WallHeight, WallThickness), mat);
        CreateBox("Right", wall.transform,
            new Vector3(sideX, WallHeight / 2f, 0f),
            new Vector3(sideWidth, WallHeight, WallThickness), mat);
        CreateBox("Lintel", wall.transform,
            new Vector3(0f, (DoorHeight + WallHeight) / 2f, 0f),
            new Vector3(DoorWidth, WallHeight - DoorHeight, WallThickness), mat);

        // Empty marker at the doorway's floor center, handy for guidance audio / door logic later.
        var marker = new GameObject("Doorway");
        marker.transform.SetParent(wall.transform, false);

        if (doorMat == null)
            return null;
        return CreateBox("Door", wall.transform,
            new Vector3(0f, DoorHeight / 2f, 0f),
            new Vector3(DoorWidth, DoorHeight, WallThickness / 2f), doorMat);
    }

    static GameObject CreateBox(string name, Transform parent, Vector3 localPos, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static Material GetOrCreateMaterial(string name, Color color)
    {
        string path = $"{MaterialFolder}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null)
            return mat;

        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder("Assets/Materials", "Placeholders");

        var shader = Shader.Find("Universal Render Pipeline/Lit");
        mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }
}
