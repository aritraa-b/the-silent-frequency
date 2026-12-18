using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// U7c — the station restyled as the boards' gabled plank cabin (TSF_Env_Station.fbx): steep shingled roof, a front
    /// cross gable with the "RADIO STATION 9" sign, a shed roof over the porch, gable walls, plank battens, a stone
    /// chimney, the dish and a mast on the new roof, and a red warning lamp by the door.
    /// The original walls, windows, door, porch and foundation stay (interior, colliders and routes unchanged); the old
    /// roof, dish, antennas, roof cable and roof sign are hidden (their renderers only).
    /// </summary>
    public static class TSF_U7c_StationBuilder
    {
        public const string StationModel = "Assets/Art/Models/Environment/TSF_Env_Station.fbx";
        public const string RootName = "TSF_Env_Station";
        private const string MaterialFolder = "Assets/Art/Materials/";
        private static readonly string[] Hidden =
        {
            "TSF_Station_Roof", "TSF_Station_Dish", "TSF_Station_Antenna_A", "TSF_Station_Antenna_B",
            "TSF_Prop_ExteriorCable_Roof", "TSF_Prop_Sign_StationName",
        };

        public static void AddToOpenScene()
        {
            GameObject old = GameObject.Find(RootName);
            if (old != null) Object.DestroyImmediate(old);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(StationModel);
            if (model == null) { Debug.LogError("[TSF U7c] Station model not found: " + StationModel); return; }

            var root = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            root.name = RootName;
            GameObject station = GameObject.Find("TSF_Station_Exterior");
            if (station != null)
            {
                root.transform.SetParent(station.transform.parent, false);
                root.transform.localPosition = station.transform.localPosition;
                root.transform.localRotation = station.transform.localRotation;
                root.transform.localScale = station.transform.localScale;
            }
            else Debug.LogWarning("[TSF U7c] TSF_Station_Exterior not found: cabin placed at the origin.");

            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = mats[i].name; int dot = n.IndexOf('.'); if (dot > 0) n = n.Substring(0, dot);
                    var m = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + n + ".mat");
                    if (m != null) mats[i] = m;
                }
                r.sharedMaterials = mats;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic);
            }

            // red warning lamp by the door (Blender (1.15, 2.2, 2.62) in Unity space)
            var lamp = new GameObject("TSF_Station_DoorWarningLight");
            lamp.transform.SetParent(root.transform, false);
            lamp.transform.localPosition = new Vector3(-1.15f, 2.62f, -2.12f);
            var l = lamp.AddComponent<Light>();
            l.type = LightType.Point; l.range = 4.5f; l.intensity = 1.6f; l.color = new Color(1f, 0.12f, 0.08f); l.shadows = LightShadows.None;

            int hidden = 0;
            foreach (string n in Hidden)
            {
                GameObject go = GameObject.Find(n);
                if (go == null) continue;
                foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; hidden++; }
            }
            Debug.Log("[TSF U7c] Station cabin added; " + hidden + " old roof renderers hidden.");
        }

        [MenuItem("TSF/U7c/Apply Station Cabin To Open Scene")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF U7c] Stop Play mode first."); return; }
            AddToOpenScene();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
