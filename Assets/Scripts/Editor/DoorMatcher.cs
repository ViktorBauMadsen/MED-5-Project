using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// MED5 > Match Doors To Room_1: copies the size/height of Room_1's door (Wall_Front/Door, resized by hand)
// to Room_2..5. Rooms without a door (Room_5, the old last room) get a copy of Room_1's door at their
// dome exit, assigned as the ArtifactRoom's door so it opens when the room is solved.
public static class DoorMatcher
{
    [MenuItem("MED5/Match Doors To Room_1")]
    static void Match()
    {
        var museum = GameObject.Find("Museum");
        var source = museum != null ? museum.transform.Find("Room_1/Wall_Front/Door") : null;
        if (source == null)
        {
            EditorUtility.DisplayDialog("Match Doors", "Could not find Museum/Room_1/Wall_Front/Door.", "OK");
            return;
        }
        var sourceWall = source.parent;

        for (int i = 2; i <= 5; i++)
        {
            var room = museum.transform.Find($"Room_{i}");
            if (room == null) continue;

            var wall = room.Find("Wall_Front");
            var door = wall != null ? wall.Find("Door") : null;

            if (door == null)
            {
                // No doorway here: copy Room_1's whole front wall (only the door is visible after the area move).
                float z = wall != null ? wall.localPosition.z : sourceWall.localPosition.z;
                if (wall != null)
                {
                    Undo.DestroyObjectImmediate(wall.gameObject);
                }
                var copy = Object.Instantiate(sourceWall.gameObject, room);
                copy.name = "Wall_Front";
                Undo.RegisterCreatedObjectUndo(copy, "Match Doors");
                wall = copy.transform;
                wall.localPosition = new Vector3(sourceWall.localPosition.x, sourceWall.localPosition.y, z);
                wall.localRotation = sourceWall.localRotation;
                wall.localScale = sourceWall.localScale;
                door = wall.Find("Door");
                door.gameObject.SetActive(true);
                Debug.Log($"[Match Doors] Added a door to {room.name}.");
            }
            else
            {
                Undo.RecordObject(wall, "Match Doors");
                wall.localScale = sourceWall.localScale;
                Undo.RecordObject(door, "Match Doors");
            }

            door.localPosition = source.localPosition;
            door.localRotation = source.localRotation;
            door.localScale = source.localScale;

            var artifactRoom = room.GetComponent<ArtifactRoom>();
            if (artifactRoom != null)
            {
                var so = new SerializedObject(artifactRoom);
                so.FindProperty("door").objectReferenceValue = door.gameObject;
                so.ApplyModifiedProperties();
            }
        }

        EditorSceneManager.MarkSceneDirty(museum.scene);
        Debug.Log("[Match Doors] Doors of Room_2..5 now match Room_1.");
    }
}
