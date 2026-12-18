using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2, step 8b: real models over the blockout's stand-ins. Rusted cars and a van where the blockout has car
    /// boxes, streetlights (pole + Sketchfab arm) on every lamp post, chain-link fence along the back-lot boxes, and
    /// dumpsters and oil barrels behind the diner, the gas station, the shops and in the back lot. The blockout boxes keep
    /// their colliders (only their renderers are hidden), so routes, hiding and the NavMesh are unchanged.
    /// Models: Assets/Art/Ch2/Props (from Sketchfab: see TSF_C2_PropsBuilder.Credits).
    /// </summary>
    public static class TSF_C2_PropsBuilder
    {
        private const string Dir = "Assets/Art/Ch2/Props/";
        public const string Credits =
            "Old Rusty Car, Old Rusty Car 3, Van Shell by kryik1023 (CC BY-NC); Street light by ahmagh2e (CC BY); " +
            "Chain link fence by B4_Cobra (CC BY); Dumpster (Old and weathered) by thethieme (CC BY); Barrels by katykate (CC BY); " +
            "surfaces from Poly Haven (CC0).";

        public static void AddToOpenScene()
        {
            var old = GameObject.Find("TSF_C2_Props");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("TSF_C2_Props");

            string[] carModels = { "TSF_Car_Blue", "TSF_Car_Yellow", "TSF_Van" };
            foreach (string f in carModels.Concat(new[] { "TSF_StreetLamp", "TSF_Fence", "TSF_Dumpster", "TSF_Barrels" })) Prepare(Dir + f + ".fbx");
            var rng = new System.Random(12);

            int cars = 0, lamps = 0, fences = 0, dressing = 0;
            var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).ToList();
            Transform Find(string n) => all.FirstOrDefault(t => t.name == n);

            // ---- cars ----
            foreach (Transform t in all.Where(t => t.name.StartsWith("BLK_Car_")).OrderBy(t => t.name))
            {
                var r = t.GetComponent<Renderer>(); if (r == null) continue;
                Bounds b = r.bounds;
                Vector3 along = b.size.z >= b.size.x ? Vector3.forward : Vector3.right;
                float yaw = Quaternion.LookRotation(along).eulerAngles.y + (rng.NextDouble() < 0.5 ? 180f : 0f) + (float)(rng.NextDouble() * 16 - 8);
                Place(root.transform, carModels[cars % carModels.Length], new Vector3(b.center.x, b.min.y, b.center.z), yaw, 1f);
                r.enabled = false; cars++;
            }

            // ---- streetlights: the model's arm points along +Z ----
            foreach (Transform post in all.Where(t => t.name.StartsWith("BLK_LampPost_")))
            {
                string idx = post.name.Substring("BLK_LampPost_".Length);
                Transform arm = Find("BLK_LampArm_" + idx);
                var pr = post.GetComponent<Renderer>(); if (pr == null) continue;
                Bounds pb = pr.bounds;
                Vector3 dir = arm != null && arm.GetComponent<Renderer>() != null ? arm.GetComponent<Renderer>().bounds.center - pb.center : Vector3.forward;
                dir.y = 0f; if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
                GameObject lamp = Place(root.transform, "TSF_StreetLamp", new Vector3(pb.center.x, pb.min.y, pb.center.z), Quaternion.LookRotation(dir).eulerAngles.y, 1f);
                pr.enabled = false;
                if (arm != null && arm.GetComponent<Renderer>() != null) arm.GetComponent<Renderer>().enabled = false;
                // the blockout's glowing lamp head (driven by the flicker) moves under the real luminaire as its glass
                Transform head = all.FirstOrDefault(h => h.name.StartsWith("LAMPHEAD_") && h.name.EndsWith("_" + idx));
                if (head != null && lamp != null)
                {
                    head.SetParent(lamp.transform, true);
                    head.localPosition = new Vector3(0f, 6.02f, 1.8f);
                    head.localRotation = Quaternion.identity;
                    head.localScale = Vector3.one;
                    var mf = head.GetComponent<MeshFilter>();
                    if (mf != null)
                    {
                        // a thin glowing lens instead of the blockout's box
                        var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        mf.sharedMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
                        Object.DestroyImmediate(tmp);
                        head.localScale = new Vector3(0.18f, 0.03f, 0.42f);
                    }
                    var hc = head.GetComponent<Collider>(); if (hc != null) Object.DestroyImmediate(hc);
                }
                lamps++;
            }

            // ---- chain-link fence along the fence boxes (5 m panels) ----
            Material mesh = FenceMesh(), pipe = FencePipe();
            foreach (Transform t in all.Where(t => t.name.StartsWith("BLK_Fence_")))
            {
                var r = t.GetComponent<Renderer>(); if (r == null) continue;
                Bounds b = r.bounds;
                bool alongZ = b.size.z >= b.size.x;
                float len = alongZ ? b.size.z : b.size.x;
                int n = Mathf.Max(1, Mathf.RoundToInt(len / 5f));
                float seg = len / n;
                Vector3 start = alongZ ? new Vector3(b.center.x, b.min.y, b.min.z) : new Vector3(b.min.x, b.min.y, b.center.z);
                Vector3 step = (alongZ ? Vector3.forward : Vector3.right) * seg;
                for (int i = 0; i < n; i++)
                {
                    // the model is a 5 m run centred on its origin, along its own Z
                    GameObject panel = Place(root.transform, "TSF_Fence", start + step * (i + 0.5f), Quaternion.LookRotation(step).eulerAngles.y, 1f);
                    if (panel == null) continue;
                    panel.transform.localScale = new Vector3(1f, b.size.y / 1.85f, seg / 5f);
                    foreach (Renderer pr in panel.GetComponentsInChildren<Renderer>())
                    {
                        Material[] ms = pr.sharedMaterials;
                        for (int k = 0; k < ms.Length; k++)
                            if (ms[k] != null) ms[k] = ms[k].name.ToLowerInvariant().Contains("siatka") ? mesh : pipe;
                        pr.sharedMaterials = ms;
                    }
                }
                r.enabled = false; fences++;
            }

            // ---- dumpsters and barrels behind buildings (the side away from Main Street) ----
            foreach (string building in new[] { "BLK_Diner", "BLK_GasShop", "BLK_ShopW_B", "BLK_ShopE_A", "BLK_ShopW_D", "BLK_EastBoarded", "BLK_BackLot_Ground" })
            {
                Transform bt = Find(building); if (bt == null || bt.GetComponent<Renderer>() == null) continue;
                Bounds b = bt.GetComponent<Renderer>().bounds;
                Vector3 away = new Vector3(Mathf.Sign(b.center.x == 0f ? 1f : b.center.x), 0f, 0f);
                Vector3 spot = building == "BLK_BackLot_Ground"
                    ? new Vector3(b.center.x + away.x * (b.extents.x - 2f), b.max.y, b.center.z + b.extents.z * 0.4f)
                    : new Vector3(away.x > 0 ? b.max.x + 1.1f : b.min.x - 1.1f, b.min.y, b.center.z + (float)(rng.NextDouble() * 2 - 1) * b.extents.z * 0.5f);
                spot = Ground(spot);
                Solid(Place(root.transform, "TSF_Dumpster", spot, away.x > 0 ? -90f : 90f, 1f), new Vector3(1.5f, 1.4f, 1f));
                Vector3 side = new Vector3(0f, 0f, b.extents.z * 0.25f + 1.6f);
                Solid(Place(root.transform, "TSF_Barrels", Ground(spot + side), (float)(rng.NextDouble() * 360), 1f), new Vector3(1.4f, 0.9f, 1.1f));
                dressing += 2;
            }
            Debug.Log("[TSF C2] Props (8b): " + cars + " cars, " + lamps + " streetlights, " + fences + " fence runs, " + dressing + " dumpsters/barrels.");
        }

        private static Vector3 Ground(Vector3 p)
        {
            Physics.SyncTransforms();
            return Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out RaycastHit h, 8f, ~0, QueryTriggerInteraction.Ignore) ? h.point : p;
        }

        private static void Solid(GameObject go, Vector3 size)
        {
            if (go == null) return;
            var box = go.AddComponent<BoxCollider>(); box.size = size; box.center = new Vector3(0f, size.y * 0.5f, 0f);
            var ob = go.AddComponent<UnityEngine.AI.NavMeshObstacle>(); ob.carving = true; ob.shape = UnityEngine.AI.NavMeshObstacleShape.Box;
            ob.size = size; ob.center = box.center;
        }

        private static GameObject Place(Transform parent, string model, Vector3 pos, float yaw, float scale)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + model + ".fbx");
            if (asset == null) { Debug.LogWarning("[TSF C2] Missing prop " + model); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = Vector3.one * scale;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                Material[] ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++) ms[i] = Dressed(ms[i]);
                r.sharedMaterials = ms;
            }
            return go;
        }

        /// <summary>
        /// The prop's own textures (saved from Blender to Props/Tex as &lt;material&gt;_base / _normal) on a URP Lit material
        /// in Props/Mats, slightly wet. Materials without textures (the lamp pole) become dark weathered metal.
        /// </summary>
        private static Material Dressed(Material src)
        {
            if (src == null) return null;
            string key = System.Text.RegularExpressions.Regex.Replace(src.name.Replace(" (Instance)", ""), "[^A-Za-z0-9_]+", "_");
            if (key == "siatka" || key == "rura") return src;                       // the fence has its own materials
            string matDir = Dir + "Mats";
            if (!AssetDatabase.IsValidFolder(matDir)) AssetDatabase.CreateFolder(Dir.TrimEnd('/'), "Mats");
            string path = matDir + "/" + key + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            Texture2D baseTex = PropTex(key + "_base", false), normal = PropTex(key + "_normal", true);
            m.SetTexture("_BaseMap", baseTex);
            m.SetColor("_BaseColor", baseTex != null ? new Color(0.85f, 0.85f, 0.85f) : new Color(0.16f, 0.16f, 0.15f));
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); } else { m.SetTexture("_BumpMap", null); m.DisableKeyword("_NORMALMAP"); }
            m.SetFloat("_Metallic", baseTex != null ? 0.15f : 0.6f);
            m.SetFloat("_Smoothness", 0.45f);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Texture2D PropTex(string name, bool normal)
        {
            foreach (string ext in new[] { ".png", ".jpg" })
            {
                string p = Dir + "Tex/" + name + ext;
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null) continue;
                bool dirty = false;
                if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
                if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
                if (dirty) ti.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            }
            return null;
        }

        /// <summary>Import a prop: no cameras/lights/animation; its embedded textures capped at 1K.</summary>
        private static void Prepare(string path)
        {
            var mi = AssetImporter.GetAtPath(path) as ModelImporter;
            if (mi == null) return;
            if (mi.importCameras || mi.importLights || mi.animationType != ModelImporterAnimationType.None || mi.importAnimation)
            {
                mi.importCameras = false; mi.importLights = false; mi.animationType = ModelImporterAnimationType.None; mi.importAnimation = false;
                mi.SaveAndReimport();
            }
            string fbm = path.Substring(0, path.Length - 4) + ".fbm";
            if (!AssetDatabase.IsValidFolder(fbm)) return;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { fbm }))
            {
                var ti = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as TextureImporter;
                if (ti != null && ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; ti.SaveAndReimport(); }
            }
        }

        private static Material FenceMesh()
        {
            const string path = Dir + "TSF_C2_FenceMesh.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "FenceTex/siatka_baseColor.png");
            var ti = AssetImporter.GetAtPath(Dir + "FenceTex/siatka_baseColor.png") as TextureImporter;
            if (ti != null && !ti.alphaIsTransparency) { ti.alphaIsTransparency = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.4f; ti.SaveAndReimport(); }
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", new Color(0.55f, 0.56f, 0.58f));
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.4f); m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0f); m.SetFloat("_Metallic", 0.6f); m.SetFloat("_Smoothness", 0.55f);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material FencePipe()
        {
            const string path = Dir + "TSF_C2_FencePipe.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "FenceTex/rura_baseColor.png"));
            var nPath = Dir + "FenceTex/rura_normal.png";
            var ti = AssetImporter.GetAtPath(nPath) as TextureImporter;
            if (ti != null && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
            var n = AssetDatabase.LoadAssetAtPath<Texture2D>(nPath);
            if (n != null) { m.SetTexture("_BumpMap", n); m.EnableKeyword("_NORMALMAP"); }
            m.SetFloat("_Metallic", 0.5f); m.SetFloat("_Smoothness", 0.5f);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
