using System.Collections.Generic;
using System.IO;
using System.Linq;
using TSF.Listener;
using TSF.Player;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2, step 5a: the Drowned. Bakes the Chapter 2 NavMesh (its own asset, Chapter 1's is untouched), finds
    /// the flooded south street (WATER_FloodSouth), lays patrol points over it, and places two Drowned lying in the
    /// water: one by Main Street, one between the diner and the rail embankment. Each uses its Mixamo model when it has
    /// been imported to Assets/Art/Characters/Drowned/Mixamo (Drowned_A.fbx / Drowned_B.fbx with skin, clips in
    /// Drowned@Walk.fbx, @Run, @Scream, @Rise, @Attack), otherwise a dark stand-in body so the AI can be tested.
    /// A checkpoint on the rail bridge brings the player back just before the flood.
    /// </summary>
    public static class TSF_C2_DrownedBuilder
    {
        public const string ModelFolder = "Assets/Art/Characters/Drowned/Mixamo";
        private const string AudioFolder = "Assets/Audio/Ch2/Drowned/";
        private const string NavMeshPath = "Assets/Data/Ch2/TSF_C2_NavMesh.asset";
        private static readonly string[] ClipNames = { "Walk", "Run", "Scream", "Rise", "Attack" };

        [MenuItem("TSF/C2/Import Drowned Models")]
        public static void ImportModels()
        {
            if (!AssetDatabase.IsValidFolder(ModelFolder)) { Debug.Log("[TSF C2] No Drowned models yet (" + ModelFolder + ")."); return; }
            ImportLegacyFolder(ModelFolder, "Idle");
            Debug.Log("[TSF C2] Drowned models imported as legacy animation.");
        }

        /// <summary>Mixamo files in a folder → legacy animation. "Name@Clip.fbx" gets clip "Clip"; a skinned file without @ gets skinClip.</summary>
        public static void ImportLegacyFolder(string folder, string skinClip)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                if (mi == null) continue;
                string file = Path.GetFileNameWithoutExtension(path);
                string clipName = file.Contains("@") ? file.Substring(file.IndexOf('@') + 1) : skinClip;
                bool loop = clipName == "Idle" || clipName == "Walk" || clipName == "Run";

                mi.importCameras = false; mi.importLights = false;
                mi.animationType = ModelImporterAnimationType.Legacy;
                mi.importAnimation = true;
                mi.importBlendShapes = false;
                ModelImporterClipAnimation[] clips = mi.defaultClipAnimations;
                if (clips.Length > 0)
                {
                    ModelImporterClipAnimation c = clips[0];
                    c.name = clipName; c.loopTime = loop; c.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;
                    mi.clipAnimations = new[] { c };
                }
                mi.SaveAndReimport();

                // the skinned models carry their textures inside the FBX: pull them out once so materials can use them
                if (!file.Contains("@"))
                {
                    string texFolder = folder + "/Textures_" + file;
                    if (!AssetDatabase.IsValidFolder(texFolder))
                    {
                        AssetDatabase.CreateFolder(folder, "Textures_" + file);
                        mi.ExtractTextures(texFolder);
                        AssetDatabase.Refresh();
                    }
                }
            }
        }

        public static void AddToOpenScene()
        {
            var motor = Object.FindAnyObjectByType<TSF_PlayerMotor>();
            GameObject water = GameObject.Find("WATER_FloodSouth");
            if (motor == null || water == null) { Debug.LogError("[TSF C2] Player or WATER_FloodSouth missing: build the blockout first."); return; }

            BakeNavMesh(motor.gameObject);
            ImportModels();

            // the flood: a flat box over the water, tall enough to cover the street under it
            Bounds flood = water.GetComponent<Renderer>().bounds;
            flood.Expand(new Vector3(0f, 6f, 0f));
            float groundY = water.transform.position.y;

            // patrol points over the flood, on the NavMesh, at street level (not on roofs or the embankment)
            List<Vector3> points = GridPoints(flood, groundY, 10, 3, 4f, 3f);
            if (points.Count < 4) Debug.LogWarning("[TSF C2] Only " + points.Count + " flood patrol points found on the NavMesh.");

            GameObject bridge = GameObject.Find("MARK_RailBridge");
            Vector3 bridgePos = bridge != null ? bridge.transform.position : flood.max;

            // resting places: one where Main Street meets the flood, one between the diner and the embankment
            Vector3 restA = Nearest(points, new Vector3(flood.center.x + 3f, groundY, flood.center.z));
            Vector3 restB = Nearest(points, Vector3.Lerp(new Vector3(flood.center.x, groundY, flood.center.z), new Vector3(bridgePos.x, groundY, flood.center.z), 0.55f));
            if ((restB - restA).sqrMagnitude < 25f) restB = Farthest(points, restA);
            // a third out west by the gas station
            Vector3 restC = Nearest(points, new Vector3(Mathf.Lerp(flood.min.x, flood.max.x, 0.22f), groundY, flood.center.z));

            var old = GameObject.Find("TSF_C2_Drowned");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("TSF_C2_Drowned");

            Material standInMat = StandInMaterial();
            Vector3[] floodPatrol = points.ToArray();
            Make(root.transform, "Drowned_Flood_1", "Drowned_A", restA, Random.Range(0f, 360f), flood, floodPatrol, standInMat, 1.6f);
            Make(root.transform, "Drowned_Flood_2", "Drowned_B", restB, Random.Range(0f, 360f), flood, floodPatrol, standInMat, 1.6f);
            Make(root.transform, "Drowned_Flood_3", "Drowned_A", restC, Random.Range(0f, 360f), flood, floodPatrol, standInMat, 1.6f);
            int count = 3;

            // two more in the town's cross streets, lying in the rain-soaked road; the wet street still carries steps
            string[] streets = { "BLK_CrossStreet_0", "BLK_CrossStreet_1" };
            for (int i = 0; i < streets.Length; i++)
            {
                GameObject street = GameObject.Find(streets[i]);
                if (street == null) continue;
                Bounds area = street.GetComponent<Renderer>().bounds;
                float y = area.max.y;
                area.Expand(new Vector3(8f, 12f, 8f));
                List<Vector3> pts = GridPoints(area, y, 9, 2, 6f, 4f);
                if (pts.Count < 3) { Debug.LogWarning("[TSF C2] Too few patrol points on " + streets[i]); continue; }
                float side = i == 0 ? 0.32f : -0.3f;                      // off Main Street, but close to the crossing
                Vector3 rest = Nearest(pts, new Vector3(area.center.x + area.extents.x * side, y, area.center.z));
                Make(root.transform, "Drowned_Street_" + (i + 1), i == 0 ? "Drowned_B" : "Drowned_A", rest, Random.Range(0f, 360f), area, pts.ToArray(), standInMat, 1.2f);
                count++;
            }

            // checkpoint on the rail bridge, just before the flood
            if (bridge != null)
            {
                var cp = new GameObject("TSF_C2_Checkpoint_RailBridge");
                cp.transform.SetPositionAndRotation(bridge.transform.position, Quaternion.LookRotation(flood.center - bridge.transform.position, Vector3.up));
                cp.transform.rotation = Quaternion.Euler(0f, cp.transform.eulerAngles.y, 0f);
                var box = cp.AddComponent<BoxCollider>();
                box.isTrigger = true; box.size = new Vector3(6f, 3f, 6f); box.center = new Vector3(0f, 1.5f, 0f);
                cp.AddComponent<TSF_CheckpointTrigger>().Configure("The flood", cp.transform);
                cp.transform.SetParent(root.transform, true);
            }
            Debug.Log("[TSF C2] Drowned placed: " + count + " (3 in the flood, the rest in the cross streets), " + points.Count + " patrol points, models: " + (HasModel("Drowned_A") || HasModel("Drowned_B") ? "Mixamo" : "stand-in") + ".");
        }

        private static List<Vector3> GridPoints(Bounds area, float groundY, int nx, int nz, float insetX, float insetZ)
        {
            var points = new List<Vector3>();
            for (int ix = 0; ix < nx; ix++)
                for (int iz = 0; iz < nz; iz++)
                {
                    var p = new Vector3(Mathf.Lerp(area.min.x + insetX, area.max.x - insetX, ix / (nx - 1f)), groundY,
                                        Mathf.Lerp(area.min.z + insetZ, area.max.z - insetZ, iz / Mathf.Max(1f, nz - 1f)));
                    if (NavMesh.SamplePosition(p, out NavMeshHit hit, 2.5f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - groundY) < 0.6f)
                        points.Add(hit.position);
                }
            return points;
        }

        private static void Make(Transform parent, string name, string modelKey, Vector3 rest, float yaw, Bounds flood, Vector3[] patrol, Material standInMat, float splash)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(rest, Quaternion.Euler(0f, yaw, 0f));

            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.35f; agent.height = 1.8f; agent.speed = 1f; agent.acceleration = 10f;
            agent.angularSpeed = 320f; agent.stoppingDistance = 0.3f; agent.autoBraking = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

            var drowned = go.AddComponent<TSF_Drowned>();
            drowned.Configure(flood, rest, yaw, patrol, true, splash);

            Animation anim = null; Transform standIn = null;
            // a Drowned without its own model borrows the other one's (until both are downloaded)
            string modelName = HasModel(modelKey) ? modelKey : (HasModel("Drowned_A") ? "Drowned_A" : "Drowned_B");
            GameObject model = HasModel(modelName) ? AssetDatabase.LoadAssetAtPath<GameObject>(ModelFolder + "/" + modelName + ".fbx") : null;
            if (model != null)
            {
                var body = (GameObject)PrefabUtility.InstantiatePrefab(model);
                PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                body.name = "Body"; body.transform.SetParent(go.transform, false);
                anim = body.GetComponent<Animation>();
                if (anim == null) anim = body.AddComponent<Animation>();
                // the shared idle clip: a model's own file may hold only its T-pose (Drowned_B's does)
                AddClip(anim, File.Exists(ModelFolder + "/Drowned@Idle.fbx") ? ModelFolder + "/Drowned@Idle.fbx" : ModelFolder + "/" + modelName + ".fbx", "Idle");
                foreach (string c in ClipNames) AddClip(anim, ModelFolder + "/Drowned@" + c + ".fbx", c);
                anim.clip = anim.GetClip("Idle");
                foreach (Renderer r in body.GetComponentsInChildren<Renderer>())
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    Material[] mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = WetMaterial(mats[i], modelName);
                    r.sharedMaterials = mats;
                }
            }
            else standIn = StandIn(go.transform, standInMat);

            var animator = go.AddComponent<TSF_CreatureAnimator>();
            var steps = new List<AudioClip>();
            for (int i = 1; i <= 6; i++) { AudioClip s = Clip("TSF_Drowned_Step_" + i + ".wav"); if (s != null) steps.Add(s); }
            animator.Configure(anim, standIn, drowned, steps.ToArray(), Clip("TSF_Drowned_Breath_Calm.wav"), Clip("TSF_Drowned_Breath_Hunt.wav"),
                Clip("TSF_Drowned_Scream.wav"), Clip("TSF_Drowned_Rise.wav"), 1.0f, 3.0f);
            EditorUtility.SetDirty(drowned); EditorUtility.SetDirty(animator);
        }

        /// <summary>A URP Lit copy of the model's material, darkened, cold and soaked (wet sheen).</summary>
        public static Material WetMaterial(Material src, string modelName, string folder = "Assets/Art/Characters/Drowned/Materials") =>
            WetMaterial(src, modelName, folder, new Color(0.62f, 0.68f, 0.72f));

        /// <summary>tint multiplies the model's own colour: drained and cold for the Drowned, pale for the Crawler.</summary>
        public static Material WetMaterial(Material src, string modelName, string folder, Color tintMul)
        {
            if (src == null) return null;
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
            string path = folder + "/" + modelName + "_" + src.name.Replace(":", "_").Replace("/", "_") + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }

            Texture baseMap = src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : null;
            if (baseMap == null && src.HasProperty("_MainTex")) baseMap = src.GetTexture("_MainTex");
            Texture normal = src.HasProperty("_BumpMap") ? src.GetTexture("_BumpMap") : null;
            Texture glow = null;
            if (baseMap == null) MixamoSkin(src.name, modelName, folder, out baseMap, ref normal, out glow);
            Color tint = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : (src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white);
            tint = new Color(Mathf.Clamp01(tint.r * tintMul.r), Mathf.Clamp01(tint.g * tintMul.g), Mathf.Clamp01(tint.b * tintMul.b), 1f);

            mat.SetTexture("_BaseMap", baseMap);
            mat.SetColor("_BaseColor", tint);
            if (normal != null) { mat.SetTexture("_BumpMap", normal); mat.EnableKeyword("_NORMALMAP"); }
            mat.SetFloat("_Smoothness", baseMap != null ? 0.5f : 0.72f);           // wet skin; a little less mirror-like once it has a real skin
            mat.SetFloat("_Metallic", 0f);
            if (glow != null) { mat.EnableKeyword("_EMISSION"); mat.SetTexture("_EmissionMap", glow); mat.SetColor("_EmissionColor", Color.white * 0.6f); mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            else { mat.DisableKeyword("_EMISSION"); mat.SetTexture("_EmissionMap", null); mat.SetColor("_EmissionColor", Color.black); }
            if (src.name.ToLowerInvariant().Contains("hair") || src.name.ToLowerInvariant().Contains("lash"))
            {
                mat.SetFloat("_AlphaClip", 1f); mat.SetFloat("_Cutoff", 0.4f); mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetFloat("_Cull", 0f); mat.SetFloat("_Smoothness", 0.5f);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// Mixamo characters ship their skins inside the FBX; the importer extracts them (Textures_&lt;model&gt;) but does not
        /// always wire them to the materials, which left the creatures flat grey. Find the right maps by the material's
        /// own name: "*body*" or "*Material1" take the *_body_diffuse skin, everything else the main *_diffuse; the
        /// *_normal and *_glow maps are shared.
        /// </summary>
        private static void MixamoSkin(string matName, string modelName, string folder, out Texture baseMap, ref Texture normal, out Texture glow)
        {
            baseMap = null; glow = null;
            string texDir = Path.GetDirectoryName(folder).Replace('\\', '/') + "/Mixamo/Textures_" + modelName;
            if (!AssetDatabase.IsValidFolder(texDir)) return;
            string n = System.Text.RegularExpressions.Regex.Replace(matName.ToLowerInvariant(), @"\.\d+$", "");
            bool body = (n.Contains("body") && !n.EndsWith("m1")) || n.EndsWith("material1");
            string diffuse = null, bodyDiffuse = null;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { texDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string f = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                if (f.EndsWith("_body_diffuse")) bodyDiffuse = path;
                else if (f.EndsWith("_diffuse")) diffuse = path;
                else if (f.EndsWith("_normal") && normal == null)
                {
                    if (AssetImporter.GetAtPath(path) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
                    normal = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                }
                else if (f.EndsWith("_glow")) glow = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            string pick = body && bodyDiffuse != null ? bodyDiffuse : diffuse ?? bodyDiffuse;
            if (pick != null) baseMap = AssetDatabase.LoadAssetAtPath<Texture2D>(pick);
        }

        public static void AddClip(Animation anim, string path, string clipName)
        {
            AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
            if (clip == null) { Debug.LogWarning("[TSF C2] Missing clip " + clipName + " (" + path + ")"); return; }
            anim.AddClip(clip, clipName);
        }

        private static bool HasModel(string name) => File.Exists(ModelFolder + "/" + name + ".fbx");

        private static AudioClip Clip(string file) => AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + file);

        private static Vector3 Nearest(List<Vector3> pts, Vector3 to)
        {
            if (pts.Count == 0) return to;
            return pts.OrderBy(p => (p - to).sqrMagnitude).First();
        }

        private static Vector3 Farthest(List<Vector3> pts, Vector3 from)
        {
            if (pts.Count == 0) return from;
            return pts.OrderByDescending(p => (p - from).sqrMagnitude).First();
        }

        // ---- NavMesh ------------------------------------------------------------------------------------------

        private static void BakeNavMesh(GameObject player)
        {
            GameObject navGo = GameObject.Find("TSF_C2_NavMeshSurface");
            if (navGo == null) navGo = new GameObject("TSF_C2_NavMeshSurface");
            var surface = navGo.GetComponent<NavMeshSurface>();
            if (surface == null) surface = navGo.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            int mask = ~0;
            foreach (string n in new[] { "Player", "Interactable", "Ignore Raycast", "UI" })
            {
                int layer = LayerMask.NameToLayer(n);
                if (layer >= 0) mask &= ~(1 << layer);
            }
            surface.layerMask = mask;

            // triggers (checkpoints, roof volumes) and the player are not ground
            foreach (Collider c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Include))
                if (c.isTrigger && c.GetComponent<NavMeshModifier>() == null) c.gameObject.AddComponent<NavMeshModifier>().ignoreFromBuild = true;
            if (player.GetComponent<NavMeshModifier>() == null) player.AddComponent<NavMeshModifier>().ignoreFromBuild = true;

            Physics.SyncTransforms();
            surface.BuildNavMesh();

            if (!AssetDatabase.IsValidFolder("Assets/Data")) AssetDatabase.CreateFolder("Assets", "Data");
            if (!AssetDatabase.IsValidFolder("Assets/Data/Ch2")) AssetDatabase.CreateFolder("Assets/Data", "Ch2");
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshPath) != null) AssetDatabase.DeleteAsset(NavMeshPath);
            if (surface.navMeshData != null) AssetDatabase.CreateAsset(surface.navMeshData, NavMeshPath);
            EditorUtility.SetDirty(surface);
        }

        // ---- stand-in body (until the Mixamo models are in) ------------------------------------------------------

        public static Material StandInMaterial()
        {
            const string path = "Assets/Art/Ch2/TSF_C2_DrownedStandIn.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "TSF_C2_DrownedStandIn" };
            mat.SetColor("_BaseColor", new Color(0.16f, 0.18f, 0.17f)); mat.SetFloat("_Smoothness", 0.85f);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        public static Transform StandIn(Transform parent, Material mat)
        {
            var pivot = new GameObject("StandInBody").transform;
            pivot.SetParent(parent, false);
            Part(pivot, PrimitiveType.Capsule, "Torso", new Vector3(0f, 1.12f, 0.04f), new Vector3(0.42f, 0.36f, 0.26f), new Vector3(12f, 0f, 0f), mat);
            Part(pivot, PrimitiveType.Sphere, "Head", new Vector3(0f, 1.58f, 0.16f), new Vector3(0.22f, 0.26f, 0.24f), new Vector3(30f, 0f, 8f), mat);
            Part(pivot, PrimitiveType.Capsule, "Arm_L", new Vector3(-0.27f, 1.0f, 0.1f), new Vector3(0.1f, 0.42f, 0.1f), new Vector3(-8f, 0f, 6f), mat);
            Part(pivot, PrimitiveType.Capsule, "Arm_R", new Vector3(0.27f, 1.0f, 0.12f), new Vector3(0.1f, 0.42f, 0.1f), new Vector3(-14f, 0f, -5f), mat);
            Part(pivot, PrimitiveType.Capsule, "Leg_L", new Vector3(-0.11f, 0.42f, 0f), new Vector3(0.14f, 0.43f, 0.14f), Vector3.zero, mat);
            Part(pivot, PrimitiveType.Capsule, "Leg_R", new Vector3(0.11f, 0.42f, 0f), new Vector3(0.14f, 0.43f, 0.14f), new Vector3(4f, 0f, 0f), mat);
            return pivot;
        }

        private static void Part(Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Vector3 euler, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = scale; go.transform.localRotation = Quaternion.Euler(euler);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }
    }
}
