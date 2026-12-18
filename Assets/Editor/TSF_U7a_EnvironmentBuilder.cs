using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// U7a — forest restyle (stylised low-poly, matching the environment boards).
    /// TSF_Env_Forest.fbx holds new trees, bushes, grass and rocks: remakes of every original forest visual at the same
    /// spot, ~185 extra trees in the play area, a 420-tree ring outside it on a ground skirt, and grass along the paths.
    /// The original forest objects stay for collision (routes and tests unchanged); only their renderers are switched off.
    /// New trees inside the play area get trunk colliders; rocks get box colliders; everything else is visual only.
    /// </summary>
    public static class TSF_U7a_EnvironmentBuilder
    {
        public const string ForestModel = "Assets/Art/Models/Environment/TSF_Env_Forest.fbx";
        public const string RootName = "TSF_Env_Forest";
        private const string MaterialFolder = "Assets/Art/Materials/";
        private static readonly string[] OldVisuals = { "Tree_Pine", "Tree_Dead", "Bush", "Grass", "Rock_Large", "Rock_Small" };

        /// <summary>Called by the U3a scene build (before the Listener NavMesh bake).</summary>
        public static void AddToOpenScene()
        {
            GameObject old = GameObject.Find(RootName);
            if (old != null) Object.DestroyImmediate(old);

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ForestModel);
            if (model == null) { Debug.LogError("[TSF U7a] Forest model not found: " + ForestModel); return; }

            GameObject forest = GameObject.Find("TSF_Forest");
            var root = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            root.name = RootName;
            if (forest != null)
            {
                root.transform.SetParent(forest.transform.parent, false);
                root.transform.localPosition = forest.transform.localPosition;
                root.transform.localRotation = forest.transform.localRotation;
                root.transform.localScale = forest.transform.localScale;
            }
            else Debug.LogWarning("[TSF U7a] TSF_Forest not found: new forest placed at the origin.");

            int trunks = 0, rocks = 0, missing = 0;
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = mats[i].name; int dot = n.IndexOf('.'); if (dot > 0) n = n.Substring(0, dot);
                    var m = AssetDatabase.LoadAssetAtPath<Material>(MaterialFolder + n + ".mat");
                    if (m != null) mats[i] = m; else missing++;
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = r.name.Contains("_Grass_") || r.name.Contains("_ReplGrass_")
                    ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic);

                string name = r.gameObject.name;
                if (name.StartsWith("TSF_Env_TreeX_"))
                {
                    float s = Mathf.Max(0.01f, r.transform.lossyScale.y);
                    var cap = r.gameObject.AddComponent<CapsuleCollider>();
                    cap.direction = 1;
                    cap.radius = 0.34f / s;
                    cap.height = 4.0f / s;
                    cap.center = new Vector3(0f, 1.8f / s, 0f);
                    trunks++;
                }
                else if (name.StartsWith("TSF_Env_RockX_"))
                {
                    r.gameObject.AddComponent<BoxCollider>();
                    rocks++;
                }
            }

            int hidden = 0;
            if (forest != null)
            {
                foreach (MeshRenderer r in forest.GetComponentsInChildren<MeshRenderer>(true))
                {
                    foreach (string key in OldVisuals)
                        if (r.gameObject.name.Contains(key)) { r.enabled = false; hidden++; break; }
                }
            }
            if (missing > 0) Debug.LogWarning("[TSF U7a] " + missing + " material slot(s) had no match in " + MaterialFolder);
            Debug.Log("[TSF U7a] Forest restyle: " + root.transform.childCount + " objects, " + trunks + " trunk colliders, "
                      + rocks + " rock colliders, " + hidden + " old visuals hidden.");
        }

        [MenuItem("TSF/U7a/Apply Forest Restyle To Open Scene")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF U7a] Stop Play mode first."); return; }
            AddToOpenScene();
            if (GameObject.Find("TSF_NavMeshSurface") != null) TSF_U5a_ListenerBuilder.BakeNavMesh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
