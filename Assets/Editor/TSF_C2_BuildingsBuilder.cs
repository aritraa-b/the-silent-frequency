using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2, step 8d: real buildings. The solid shop blocks along Main Street become a brick warehouse, a tall
    /// shuttered apartment block and a brick tower (Sketchfab, CC BY), fitted to each blockout footprint (the blockout
    /// box keeps its collider; only its renderer is hidden). Enterable buildings (the exchange, the hardware store, the
    /// diner, the gas station, the church) keep their textured blockout for now. A ring of towers stands beyond the
    /// town's edges in the haze, so Harlow reads as the edge of a dead city.
    /// </summary>
    public static class TSF_C2_BuildingsBuilder
    {
        private const string Dir = "Assets/Art/Ch2/Buildings/";
        public const string Credits = "Abandoned building by EmilioPa (CC BY); Simple Low Poly Abandoned Brick Building by jimbogies (CC BY); " +
                                      "Abandoned Brick Building by MadeByYeshe (CC BY).";

        private static readonly (string block, string model, bool tall)[] Plan =
        {
            ("BLK_ShopW_A", "TSF_Bld_Warehouse", false),
            ("BLK_ShopW_B", "PROC:4:1", true),               // was the stretched apartment model
            ("BLK_ShopW_C", "TSF_Bld_Warehouse", false),
            ("BLK_ShopW_D", "PROC:7:0", true),                // was the low-poly brick tower: now a generated block of flats with real windows
            ("BLK_ShopE_A", "TSF_Bld_Warehouse", false),
            ("BLK_ShopE_B", "PROC:4:2", true),               // was the stretched apartment model
        };

        public static void AddToOpenScene()
        {
            var old = GameObject.Find("TSF_C2_Buildings");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("TSF_C2_Buildings");
            foreach (string m in new[] { "TSF_Bld_Warehouse", "TSF_Bld_Apartment", "TSF_Bld_BrickTower" }) Prepare(Dir + m + ".fbx");

            int dressed = 0;
            var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).ToList();
            Bounds town = new Bounds(); bool first = true;
            foreach (var p in Plan)
            {
                Transform block = all.FirstOrDefault(t => t.name == p.block);
                var r = block != null ? block.GetComponent<Renderer>() : null;
                if (r == null) continue;
                Bounds b = r.bounds;
                if (first) { town = b; first = false; } else town.Encapsulate(b);
                if (p.model.StartsWith("PROC"))
                {
                    string[] spec = p.model.Split(':');
                    int floors = spec.Length > 1 ? int.Parse(spec[1]) : 7, style = spec.Length > 2 ? int.Parse(spec[2]) : 0;
                    var go = TSF_C2_CityBuilder.Build(p.block + "_Flats", root.transform, new Vector3(b.center.x, b.min.y, b.center.z), b.size.x, b.size.z, 0f,
                                                      floors, style, b.center.x > 0f ? 3 : 1, true, new System.Random(p.block.GetHashCode() & 0xffff), b.size.y);   // roof at the plot's real height (Watchers stand up there)
                    if (go != null) { r.enabled = false; dressed++; }
                    continue;
                }
                if (Fit(root.transform, p.model, b, p.tall, b.center.x > 0f) != null) { r.enabled = false; dressed++; }
            }

            // the dead city beyond Harlow: towers in the haze past the town limits (no colliders, never reachable)
            // (the shops span the walkable town; the towers stand 45-90 m beyond, silhouettes in the haze)
            foreach (string n in new[] { "BLK_Church", "BLK_Diner", "BLK_GasShop", "BLK_Ex_Roof" }) { Transform t = all.FirstOrDefault(x => x.name == n); if (t != null && t.GetComponent<Renderer>() != null) town.Encapsulate(t.GetComponent<Renderer>().bounds); }
            var rng = new System.Random(31);
            int skyline = 0;
            for (int i = 0; i < 0; i++)   // the old tower ring: replaced by the generated city (TSF_C2_CityBuilder)
            {
                float ang = i / 16f * Mathf.PI * 2f + (float)rng.NextDouble() * 0.3f;
                float rx = town.extents.x + 45f + (float)rng.NextDouble() * 45f, rz = town.extents.z + 45f + (float)rng.NextDouble() * 45f;
                var pos = new Vector3(town.center.x + Mathf.Cos(ang) * rx, town.min.y - 0.5f, town.center.z + Mathf.Sin(ang) * rz);
                bool blocked = false;                                                    // keep clear of the truck and the rail line
                foreach (string n in new[] { "SPAWN_Player", "MARK_Truck", "MARK_RailBridge" })
                { Transform k = all.FirstOrDefault(x => x.name == n); if (k != null && Vector2.Distance(new Vector2(k.position.x, k.position.z), new Vector2(pos.x, pos.z)) < 40f) blocked = true; }
                if (blocked) continue;
                string model = rng.NextDouble() < 0.55 ? "TSF_Bld_BrickTower" : "TSF_Bld_Apartment";
                GameObject go = Place(root.transform, model, pos, (float)rng.NextDouble() * 360f);
                if (go == null) continue;
                float s = (float)(0.9 + rng.NextDouble() * 0.9);
                go.transform.localScale = new Vector3(s, s * (float)(0.9 + rng.NextDouble() * 0.6), s);
                foreach (Collider c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                skyline++;
            }
            Debug.Log("[TSF C2] Buildings (8d): " + dressed + " shop blocks replaced, " + skyline + " skyline towers.");
        }

        /// <summary>Fit a model to a blockout footprint: long side to long side, the footprint's width and depth, height to suit.</summary>
        private static GameObject Fit(Transform parent, string model, Bounds footprint, bool tall, bool eastSide)
        {
            GameObject go = Place(parent, model, new Vector3(footprint.center.x, footprint.min.y, footprint.center.z), 0f);
            if (go == null) return null;
            Bounds mb = LocalBounds(go);
            bool modelLongZ = mb.size.z >= mb.size.x, footLongZ = footprint.size.z >= footprint.size.x;
            float yaw = (modelLongZ == footLongZ ? 0f : 90f) + (eastSide ? 180f : 0f);       // turn the faces towards Main Street
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            float sx = footprint.size.x / Mathf.Max(0.1f, (yaw % 180f == 0f) ? mb.size.x : mb.size.z);
            float sz = footprint.size.z / Mathf.Max(0.1f, (yaw % 180f == 0f) ? mb.size.z : mb.size.x);
            float sy = tall ? Mathf.Max(sx, sz) : footprint.size.y / Mathf.Max(0.1f, mb.size.y);
            // scale is applied in the model's own axes
            go.transform.localScale = (yaw % 180f == 0f) ? new Vector3(sx, sy, sz) : new Vector3(sz, sy, sx);
            // sit it so its base centre lands on the footprint
            Physics.SyncTransforms();
            Bounds wb = WorldBounds(go);
            go.transform.position += new Vector3(footprint.center.x - wb.center.x, footprint.min.y - wb.min.y, footprint.center.z - wb.center.z);
            return go;
        }

        private static Bounds LocalBounds(GameObject go)
        {
            Quaternion r = go.transform.rotation; Vector3 s = go.transform.localScale; Vector3 p = go.transform.position;
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity); go.transform.localScale = Vector3.one;
            Bounds b = WorldBounds(go);
            go.transform.SetPositionAndRotation(p, r); go.transform.localScale = s;
            return b;
        }

        private static Bounds WorldBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            Bounds b = rs[0].bounds;
            foreach (Renderer r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        private static GameObject Place(Transform parent, string model, Vector3 pos, float yaw)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + model + ".fbx");
            if (asset == null) { Debug.LogWarning("[TSF C2] Missing building " + model); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                Material[] ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++) ms[i] = Dressed(ms[i]);
                r.sharedMaterials = ms;
            }
            return go;
        }

        private static void Prepare(string path)
        {
            var mi = AssetImporter.GetAtPath(path) as ModelImporter;
            if (mi == null) return;
            if (mi.importCameras || mi.importLights || mi.importAnimation)
            {
                mi.importCameras = false; mi.importLights = false; mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None;
                mi.SaveAndReimport();
            }
        }

        /// <summary>The building's own textures (Buildings/Tex/&lt;material&gt;_base / _normal) on a URP Lit material, weathered and damp.</summary>
        private static Material Dressed(Material src)
        {
            if (src == null) return null;
            string key = System.Text.RegularExpressions.Regex.Replace(src.name.Replace(" (Instance)", ""), "[^A-Za-z0-9_]+", "_");
            string matDir = Dir + "Mats";
            if (!AssetDatabase.IsValidFolder(matDir)) AssetDatabase.CreateFolder(Dir.TrimEnd('/'), "Mats");
            string path = matDir + "/" + key + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            Texture2D baseTex = Tex(key + "_base", false), normal = Tex(key + "_normal", true);
            bool glass = key.ToLowerInvariant().Contains("glass") || key.ToLowerInvariant().Contains("window");
            m.SetTexture("_BaseMap", baseTex);
            m.SetColor("_BaseColor", baseTex != null ? new Color(0.8f, 0.79f, 0.77f) : new Color(0.35f, 0.34f, 0.33f));
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); } else { m.SetTexture("_BumpMap", null); m.DisableKeyword("_NORMALMAP"); }
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", glass ? 0.8f : 0.3f);
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Texture2D Tex(string name, bool normal)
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
    }
}
