using System.Collections.Generic;
using System.Linq;
using TSF.Gameplay;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2, step 8c: nature taking the town back (a "years after" look, not a jungle). Grass clumps (Poly Haven,
    /// CC0) grow thick on open ground, the embankment, the back lot and the square, along kerbs and building bases, in
    /// sidewalk cracks, and in sparse tufts in the road; patches shift between green and dry. Ivy curtains (Sketchfab,
    /// CC BY) hang from the tops of shop and church walls. Grass is drawn by TSF_FoliageInstancer (instanced, no
    /// colliders); nothing grows indoors, in the flood or the river, or on the creatures' basement floor.
    /// </summary>
    public static class TSF_C2_FoliageBuilder
    {
        private const string Dir = "Assets/Art/Ch2/Foliage/";
        public const string Credits = "Grass Medium 01 by Rico Cilliers and Rob Tuytel (Poly Haven, CC0); Ivy by dangry (CC BY).";

        public static void AddToOpenScene()
        {
            var old = GameObject.Find("TSF_C2_Foliage");
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("TSF_C2_Foliage");

            Mesh tall = MeshOf("TSF_Grass_Tall"), mixed = MeshOf("TSF_Grass_Mixed"), shortG = MeshOf("TSF_Grass_Short");
            if (tall == null || mixed == null || shortG == null) { Debug.LogWarning("[TSF C2] Grass meshes missing in " + Dir); return; }
            Material green = GrassMat("TSF_C2_GrassGreen", "TSF_Grass_Green.png", new Color(0.62f, 0.68f, 0.58f));
            Material dry = GrassMat("TSF_C2_GrassDry", "TSF_Grass_Dry.png", new Color(0.7f, 0.66f, 0.55f));
            // kinds: 0 tall-green 1 tall-dry 2 mixed-green 3 mixed-dry 4 short-green 5 short-dry
            Mesh[] meshes = { tall, tall, mixed, mixed, shortG, shortG };
            Material[] mats = { green, dry, green, dry, green, dry };

            Physics.SyncTransforms();
            var waters = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Where(t => t.name.StartsWith("WATER_") && t.GetComponent<Renderer>() != null)
                .Select(t => t.GetComponent<Renderer>().bounds).ToList();
            Bounds town = new Bounds();
            bool first = true;
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
                if (t.name.StartsWith("BLK_Ground") && t.GetComponent<Renderer>() != null) { if (first) { town = t.GetComponent<Renderer>().bounds; first = false; } else town.Encapsulate(t.GetComponent<Renderer>().bounds); }
            if (first) { Debug.LogWarning("[TSF C2] No ground found for foliage."); return; }
            town.Expand(new Vector3(-6f, 0f, -6f));

            var rng = new System.Random(77);
            var cells = new Dictionary<(int, int, int), TSF_FoliageInstancer.Cell>();
            const float step = 1.5f, cellSize = 24f;
            int count = 0;
            for (float x = town.min.x; x < town.max.x; x += step)
                for (float z = town.min.z; z < town.max.z; z += step)
                {
                    float px = x + (float)rng.NextDouble() * step, pz = z + (float)rng.NextDouble() * step;
                    if (!Physics.Raycast(new Vector3(px, town.max.y + 40f, pz), Vector3.down, out RaycastHit hit, 120f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    string n = hit.collider.name;
                    if (hit.normal.y < 0.8f) continue;
                    if (InWater(waters, hit.point)) continue;
                    float density = Density(n, hit);
                    if (density <= 0f) continue;
                    // nothing under a roof (indoors, under the gas canopy)
                    if (Physics.Raycast(hit.point + Vector3.up * 0.3f, Vector3.up, 12f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    // thicker against walls and kerbs
                    if (NearWall(hit.point)) density += 0.35f;
                    // big soft patches: some streets bare, some overgrown
                    float patch = Mathf.PerlinNoise(px * 0.045f + 11f, pz * 0.045f + 7f);
                    density *= Mathf.Lerp(0.35f, 1.5f, patch);
                    if (rng.NextDouble() > density) continue;

                    bool lush = n.StartsWith("BLK_Ground") || n.StartsWith("BLK_RailEmbankment") || n.StartsWith("BLK_BackLot") || n.StartsWith("BLK_TownSquare") || n.StartsWith("BLK_Bank");
                    int size = lush ? (rng.NextDouble() < 0.55 ? 0 : 1) : (rng.NextDouble() < 0.6 ? 2 : 1);   // 0 tall, 1 mixed, 2 short
                    bool isDry = Mathf.PerlinNoise(px * 0.09f + 40f, pz * 0.09f) > 0.55f;
                    int kind = size * 2 + (isDry ? 1 : 0);
                    float s = (float)(0.8 + rng.NextDouble() * 0.55) * (lush ? 1.15f : 0.95f);
                    var m = Matrix4x4.TRS(hit.point - Vector3.up * 0.02f, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), new Vector3(s, s * (float)(0.85 + rng.NextDouble() * 0.4), s));
                    var key = (Mathf.FloorToInt(px / cellSize), Mathf.FloorToInt(pz / cellSize), kind);
                    if (!cells.TryGetValue(key, out var cell))
                    {
                        cell = new TSF_FoliageInstancer.Cell { kind = kind, center = new Vector3((key.Item1 + 0.5f) * cellSize, hit.point.y, (key.Item2 + 0.5f) * cellSize) };
                        cells[key] = cell;
                    }
                    cell.matrices.Add(m);
                    count++;
                }
            var inst = root.AddComponent<TSF_FoliageInstancer>();
            inst.Configure(meshes, mats, cells.Values.ToList(), 48f);
            EditorUtility.SetDirty(inst);

            int ivy = PlaceIvy(root.transform, rng);
            Debug.Log("[TSF C2] Foliage (8c): " + count + " grass clumps in " + cells.Count + " cells, " + ivy + " ivy curtains.");
        }

        private static float Density(string n, RaycastHit hit)
        {
            if (n.StartsWith("BLK_Ground") || n.StartsWith("BLK_RailEmbankment") || n.StartsWith("BLK_BackLot")) return 0.5f;
            if (n.StartsWith("BLK_TownSquare") || n.StartsWith("BLK_Bank")) return 0.4f;
            if (n.StartsWith("BLK_Sidewalk") || n.StartsWith("BLK_RiverPath") || n.StartsWith("BLK_RailRamp")) return 0.2f;
            if (n.StartsWith("BLK_MainStreet") || n.StartsWith("BLK_CrossStreet") || n.StartsWith("BLK_Road_"))
            {
                // tufts in the cracks, more towards the kerb
                Bounds b = hit.collider.bounds;
                float edge = b.size.x < b.size.z ? Mathf.Min(hit.point.x - b.min.x, b.max.x - hit.point.x) : Mathf.Min(hit.point.z - b.min.z, b.max.z - hit.point.z);
                return edge < 1.3f ? 0.3f : 0.045f;
            }
            return 0f;   // roofs, floors, bridges, rails, the basement...
        }

        private static bool InWater(List<Bounds> waters, Vector3 p)
        {
            foreach (Bounds w in waters)
                if (p.x > w.min.x && p.x < w.max.x && p.z > w.min.z && p.z < w.max.z && p.y < w.max.y + 0.35f) return true;
            return false;
        }

        private static bool NearWall(Vector3 p)
        {
            Vector3 o = p + Vector3.up * 0.4f;
            foreach (Vector3 d in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                if (Physics.Raycast(o, d, 1.1f, ~0, QueryTriggerInteraction.Ignore)) return true;
            return false;
        }

        private static int PlaceIvy(Transform parent, System.Random rng)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "TSF_Ivy.fbx");
            if (asset == null) return 0;
            Material ivyMat = IvyMat();
            int placed = 0;
            string[] walls = { "BLK_ShopW_", "BLK_ShopE_", "BLK_Diner", "BLK_GasShop", "BLK_EastBoarded", "BLK_Church", "BLK_Hardware_Front", "BLK_Hardware_WallS", "BLK_Hardware_WallN" };
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Where(t => walls.Any(w => t.name.StartsWith(w)) && t.GetComponent<Renderer>() != null && t.GetComponent<Renderer>().enabled))   // not on blocks a real building replaced
            {
                Bounds b = t.GetComponent<Renderer>().bounds;
                foreach (Vector3 normal in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                {
                    Vector3 along = Vector3.Cross(Vector3.up, normal);
                    float half = Mathf.Abs(along.x) * b.extents.x + Mathf.Abs(along.z) * b.extents.z;
                    float depth = Mathf.Abs(normal.x) * b.extents.x + Mathf.Abs(normal.z) * b.extents.z;
                    for (float a = -half + 1.5f; a < half - 1.2f; a += 3.5f)
                    {
                        if (rng.NextDouble() > 0.38) continue;
                        Vector3 top = new Vector3(b.center.x, b.max.y - 0.05f, b.center.z) + normal * (depth + 0.02f) + along * (a + (float)rng.NextDouble());
                        Vector3 probe = top + normal * 1.5f - Vector3.up * 2f;
                        if (Physics.Raycast(top + normal * 0.3f + Vector3.down * 0.5f, normal, 1.2f, ~0, QueryTriggerInteraction.Ignore)) continue;   // another wall right there
                        if (Physics.Raycast(probe, Vector3.up, 15f, ~0, QueryTriggerInteraction.Ignore)) continue;                                      // the face is indoors
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
                        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                        go.name = "Ivy"; go.transform.SetParent(parent, false);
                        go.transform.SetPositionAndRotation(top, Quaternion.LookRotation(normal));
                        float s = (float)(0.9 + rng.NextDouble() * 0.8);
                        go.transform.localScale = new Vector3(s, s * (float)(1.0 + rng.NextDouble() * 0.7), s);
                        foreach (Renderer r in go.GetComponentsInChildren<Renderer>()) { r.sharedMaterial = ivyMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
                        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                        placed++;
                    }
                }
            }
            return placed;
        }

        private static Mesh MeshOf(string model)
        {
            string path = Dir + model + ".fbx";
            var mi = AssetImporter.GetAtPath(path) as ModelImporter;
            if (mi != null && (mi.materialImportMode != ModelImporterMaterialImportMode.None || mi.importAnimation))
            {
                mi.materialImportMode = ModelImporterMaterialImportMode.None; mi.importAnimation = false; mi.importCameras = false; mi.importLights = false;
                mi.SaveAndReimport();
            }
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().FirstOrDefault();
        }

        private static Texture2D Tex(string file, bool normal, bool alpha)
        {
            string p = Dir + file;
            var ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (ti == null) return null;
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (alpha && !ti.alphaIsTransparency) { ti.alphaIsTransparency = true; ti.mipMapsPreserveCoverage = true; ti.alphaTestReferenceValue = 0.4f; dirty = true; }
            if (ti.maxTextureSize > 1024) { ti.maxTextureSize = 1024; dirty = true; }
            if (dirty) ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        private static Material Cutout(string name, Texture2D baseTex, Texture2D normal, Color tint, float smooth)
        {
            string path = Dir + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetTexture("_BaseMap", baseTex); m.SetColor("_BaseColor", tint);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.4f); m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0f); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material GrassMat(string name, string file, Color tint) => Cutout(name, Tex(file, false, true), null, tint, 0.3f);
        private static Material IvyMat() => Cutout("TSF_C2_Ivy", Tex("TSF_Ivy_Base.png", false, true), Tex("TSF_Ivy_Normal.png", true, false), new Color(0.6f, 0.68f, 0.56f), 0.35f);
    }
}
