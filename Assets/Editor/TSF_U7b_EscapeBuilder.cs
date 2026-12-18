using TSF.Gameplay;
using TSF.Listener;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// U7b — the cinematic escape run. Parks the player's pickup truck (TSF_Env_Truck.fbx) at the bottom of the road,
    /// headlights on and pointing up toward the station (the game starts in its lights), makes the truck the escape
    /// zone, and wires TSF_EscapeRun (alarm, heartbeat, Dispatch, the chase, the closing cinematic).
    /// AddTruck runs before the NavMesh bake (the truck is an obstacle); WireEscape runs after the Listener exists.
    /// </summary>
    public static class TSF_U7b_EscapeBuilder
    {
        public const string TruckModel = "Assets/Art/Models/Environment/TSF_Env_Truck.fbx";
        public const string TruckName = "TSF_Env_Truck";
        private const string MaterialFolder = "Assets/Art/Materials/";
        private const string AudioFolder = "Assets/Audio/Escape/";
        public static readonly Vector3 TruckSpot = new Vector3(3.2f, 0f, 48.6f);

        public static void AddTruck()
        {
            GameObject old = GameObject.Find(TruckName);
            if (old != null) Object.DestroyImmediate(old);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(TruckModel);
            if (model == null) { Debug.LogError("[TSF U7b] Truck model not found: " + TruckModel); return; }

            var root = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            root.name = TruckName;

            Physics.SyncTransforms();
            Vector3 pos = TruckSpot;
            Quaternion tilt = Quaternion.identity;
            if (Physics.Raycast(new Vector3(TruckSpot.x, 80f, TruckSpot.z), Vector3.down, out RaycastHit hit, 200f, ~0, QueryTriggerInteraction.Ignore))
            {
                pos.y = hit.point.y + 0.02f;
                tilt = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, hit.normal, 0.7f));
            }
            root.transform.SetPositionAndRotation(pos, tilt * Quaternion.Euler(0f, -4f, 0f));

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
                if (r.GetComponent<Collider>() == null) r.gameObject.AddComponent<BoxCollider>();
            }

            // headlights (the model faces -Z): warm, wide, no shadows (keeps the shadow atlas free)
            foreach (float side in new[] { -1f, 1f })
            {
                var go = new GameObject(side < 0 ? "TSF_Truck_Headlight_R" : "TSF_Truck_Headlight_L");
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = new Vector3(side * 0.6f, 0.87f, -2.8f);
                go.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, -0.09f, -1f));
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot; l.range = 32f; l.spotAngle = 62f; l.innerSpotAngle = 24f;
                l.intensity = 5f; l.color = new Color(1f, 0.88f, 0.7f); l.shadows = LightShadows.None;
            }
            var glow = new GameObject("TSF_Truck_Glow");
            glow.transform.SetParent(root.transform, false);
            glow.transform.localPosition = new Vector3(0f, 0.9f, -3.3f);
            var gl = glow.AddComponent<Light>();
            gl.type = LightType.Point; gl.range = 4f; gl.intensity = 1.2f; gl.color = new Color(1f, 0.85f, 0.65f); gl.shadows = LightShadows.None;

            GameObjectUtility.SetStaticEditorFlags(root, StaticEditorFlags.BatchingStatic);
            Debug.Log("[TSF U7b] Truck parked at " + pos);
        }

        public static void WireEscape()
        {
            var ending = Object.FindAnyObjectByType<TSF_EndingSequence>();
            GameObject truck = GameObject.Find(TruckName);
            if (ending == null || truck == null) { Debug.LogError("[TSF U7b] Ending or truck missing: escape run not wired."); return; }

            Bounds b = new Bounds(truck.transform.position + Vector3.up, Vector3.one);
            foreach (Renderer r in truck.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            ending.ConfigureEscape(b.center, b.size + new Vector3(3.5f, 2f, 3.5f), TSF_EscapeRun.CinematicLength);
            EditorUtility.SetDirty(ending);

            var brain = Object.FindAnyObjectByType<TSF_ListenerBrain>();
            var anim = Object.FindAnyObjectByType<TSF_ListenerAnimator>();
            Vector3 door = truck.transform.TransformPoint(new Vector3(1.0f, 1.45f, -0.5f));   // driver's door (+X side)
            GameObject roof = GameObject.Find("TSF_Station_Roof");
            Vector3 alarmAt = roof != null && roof.GetComponent<Renderer>() != null ? roof.GetComponent<Renderer>().bounds.center : new Vector3(0f, 5f, -6f);

            var run = ending.GetComponent<TSF_EscapeRun>();
            if (run == null) run = ending.gameObject.AddComponent<TSF_EscapeRun>();
            run.Configure(ending, brain, anim, truck.transform, door, alarmAt,
                Clip("TSF_SFX_Alarm"), Clip("TSF_SFX_Heartbeat"), Clip("TSF_SFX_DoorSlam"), Clip("TSF_SFX_TruckBang"), Clip("TSF_SFX_EngineStart"));
            EditorUtility.SetDirty(run);
            Debug.Log("[TSF U7b] Escape run wired: truck zone " + b.center + ", Listener " + (brain != null ? "found" : "MISSING"));
        }

        private static AudioClip Clip(string name)
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + name + ".wav");
            if (c == null) Debug.LogError("[TSF U7b] Missing sound: " + AudioFolder + name + ".wav");
            return c;
        }

        [MenuItem("TSF/U7b/Apply Escape Run To Open Scene")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF U7b] Stop Play mode first."); return; }
            TSF_U5i_VoiceBuilder.EnsureBank();
            AddTruck();
            if (GameObject.Find("TSF_NavMeshSurface") != null) TSF_U5a_ListenerBuilder.BakeNavMesh();
            WireEscape();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
