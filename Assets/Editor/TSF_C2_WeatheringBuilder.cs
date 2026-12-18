using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace TSF.Editor
{
    /// <summary>
    /// Polish round 2: Harlow's buildings were clean boxes. This step weathers every outside wall in the play area:
    ///  - rain streaks running down from the roofline (dark, uneven, some long, some short),
    ///  - grime and moss climbing from the ground (splash-back dirt, green damp patches),
    ///  - extra ivy on the real buildings (the foliage step only covers the blockout blocks those buildings replaced).
    /// Walls are found by raycasting at each tall collider's four sides, so it works on any building. Faces under a
    /// roof (indoors) are skipped. The streak and grime images are generated here (no downloads); the decals need
    /// URP's Decal renderer feature, which this step adds to the PC renderer (screen-space: cheap, albedo only).
    /// Runs after Polish in TSF_C2_BlockoutBuilder.Build().
    /// </summary>
    public static class TSF_C2_WeatheringBuilder
    {
        private const string Dir = "Assets/Art/Ch2/Weathering/";
        private const string RendererPath = "Assets/Settings/PC_Renderer.asset";
        private const int MaxDecals = 520;

        public static void AddToOpenScene()
        {
            Weather("TSF_C2_Weathering", PlayArea(), 3.5f, c => true, 1218, "[TSF C2]");
        }

        /// <summary>Chapter 1 has no rebuild chain: this weathers the radio station (and anything built within 30 m of
        /// it) in the open Chapter 1 scene and saves it. Safe to run again: it replaces its own previous pass.</summary>
        [MenuItem("TSF/Look/Weather Chapter 1 Station")]
        public static void WeatherChapter1()
        {
            const string ch1 = "Assets/Scenes/TSF_U3a_RadioTest.unity";
            var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
            if (scene.path != ch1)
            {
                if (!Application.isBatchMode && !UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ch1);
            }
            var st = GameObject.Find("TSF_Real_Station");
            Vector3 c = st != null ? st.transform.position : new Vector3(0f, 0f, -6.5f);
            var area = new Bounds(c, new Vector3(60f, 400f, 60f));
            Weather("TSF_Ch1_Weathering", area, 2.4f, col => !col.name.Contains("Terrain") && !col.name.Contains("Rock") && !col.name.Contains("Tree"), 1129, "[TSF Look]");
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
        }

        private static void Weather(string rootName, Bounds area, float minWallHeight, System.Func<Collider, bool> accept, int seed, string logTag)
        {
            var old = GameObject.Find(rootName); if (old != null) Object.DestroyImmediate(old);
            EnsureDecalFeature();
            System.IO.Directory.CreateDirectory(Dir);
            Material streaks = DecalMat("TSF_C2_RainStreaks", StreakTexture());
            Material grime = DecalMat("TSF_C2_GroundGrime", GrimeTexture());
            var ivyAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Ch2/Foliage/TSF_Ivy.fbx");
            var ivyMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Ch2/Foliage/TSF_C2_Ivy.mat");

            // weeds at the foot of every wall (v1.2 overgrowth pass)
            Mesh[] weeds = { WeedMesh("TSF_Grass_Mixed"), WeedMesh("TSF_Grass_Tall"), WeedMesh("TSF_Grass_Short") };
            var weedGreen = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Ch2/Foliage/TSF_C2_GrassGreen.mat");
            var weedDry = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Ch2/Foliage/TSF_C2_GrassDry.mat");

            var root = new GameObject(rootName);
            var rng = new System.Random(seed);
            int nStreak = 0, nGrime = 0, nIvy = 0, nWeed = 0;
            var seen = new HashSet<Collider>();

            foreach (Collider c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude))
            {
                if (nStreak + nGrime >= MaxDecals) break;
                if (c.isTrigger || !seen.Add(c) || !accept(c)) continue;
                if (c.transform.root.name == rootName) continue;
                Bounds b = c.bounds;
                if (b.size.y < minWallHeight || b.size.y > 40f) continue;                      // walls of buildings, not kerbs or the mast
                float foot = Mathf.Max(b.size.x, b.size.z);
                if (foot < 3f || foot > 90f) continue;
                if (!area.Contains(new Vector3(b.center.x, area.center.y, b.center.z))) continue;   // the dead city beyond the walls
                string nm = c.name;
                if (nm.StartsWith("LADDER") || nm.StartsWith("EDGE") || nm.Contains("Mast") || nm.Contains("Invisible") || nm.Contains("Bound")) continue;

                foreach (Vector3 n in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                {
                    Vector3 along = Vector3.Cross(Vector3.up, n);
                    float half = Mathf.Abs(along.x) * b.extents.x + Mathf.Abs(along.z) * b.extents.z;
                    float depth = Mathf.Abs(n.x) * b.extents.x + Mathf.Abs(n.z) * b.extents.z;
                    for (float a = -half + 0.8f; a < half - 0.6f; a += 2.6f)
                    {
                        if (nStreak + nGrime >= MaxDecals) break;
                        float jitter = (float)(rng.NextDouble() - 0.5) * 1.2f;
                        Vector3 outside = b.center + n * (depth + 1.5f) + along * (a + jitter);
                        // the wall at chest height: a real outside face of this collider
                        Vector3 o = new Vector3(outside.x, b.min.y + 1.3f, outside.z);
                        if (!Physics.Raycast(o, -n, out RaycastHit hit, 3f, ~0, QueryTriggerInteraction.Ignore) || hit.collider != c) continue;
                        if (Mathf.Abs(hit.normal.y) > 0.25f) continue;
                        Vector3 wn = hit.normal; wn.y = 0f; wn.Normalize();
                        if (Physics.Raycast(hit.point + wn * 0.6f, Vector3.up, 30f, ~0, QueryTriggerInteraction.Ignore)) continue;   // indoors / under a roof

                        float top = RoofAt(hit.point - wn * 0.15f, b.max.y);
                        float wallH = top - b.min.y;

                        // rain streaks from the roofline, most of the way along every wall
                        if (wallH > minWallHeight - 0.5f && rng.NextDouble() < 0.72)
                        {
                            float h = Mathf.Min(wallH - 0.3f, (float)(2.5 + rng.NextDouble() * 4.5));
                            float w = (float)(1.4 + rng.NextDouble() * 1.8);
                            Vector3 p = new Vector3(hit.point.x, top - h * 0.5f - 0.05f, hit.point.z);
                            Decal(root.transform, "Streaks", streaks, p, wn, w, h, (float)rng.NextDouble() < 0.5);
                            nStreak++;
                        }
                        // grime and moss from the ground up, continuous along the wall
                        {
                            float h = (float)(1.1 + rng.NextDouble() * 0.9);
                            float w = 3.4f;
                            float ground = GroundAt(hit.point + wn * 0.4f, b.min.y);
                            Vector3 p = new Vector3(hit.point.x, ground + h * 0.5f - 0.1f, hit.point.z);
                            Decal(root.transform, "Grime", grime, p, wn, w, h, (float)rng.NextDouble() < 0.5);
                            nGrime++;
                            // a strip of weeds pushing up where the wall meets the ground
                            if (weedGreen != null && weeds[0] != null)
                            {
                                int k = rng.Next(1, 4);
                                for (int j = 0; j < k; j++)
                                {
                                    Vector3 at = hit.point + wn * (float)(0.15 + rng.NextDouble() * 0.45) + along * (float)((rng.NextDouble() - 0.5) * 2.6);
                                    if (!Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out RaycastHit g, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                                    if (g.normal.y < 0.7f || Mathf.Abs(g.point.y - ground) > 0.6f) continue;
                                    var wgo = new GameObject("Weeds");
                                    wgo.transform.SetParent(root.transform, false);
                                    float sc = (float)(0.6 + rng.NextDouble() * 0.6);
                                    wgo.transform.SetPositionAndRotation(g.point - Vector3.up * 0.02f, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
                                    wgo.transform.localScale = new Vector3(sc, sc * (float)(0.8 + rng.NextDouble() * 0.6), sc);
                                    wgo.AddComponent<MeshFilter>().sharedMesh = weeds[rng.Next(weeds.Length)] ?? weeds[0];
                                    var mr = wgo.AddComponent<MeshRenderer>();
                                    mr.sharedMaterial = (weedDry != null && rng.NextDouble() < 0.3) ? weedDry : weedGreen;
                                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                                    GameObjectUtility.SetStaticEditorFlags(wgo, StaticEditorFlags.BatchingStatic);
                                    nWeed++;
                                }
                            }
                        }
                        // ivy hanging from the roofline on some walls
                        if (ivyAsset != null && wallH > minWallHeight + 0.5f && rng.NextDouble() < 0.3   // v1.2: much more ivy (overgrown look)
                            && OnWall(new Vector3(hit.point.x, top - 0.8f, hit.point.z), wn, c)
                            && OnWall(new Vector3(hit.point.x, top - 2.2f, hit.point.z), wn, c))   // flush with the wall under it, never hanging in the air
                        {
                            var go = (GameObject)PrefabUtility.InstantiatePrefab(ivyAsset);
                            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                            go.name = "Ivy"; go.transform.SetParent(root.transform, false);
                            go.transform.SetPositionAndRotation(new Vector3(hit.point.x, top - 0.05f, hit.point.z) + wn * 0.02f, Quaternion.LookRotation(wn));
                            float s = (float)(0.9 + rng.NextDouble() * 0.8);
                            go.transform.localScale = new Vector3(s, s * (float)(1.0 + rng.NextDouble() * 0.8), s);
                            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
                            {
                                if (ivyMat != null) r.sharedMaterial = ivyMat;
                                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                            }
                            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
                            nIvy++;
                        }
                    }
                }
            }
            Debug.Log(logTag + " Weathering: " + nStreak + " rain-streak and " + nGrime + " grime/moss decals, " + nIvy + " more ivy curtains, " + nWeed + " weed clumps.");
        }

        private static bool OnWall(Vector3 p, Vector3 wallNormal, Collider wall)
        {
            return Physics.Raycast(p + wallNormal * 0.6f, -wallNormal, out RaycastHit h, 0.9f, ~0, QueryTriggerInteraction.Ignore) && h.collider == wall;
        }

        private static Mesh WeedMesh(string model)
        {
            string path = "Assets/Art/Ch2/Foliage/" + model + ".fbx";
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path)) if (o is Mesh m) return m;
            return null;
        }

        // ------------------------------------------------------------------ placement helpers

        private static Bounds PlayArea()
        {
            bool any = false; Bounds a = new Bounds();
            foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
            {
                if (!r.name.StartsWith("BLK_")) continue;
                if (!any) { a = r.bounds; any = true; } else a.Encapsulate(r.bounds);
            }
            if (!any) a = new Bounds(Vector3.zero, new Vector3(300f, 100f, 300f));
            a.Expand(new Vector3(6f, 200f, 6f));
            return a;
        }

        /// <summary>The top of the wall just inside its face (parapets and stepped roofs included).</summary>
        private static float RoofAt(Vector3 justInside, float fallback)
        {
            Vector3 from = new Vector3(justInside.x, fallback + 2f, justInside.z);
            return Physics.Raycast(from, Vector3.down, out RaycastHit h, fallback + 2f - justInside.y, ~0, QueryTriggerInteraction.Ignore) ? h.point.y : fallback;
        }

        private static float GroundAt(Vector3 outside, float fallback)
        {
            return Physics.Raycast(outside + Vector3.up * 1.5f, Vector3.down, out RaycastHit h, 4f, ~0, QueryTriggerInteraction.Ignore) ? h.point.y : fallback;
        }

        private static void Decal(Transform parent, string name, Material mat, Vector3 pos, Vector3 wallNormal, float w, float h, bool mirror)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos + wallNormal * 0.1f, Quaternion.LookRotation(-wallNormal, Vector3.up));   // a thin box: it must not stain Elias walking past
            var d = go.AddComponent<DecalProjector>();
            d.material = mat;
            d.size = new Vector3(w, h, 0.38f);
            d.pivot = Vector3.zero;
            d.uvScale = new Vector2(mirror ? -1f : 1f, 1f);
            d.uvBias = new Vector2(mirror ? 1f : 0f, 0f);
            d.drawDistance = 70f;
            d.fadeScale = 0.85f;
            d.startAngleFade = 60f; d.endAngleFade = 80f;   // only the wall itself, never the ground or a ledge
        }

        // ------------------------------------------------------------------ assets

        private static void EnsureDecalFeature()
        {
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (data == null) { Debug.LogWarning("[TSF C2] " + RendererPath + " not found: decals will not draw."); return; }
            DecalRendererFeature feature = null;
            foreach (var f in data.rendererFeatures) if (f is DecalRendererFeature df) feature = df;
            if (feature == null)
            {
                feature = ScriptableObject.CreateInstance<DecalRendererFeature>();
                feature.name = "Decal";
                AssetDatabase.AddObjectToAsset(feature, data);
                data.rendererFeatures.Add(feature);
            }
            var so = new SerializedObject(feature);
            var tech = so.FindProperty("m_Settings.technique");
            if (tech != null) tech.enumValueIndex = 2;                        // ScreenSpace: no extra depth-normal prepass
            var dist = so.FindProperty("m_Settings.maxDrawDistance");
            if (dist != null) dist.floatValue = 80f;
            so.ApplyModifiedPropertiesWithoutUndo();
            feature.SetActive(true);
            data.SetDirty();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
        }

        private static Material DecalMat(string name, Texture2D tex)
        {
            string path = Dir + name + ".mat";
            var shader = Shader.Find("Shader Graphs/Decal");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else m.shader = shader;
            m.SetTexture("Base_Map", tex);
            if (m.HasProperty("Normal_Blend")) m.SetFloat("Normal_Blend", 0f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Texture2D SaveTex(string file, Color[] px, int w, int h)
        {
            string path = Dir + file;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels(px); t.Apply();
            System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            if (ti != null) { ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.mipmapEnabled = true; ti.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Dark rain runs from the top edge: uneven columns, each with its own length, thicker near the top,
        /// breaking up as they go down. 256 wide, 512 tall (v = 1 is the roofline).</summary>
        private static Texture2D StreakTexture()
        {
            const int W = 256, H = 512;
            var px = new Color[W * H];
            var col = new Color(0.03f, 0.028f, 0.024f);   // near black: has to read on dark brick too
            for (int x = 0; x < W; x++)
            {
                float u = x / (float)W;
                float strength = Mathf.Clamp01(Mathf.PerlinNoise(u * 9f, 3.1f) * 1.8f - 0.3f) * Mathf.Clamp01(Mathf.PerlinNoise(u * 31f, 8.7f) * 1.6f - 0.1f);
                float length = 0.25f + Mathf.PerlinNoise(u * 13f, 21.3f) * 0.75f;      // fraction of the height this run reaches
                float edge = Mathf.SmoothStep(0f, 1f, Mathf.Min(u, 1f - u) * 6f);        // fade at the sides
                for (int y = 0; y < H; y++)
                {
                    float v = y / (H - 1f);
                    float fromTop = 1f - v;
                    float run = 1f - Mathf.SmoothStep(length * 0.6f, length, fromTop);
                    float breakup = Mathf.Lerp(0.55f, 1f, Mathf.PerlinNoise(u * 60f, v * 9f));
                    float lip = Mathf.SmoothStep(0.9f, 1f, v) * 0.35f;                     // a dark band right under the edge
                    float a = Mathf.Clamp01((strength * run * breakup * 1.3f + lip) * edge) * 0.92f;
                    px[y * W + x] = new Color(col.r, col.g, col.b, a);
                }
            }
            return SaveTex("TSF_C2_RainStreaks.png", px, W, H);
        }

        /// <summary>Splash-back dirt and damp moss rising from the ground: dense at the bottom, ragged top edge, green
        /// patches where it stays wet. 512 wide, 256 tall (v = 0 is the ground).</summary>
        private static Texture2D GrimeTexture()
        {
            const int W = 512, H = 256;
            var px = new Color[W * H];
            var dirt = new Color(0.05f, 0.045f, 0.035f);
            var moss = new Color(0.16f, 0.23f, 0.07f);   // lighter than the brick: green reads at night
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float u = x / (float)W, v = y / (H - 1f);
                    float line = 0.45f + Mathf.PerlinNoise(u * 7f, 1.7f) * 0.35f + Mathf.PerlinNoise(u * 25f, 4.2f) * 0.12f;   // ragged top
                    float body = 1f - Mathf.SmoothStep(line - 0.25f, line, v);
                    float mottle = Mathf.Lerp(0.5f, 1f, Mathf.PerlinNoise(u * 18f, v * 18f));
                    float edge = Mathf.SmoothStep(0f, 1f, Mathf.Min(u, 1f - u) * 5f);
                    float wet = Mathf.Clamp01(Mathf.PerlinNoise(u * 5f + 11f, v * 4f + 3f) * 2.2f - 0.7f) * Mathf.Lerp(1f, 0.4f, v);
                    Color c = Color.Lerp(dirt, moss, wet);
                    float a = Mathf.Clamp01(body * mottle * edge * 1.15f) * 0.92f;
                    px[y * W + x] = new Color(c.r, c.g, c.b, a);
                }
            return SaveTex("TSF_C2_GroundGrime.png", px, W, H);
        }
    }
}
