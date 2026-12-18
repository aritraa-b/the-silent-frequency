using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// U7d — tower, signs, lamps, fences and generator in the boards' style (TSF_Env_Props.fbx): a dark lattice tower on
    /// the same leg lines (so the old leg colliders still fit) with deck, ladder, panel antennas, dishes and red beacons at
    /// the existing beacon lights; a "WLRF / RADIO STATION 9" road sign with a lamp post; a lamp post at the front gate;
    /// split-rail fences remade in place of every fence module (the escape gate stays); a tan generator.
    /// Old visuals are hidden (renderers only); their colliders stay.
    /// </summary>
    public static class TSF_U7d_PropsBuilder
    {
        public const string PropsModel = "Assets/Art/Models/Environment/TSF_Env_Props.fbx";
        public const string RootName = "TSF_Env_Props";
        private const string MaterialFolder = "Assets/Art/Materials/";
        private static readonly string[] Hidden =
        {
            "TSF_Tower_Structure", "TSF_Tower_Ladder", "TSF_Tower_Antenna_Assembly", "TSF_Tower_WarningLights",
            "TSF_Prop_Generator", "TSF_Prop_Sign_RoadDirection",
        };
        private static readonly Vector3 SignLamp = new Vector3(4.43f, 2.3f, 27.02f);
        private static readonly Vector3 GateLamp = new Vector3(2.6f, 2.55f, 8.75f);
        private static readonly Vector3 GatePost = new Vector3(3.35f, 1.5f, 8.45f);

        public static void AddToOpenScene()
        {
            GameObject old = GameObject.Find(RootName);
            if (old != null) Object.DestroyImmediate(old);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(PropsModel);
            if (model == null) { Debug.LogError("[TSF U7d] Props model not found: " + PropsModel); return; }

            var root = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            root.name = RootName;
            GameObject infra = GameObject.Find("TSF_Infrastructure");
            if (infra != null)
            {
                root.transform.SetParent(infra.transform.parent, false);
                root.transform.localPosition = infra.transform.localPosition;
                root.transform.localRotation = infra.transform.localRotation;
                root.transform.localScale = infra.transform.localScale;
            }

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

            // the gate lamp post is solid
            Transform gate = root.transform.Find("TSF_Env_GateLamp");
            if (gate != null)
            {
                var cap = gate.gameObject.AddComponent<CapsuleCollider>();
                cap.direction = 1; cap.radius = 0.14f; cap.height = 3.6f;
                cap.center = gate.InverseTransformPoint(root.transform.TransformPoint(GatePost));
            }

            // lights: the sign light moves into the new lamp head; a new warm lamp at the gate
            GameObject signLight = GameObject.Find("TSF_Light_EntranceSign");
            if (signLight != null) signLight.transform.position = root.transform.TransformPoint(SignLamp);
            var gl = new GameObject("TSF_Light_GateLamp");
            gl.transform.SetParent(root.transform, false);
            gl.transform.localPosition = GateLamp;
            var l = gl.AddComponent<Light>();
            l.type = LightType.Point; l.range = 9f; l.intensity = 2.6f; l.color = new Color(1f, 0.78f, 0.5f); l.shadows = LightShadows.None;

            int hidden = 0;
            foreach (string n in Hidden)
            {
                GameObject go = GameObject.Find(n);
                if (go == null) continue;
                foreach (Renderer r in go.GetComponents<Renderer>()) { r.enabled = false; hidden++; }
            }
            if (infra != null)
            {
                foreach (MeshRenderer r in infra.GetComponentsInChildren<MeshRenderer>(true))
                    if (r.name.Contains("Fence") && !r.name.Contains("EscapeGate")) { r.enabled = false; hidden++; }
            }
            Debug.Log("[TSF U7d] Tower, signs, lamps, fences and generator restyled; " + hidden + " old renderers hidden.");
        }

        [MenuItem("TSF/U7d/Apply Tower, Signs, Fences To Open Scene")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF U7d] Stop Play mode first."); return; }
            AddToOpenScene();
            if (GameObject.Find("TSF_NavMeshSurface") != null) TSF_U5a_ListenerBuilder.BakeNavMesh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
