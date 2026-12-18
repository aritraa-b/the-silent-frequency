using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// R2 — realistic ground. A 200 x 200 m Unity Terrain sampled from the original ground (and the outer forest ring),
    /// so every route and height is unchanged; four Poly Haven layers (pine-needle forest floor, dirt road along the
    /// paths, gravel clearing, moss), painted from a splat map; dry grass cards that wave in the wind. The old ground
    /// mesh, outer skirt, path meshes and low-poly grass are hidden (the old ground's collider is replaced by the
    /// terrain's).
    /// </summary>
    public static class TSF_R2_TerrainBuilder
    {
        private const string Dir = "Assets/Art/Real/Terrain/";
        private static readonly string[] LayerNames = { "ForestFloor", "RoadDirt", "Gravel", "Moss" };

        [System.Serializable] private class Meta { public float[] position, size; public int heightRes, alphaRes, detailRes; }

        public static void AddToOpenScene()
        {
            string root = Directory.GetCurrentDirectory() + "/";
            var meta = JsonUtility.FromJson<Meta>(File.ReadAllText(root + Dir + "TSF_Terrain.json"));
            var layerInfo = File.ReadAllText(root + Dir + "Layers/layers.json");

            // terrain data
            string tdPath = Dir + "TSF_TerrainData.asset";
            var td = AssetDatabase.LoadAssetAtPath<TerrainData>(tdPath);
            if (td == null) { td = new TerrainData(); AssetDatabase.CreateAsset(td, tdPath); }
            td.heightmapResolution = meta.heightRes;
            td.size = new Vector3(meta.size[0], meta.size[1], meta.size[2]);
            byte[] raw = File.ReadAllBytes(root + Dir + "TSF_Terrain_Height.bytes");
            int n = meta.heightRes;
            var h = new float[n, n];
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    int k = (i * n + j) * 2;
                    h[i, j] = (raw[k] | (raw[k + 1] << 8)) / 65535f;
                }
            td.SetHeights(0, 0, h);

            // layers
            var layers = new List<TerrainLayer>();
            foreach (string name in LayerNames)
            {
                string lp = Dir + "Layers/" + name + ".terrainlayer";
                var tl = AssetDatabase.LoadAssetAtPath<TerrainLayer>(lp);
                if (tl == null) { tl = new TerrainLayer(); AssetDatabase.CreateAsset(tl, lp); }
                tl.diffuseTexture = Tex(Dir + "Layers/" + name + "_Albedo.png", true, false);
                tl.normalMapTexture = Tex(Dir + "Layers/" + name + "_Normal.png", false, true);
                tl.maskMapTexture = Tex(Dir + "Layers/" + name + "_Mask.png", false, false);
                float tile = Tile(layerInfo, name);
                tl.tileSize = new Vector2(tile, tile);
                tl.normalScale = 1f;
                tl.metallic = 0f;
                tl.smoothness = 1f;
                tl.maskMapRemapMin = Vector4.zero;
                tl.maskMapRemapMax = Vector4.one;
                EditorUtility.SetDirty(tl);
                layers.Add(tl);
            }
            td.terrainLayers = layers.ToArray();

            // splat
            int a = meta.alphaRes;
            td.alphamapResolution = a;
            var splat = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            splat.LoadImage(File.ReadAllBytes(root + Dir + "Data/TSF_Terrain_Splat.png"));
            var maps = new float[a, a, 4];
            for (int z = 0; z < a; z++)
                for (int x = 0; x < a; x++)
                {
                    Color c = splat.GetPixel(x, a - 1 - z);
                    float s = c.r + c.g + c.b + c.a;
                    if (s <= 0.001f) { maps[z, x, 0] = 1f; continue; }
                    maps[z, x, 0] = c.r / s; maps[z, x, 1] = c.g / s; maps[z, x, 2] = c.b / s; maps[z, x, 3] = c.a / s;
                }
            td.SetAlphamaps(0, 0, maps);
            Object.DestroyImmediate(splat);

            // grass
            int d = meta.detailRes;
            td.SetDetailResolution(d, 16);
            var proto = new DetailPrototype
            {
                prototypeTexture = Tex(Dir + "TSF_GrassCard.png", true, false, true),
                renderMode = DetailRenderMode.Grass,
                usePrototypeMesh = false,
                healthyColor = new Color(0.86f, 0.88f, 0.82f),
                dryColor = new Color(0.78f, 0.7f, 0.56f),
                minWidth = 0.55f, maxWidth = 1.0f,
                minHeight = 0.32f, maxHeight = 0.62f,
                noiseSpread = 0.35f,
            };
            td.detailPrototypes = new[] { proto };
            var grass = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            grass.LoadImage(File.ReadAllBytes(root + Dir + "Data/TSF_Terrain_Grass.png"));
            var dens = new int[d, d];
            for (int z = 0; z < d; z++)
                for (int x = 0; x < d; x++)
                    dens[z, x] = Mathf.RoundToInt(grass.GetPixel(x, d - 1 - z).r * 5f);
            td.SetDetailLayer(0, 0, 0, dens);
            Object.DestroyImmediate(grass);
            td.wavingGrassStrength = 0.3f; td.wavingGrassAmount = 0.35f; td.wavingGrassSpeed = 0.35f;
            td.wavingGrassTint = new Color(0.75f, 0.76f, 0.7f);
            EditorUtility.SetDirty(td);
            AssetDatabase.SaveAssets();

            // terrain object
            GameObject old = GameObject.Find("TSF_Terrain_Real");
            if (old != null) Object.DestroyImmediate(old);
            GameObject go = Terrain.CreateTerrainGameObject(td);
            go.name = "TSF_Terrain_Real";
            go.transform.position = new Vector3(meta.position[0], meta.position[1], meta.position[2]);
            var terrain = go.GetComponent<Terrain>();
            string matPath = Dir + "TSF_TerrainLit.mat";
            var tmat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (tmat == null)
            {
                Shader ts = Shader.Find("Universal Render Pipeline/Terrain/Lit");
                if (ts != null) { tmat = new Material(ts); AssetDatabase.CreateAsset(tmat, matPath); }
            }
            if (tmat != null) terrain.materialTemplate = tmat;
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 5f;
            terrain.basemapDistance = 90f;
            terrain.detailObjectDistance = 45f;
            terrain.detailObjectDensity = 0.9f;
            terrain.treeDistance = 400f;
            terrain.treeBillboardDistance = 60f;
            terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic);

            // hide what the terrain replaces
            int hidden = 0;
            // the old ground is the "TSF_Terrain" prefab instance (older scenes: "TSF_Terrain_Base")
            foreach (string groundName in new[] { "TSF_Terrain", "TSF_Terrain_Base" })
            {
                GameObject baseGround = GameObject.Find(groundName);
                if (baseGround == null || baseGround == go) continue;
                foreach (Renderer r in baseGround.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; hidden++; }
                foreach (Collider c in baseGround.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            }
            // flat dirt patches painted on the old ground (the splat map now draws the dirt)
            foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
            {
                if (!r.enabled || r.sharedMaterials.Length != 1 || r.sharedMaterial == null) continue;
                if (r.sharedMaterial.name != "TSF_Mat_Soil_Dirt") continue;
                Bounds b = r.bounds;
                if (b.size.y < 0.35f && Mathf.Max(b.size.x, b.size.z) > 1.5f) { r.enabled = false; hidden++; Debug.Log("[TSF R2] hid flat dirt patch " + r.name); }
            }
            GameObject skirt = GameObject.Find("TSF_Env_Skirt");
            if (skirt != null) foreach (Renderer r in skirt.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; hidden++; }
            GameObject paths = GameObject.Find("TSF_Paths");
            if (paths != null) foreach (Renderer r in paths.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; hidden++; }
            GameObject forest = GameObject.Find("TSF_Env_Forest");
            if (forest != null)
                foreach (Renderer r in forest.GetComponentsInChildren<Renderer>(true))
                    if (r.name.StartsWith("TSF_Env_Grass_") || r.name.StartsWith("TSF_Env_ReplGrass_")) { r.enabled = false; hidden++; }
            Debug.Log("[TSF R2] Realistic terrain built (" + n + "² heights, 4 layers, grass); " + hidden + " old ground/path/grass renderers hidden.");
        }

        private static float Tile(string json, string name)
        {
            int i = json.IndexOf("\"" + name + "\"");
            if (i < 0) return 3f;
            int t = json.IndexOf("\"tile\":", i);
            int e = json.IndexOfAny(new[] { ',', '}' }, t + 7);
            return float.TryParse(json.Substring(t + 7, e - t - 7).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : 3f;
        }

        private static Texture2D Tex(string path, bool srgb, bool normal, bool alpha = false)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null)
            {
                bool ch = false;
                var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType != type) { ti.textureType = type; ch = true; }
                if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; ch = true; }
                if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; ch = true; }
                if (alpha && !ti.alphaIsTransparency) { ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ch = true; }
                if (ch) ti.SaveAndReimport();
            }
            else Debug.LogError("[TSF R2] Missing texture: " + path);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        [MenuItem("TSF/R2/Build Realistic Terrain In Open Scene")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF R2] Stop Play mode first."); return; }
            AddToOpenScene();
            if (GameObject.Find("TSF_NavMeshSurface") != null) TSF_U5a_ListenerBuilder.BakeNavMesh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
