using System.Collections.Generic;
using TSF.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2, step 4: the rainy night. Adds the storm (TSF_Weather: rain cycle, noise multiplier, lightning and
    /// thunder, layered rain audio), camera-following rain and splash particles, drips under roof edges, wet streets
    /// and puddles, the streetlights (working, flickering and dead), red aircraft lights, the diner's dying neon, and a
    /// Chapter 2 night grade. Everything is placed from the blockout's markers (LAMP_, AVIATION_, NEON, DRIP_, PUDDLE_).
    /// </summary>
    public static class TSF_C2_WeatherBuilder
    {
        private const string Tex = "Assets/Art/Ch2/Weather/";
        private const string Snd = "Assets/Audio/Ch2/Weather/";

        private static AudioClip Clip(string file, bool loop)
        {
            string path = Snd + file;
            var ai = AssetImporter.GetAtPath(path) as AudioImporter;
            if (ai != null)
            {
                var s = ai.defaultSampleSettings;
                s.loadType = AudioClipLoadType.CompressedInMemory;
                s.compressionFormat = loop ? AudioCompressionFormat.ADPCM : AudioCompressionFormat.Vorbis;   // ADPCM loops without a gap
                s.quality = 0.7f;
                ai.defaultSampleSettings = s; ai.SaveAndReimport();
            }
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (c == null) Debug.LogError("[TSF C2 Weather] Missing sound: " + path);
            return c;
        }

        private static Texture2D Texture(string file)
        {
            string path = Tex + file;
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null) { ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.mipmapEnabled = true; ti.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material SaveMat(Material m, string name)
        {
            string path = Tex + name + ".mat";
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old != null) { old.shader = m.shader; old.CopyPropertiesFromMaterial(m); old.shaderKeywords = m.shaderKeywords; old.renderQueue = m.renderQueue; EditorUtility.SetDirty(old); return old; }
            AssetDatabase.CreateAsset(m, path); return m;
        }

        private static Material ParticleMat(string name, Texture2D tex, Color color)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", color);
            return SaveMat(m, name);
        }

        /// <summary>A URP Lit material from a Poly Haven set in Assets/Art/Ch2/Textures/&lt;id&gt;: colour (tinted), OpenGL normal map,
        /// tiled once per <paramref name="metres"/> (the blockout's UVs are world metres), uniform wet smoothness.</summary>
        private static Material PbrMat(string name, string id, float metres, float tint, float smooth)
        {
            string dir = "Assets/Art/Ch2/Textures/" + id + "/";
            Texture2D albedo = TexAsset(dir + id + "_Diffuse.jpg", false);
            Texture2D normal = TexAsset(dir + id + "_nor_gl.jpg", true);
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", new Color(tint, tint, tint * 1.03f));
            m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
            if (albedo != null) m.SetTexture("_BaseMap", albedo);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            Vector2 tile = Vector2.one / Mathf.Max(0.1f, metres);
            m.SetTextureScale("_BaseMap", tile); m.SetTextureScale("_BumpMap", tile);
            m.mainTextureScale = tile;
            return SaveMat(m, name);
        }

        private static Texture2D TexAsset(string path, bool normal)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) { Debug.LogWarning("[TSF C2] Missing texture " + path); return null; }
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (ti.maxTextureSize > 2048) { ti.maxTextureSize = 2048; dirty = true; }
            if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (ti.anisoLevel < 4) { ti.anisoLevel = 4; dirty = true; }
            if (dirty) ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>A soft-edged puddle: transparent, mirror-smooth water whose outline is an irregular noisy blob, so
        /// the blockout's square PUDDLE_ quads read as pools of rain on the road.</summary>
        /// <summary>The blockout puddles are thin boxes with world-scale UVs, which stretch the soft mask into a square.
        /// Each gets a flat quad over its top face instead (same object, name and transform), UVs 0–1, turned and
        /// mirrored per puddle so no two outlines match.</summary>
        private static void PuddleSurface(Renderer r, int seed)
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return;
            Bounds b = mf.sharedMesh.bounds;
            // the box's thin axis (its height) may be local Y or Z depending on the FBX axes: build on whichever it is,
            // on the face that points up in the world
            Vector3 sz = b.size;
            int thin = sz.x <= sz.y && sz.x <= sz.z ? 0 : (sz.y <= sz.z ? 1 : 2);
            int ua = thin == 0 ? 1 : 0, va = thin == 2 ? 1 : 2;
            Vector3 upLocal = r.transform.InverseTransformDirection(Vector3.up);
            float top = upLocal[thin] >= 0f ? b.max[thin] + 0.002f : b.min[thin] - 0.002f;
            Vector3 Corner(float uu, float vv) { var p = Vector3.zero; p[thin] = top; p[ua] = Mathf.Lerp(b.min[ua], b.max[ua], uu); p[va] = Mathf.Lerp(b.min[va], b.max[va], vv); return p; }
            var q = new Mesh { name = r.name + "_Surface" };
            q.vertices = new[] { Corner(0, 0), Corner(1, 0), Corner(0, 1), Corner(1, 1) };
            Vector2[] uv = { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            int turn = seed % 4; bool flip = (seed / 4) % 2 == 1;
            for (int i = 0; i < 4; i++)
            {
                Vector2 c = uv[i] - new Vector2(0.5f, 0.5f);
                for (int k = 0; k < turn; k++) c = new Vector2(-c.y, c.x);
                if (flip) c.x = -c.x;
                uv[i] = c + new Vector2(0.5f, 0.5f);
            }
            q.uv = uv;
            int[] tri = { 0, 2, 1, 1, 2, 3 };
            Vector3 w0 = r.transform.TransformPoint(q.vertices[0]), w1 = r.transform.TransformPoint(q.vertices[1]), w2 = r.transform.TransformPoint(q.vertices[2]);
            if (Vector3.Dot(Vector3.Cross(w2 - w0, w1 - w0), Vector3.up) < 0f) tri = new[] { 0, 1, 2, 1, 3, 2 };   // world winding, so mirrored transforms still face up
            q.triangles = tri;
            q.RecalculateNormals(); q.RecalculateTangents(); q.RecalculateBounds();
            mf.sharedMesh = q;
        }

        private static Material PuddleMat()
        {
            string maskPath = Tex + "TSF_C2_PuddleMask.png";
            const int N = 256;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
            var px = new Color[N * N];
            var rng = new System.Random(4242);
            float ox = (float)rng.NextDouble() * 50f, oy = (float)rng.NextDouble() * 50f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = x / (N - 1f) * 2f - 1f, v = y / (N - 1f) * 2f - 1f;
                    float n = Mathf.PerlinNoise(ox + u * 2.2f, oy + v * 2.2f) * 0.6f + Mathf.PerlinNoise(ox + u * 6f, oy + v * 6f) * 0.3f
                            + Mathf.PerlinNoise(ox + u * 15f, oy + v * 15f) * 0.1f;
                    float r = Mathf.Sqrt(u * u + v * v) + (n - 0.5f) * 0.55f;
                    float a = 1f - Mathf.SmoothStep(0.55f, 0.85f, r);
                    // a few dry islands inside the pool
                    float holes = Mathf.SmoothStep(0.72f, 0.8f, Mathf.PerlinNoise(ox + 31f + u * 4f, oy + 17f + v * 4f));
                    a *= 1f - holes * 0.8f;
                    px[y * N + x] = new Color(1f, 1f, 1f, a);
                }
            tex.SetPixels(px); tex.Apply();
            System.IO.File.WriteAllBytes(maskPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(maskPath);
            var ti = (TextureImporter)AssetImporter.GetAtPath(maskPath);
            if (ti != null && (!ti.alphaIsTransparency || ti.wrapMode != TextureWrapMode.Clamp))
            { ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.sRGBTexture = false; ti.SaveAndReimport(); }
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);

            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetTexture("_BaseMap", mask);
            m.SetColor("_BaseColor", new Color(0.01f, 0.013f, 0.016f, 0.92f));
            m.SetFloat("_Smoothness", 0.97f); m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_BlendModePreserveSpecular", 0f);   // else the sky's reflection fills the whole square, mask or not
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 10;   // before rain and particles
            m.SetOverrideTag("RenderType", "Transparent");
            var saved = SaveMat(m, "TSF_C2_Puddle");
            saved.SetOverrideTag("RenderType", "Transparent");   // SaveMat copies properties, not tags
            EditorUtility.SetDirty(saved);
            return saved;
        }

        private static Material LitMat(string name, Color color, float smooth, Color? emission = null)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", 0f);
            if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            return SaveMat(m, name);
        }

        private static ParticleSystem MakeParticles(string name, Material mat, float lifetime, ParticleSystemRenderMode mode, int max)
        {
            var old = GameObject.Find(name); if (old != null) Object.DestroyImmediate(old);
            var go = new GameObject(name);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = true; main.startLifetime = lifetime; main.startSpeed = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = max; main.startColor = Color.white;
            var em = ps.emission; em.rateOverTime = 0f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode; r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return ps;
        }

        public static void AddToOpenScene()
        {
            // ---- assets ----
            Texture2D streak = Texture("TSF_C2_RainStreak.png"), splashTex = Texture("TSF_C2_Splash.png");
            Material rainMat = ParticleMat("TSF_C2_Rain", streak, new Color(0.72f, 0.78f, 0.88f, 0.3f));
            Material splashMat = ParticleMat("TSF_C2_Splash", splashTex, new Color(0.78f, 0.83f, 0.92f, 0.45f));
            // step 8a: real surfaces (Poly Haven, CC0), darkened and glossy where the rain soaks them; the blockout's UVs are in metres
            Material wetRoad = PbrMat("TSF_C2_WetRoad", "asphalt_02", 3f, 0.5f, 0.82f);
            Material wetWalk = PbrMat("TSF_C2_WetSidewalk", "concrete_pavement_02", 1.8f, 0.55f, 0.62f);
            Material wetGround = PbrMat("TSF_C2_WetGround", "brown_mud_02", 1.6f, 0.55f, 0.5f);
            Material wetBuilding = PbrMat("TSF_C2_WetBuilding", "red_bricks_02", 2.5f, 0.62f, 0.32f);
            Material plaster = PbrMat("TSF_C2_WetPlaster", "painted_plaster_wall", 2f, 0.6f, 0.3f);
            Material planks = PbrMat("TSF_C2_WetPlanks", "weathered_planks", 2f, 0.6f, 0.3f);
            Material stone = PbrMat("TSF_C2_WetStone", "old_stone_wall_02", 2.085f, 0.62f, 0.3f);
            Material exWall = PbrMat("TSF_C2_ExchangeWall", "plastered_wall_04", 3.2f, 0.62f, 0.2f);
            Material concrete = PbrMat("TSF_C2_Concrete", "damaged_concrete_floor", 4.5f, 0.6f, 0.4f);
            Material puddle = PuddleMat();   // soft, irregular edges instead of hard glossy squares
            Material lampOn = LitMat("TSF_C2_LampOn", new Color(0.2f, 0.18f, 0.15f), 0.5f, new Color(1f, 0.6f, 0.28f) * 4f);
            Material lampOff = LitMat("TSF_C2_LampOff", new Color(0.12f, 0.12f, 0.12f), 0.5f);
            Material aviation = LitMat("TSF_C2_Aviation", new Color(0.3f, 0f, 0f), 0.5f, new Color(1f, 0.05f, 0.03f) * 6f);
            Material neon = LitMat("TSF_C2_Neon", new Color(0.2f, 0.05f, 0.1f), 0.6f, new Color(1f, 0.2f, 0.55f) * 3f);

            // ---- wet surfaces and puddles, by the blockout's names ----
            int wet = 0, puddles = 0;
            var lampHeads = new Dictionary<string, Renderer>();
            Renderer neonPanel = null;
            var markers = new List<Transform>();
            foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                string n = t.name;
                if (n.StartsWith("LAMP_") || n.StartsWith("AVIATION_") || n.StartsWith("NEONLIGHT_") || n.StartsWith("DRIP_")) markers.Add(t);
                var r = t.GetComponent<MeshRenderer>();
                if (r == null) continue;
                Material m = null;
                if (n.StartsWith("BLK_MainStreet") || n.StartsWith("BLK_CrossStreet") || n.StartsWith("BLK_Road_")) m = wetRoad;
                else if (n.StartsWith("BLK_Sidewalk") || n.StartsWith("BLK_TownSquare") || n.StartsWith("BLK_BackLot") || n.StartsWith("BLK_RiverPath") || n.StartsWith("BLK_RailRamp")) m = wetWalk;
                else if (n.StartsWith("BLK_Ground") || n.StartsWith("BLK_RailEmbankment") || n.StartsWith("BLK_RiverBed") || n.StartsWith("BLK_Bank")) m = wetGround;
                else if (n.StartsWith("BLK_Shop") || n.StartsWith("BLK_Hardware_Wall") || n.StartsWith("BLK_Hardware_Front")) m = wetBuilding;
                else if (n.StartsWith("BLK_Diner") || n.StartsWith("BLK_GasShop")) m = plaster;
                else if (n.StartsWith("BLK_EastBoarded")) m = planks;
                else if (n.StartsWith("BLK_Church")) m = stone;
                else if (n.StartsWith("BLK_Ex_Wall") || n.StartsWith("BLK_Ex_Parapet") || n.StartsWith("BLK_Ex_P1_") || n.StartsWith("BLK_Ex_P2_") || n.StartsWith("BLK_Ex_B_Wall") || n.StartsWith("BLK_Ex_B_Pillar") || n.StartsWith("BLK_Drain_Wall")) m = exWall;
                else if (n.StartsWith("BLK_Ex_Roof") || n.StartsWith("BLK_Hardware_Roof") || n.StartsWith("BLK_Ex_Floor") || n.StartsWith("BLK_Hardware_Floor")
                         || n.StartsWith("BLK_Ex_B_Floor") || n.StartsWith("BLK_Ex_B_Ramp") || n.StartsWith("BLK_Ex_StairsUp") || n.StartsWith("BLK_Drain_") || n.StartsWith("BLK_Bridge") || n.StartsWith("BLK_Mast_Platform")) m = concrete;
                else if (n.StartsWith("PUDDLE_")) { m = puddle; r.shadowCastingMode = ShadowCastingMode.Off; PuddleSurface(r, puddles); puddles++; }
                else if (n.StartsWith("LAMPHEAD_")) { lampHeads[n.Substring(n.LastIndexOf('_') + 1)] = r; continue; }
                else if (n == "NEON_Diner") { neonPanel = r; continue; }
                if (m != null) { r.sharedMaterial = m; wet++; }
            }

            // ---- lights from the markers ----
            var lightsRoot = GameObject.Find("TSF_C2_Lights"); if (lightsRoot != null) Object.DestroyImmediate(lightsRoot);
            lightsRoot = new GameObject("TSF_C2_Lights");
            int lit = 0;
            foreach (Transform mk in markers)
            {
                string n = mk.name;
                if (n.StartsWith("LAMP_"))
                {
                    string[] parts = n.Split('_');           // LAMP_<mode>_<index>
                    string mode = parts[1], idx = parts[2];
                    lampHeads.TryGetValue(idx, out Renderer head);
                    if (mode == "Off") { if (head != null) head.sharedMaterial = lampOff; continue; }
                    if (head != null) head.sharedMaterial = lampOn;
                    var l = NewLight(lightsRoot, "TSF_C2_StreetLight_" + idx, mk.position, new Color(1f, 0.6f, 0.28f), 7f, 15f);
                    if (idx == "4") l.shadows = LightShadows.Soft;          // the one by the exchange's front door casts shadows
                    if (mode == "Flicker") l.gameObject.AddComponent<TSF_LightFlicker>().Configure(TSF_LightFlicker.Mode.Flicker, l, head, new Color(1f, 0.6f, 0.28f), 4f);
                    lit++;
                }
                else if (n.StartsWith("AVIATION_"))
                {
                    var l = NewLight(lightsRoot, "TSF_C2_" + n, mk.position, new Color(1f, 0.08f, 0.05f), 2.5f, 6f);
                    var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Object.DestroyImmediate(bulb.GetComponent<Collider>());
                    bulb.name = "Bulb"; bulb.transform.SetParent(l.transform, false); bulb.transform.localScale = Vector3.one * 0.3f;
                    var br = bulb.GetComponent<MeshRenderer>(); br.sharedMaterial = aviation; br.shadowCastingMode = ShadowCastingMode.Off;
                    l.gameObject.AddComponent<TSF_LightFlicker>().Configure(TSF_LightFlicker.Mode.Blink, l, br, new Color(1f, 0.05f, 0.03f), 6f);
                }
                else if (n.StartsWith("NEONLIGHT_"))
                {
                    if (neonPanel != null) neonPanel.sharedMaterial = neon;
                    var l = NewLight(lightsRoot, "TSF_C2_NeonLight", mk.position, new Color(1f, 0.25f, 0.6f), 2.2f, 7f);
                    l.gameObject.AddComponent<TSF_LightFlicker>().Configure(TSF_LightFlicker.Mode.Neon, l, neonPanel, new Color(1f, 0.2f, 0.55f), 3f);
                }
            }

            // ---- drips under roof edges ----
            var dripRoot = GameObject.Find("TSF_C2_Drips"); if (dripRoot != null) Object.DestroyImmediate(dripRoot);
            dripRoot = new GameObject("TSF_C2_Drips");
            foreach (Transform mk in markers)
            {
                if (!mk.name.StartsWith("DRIP_")) continue;
                var ps = MakeParticles("TSF_C2_" + mk.name, rainMat, 1.1f, ParticleSystemRenderMode.Stretch, 60);
                ps.transform.SetParent(dripRoot.transform, true); ps.transform.position = mk.position;
                var main = ps.main; main.gravityModifier = 1f; main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.035f);
                var em = ps.emission; em.rateOverTime = 7f;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(1.2f, 0.02f, 0.2f);
                var r = ps.GetComponent<ParticleSystemRenderer>(); r.velocityScale = 0.06f; r.lengthScale = 1f;
            }

            // ---- rain and splashes (they follow the camera at runtime) ----
            var rain = MakeParticles("TSF_C2_Rain", rainMat, 0.8f, ParticleSystemRenderMode.Stretch, 6000);
            {
                var main = rain.main; main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.032f);
                var sh = rain.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(34f, 14f, 34f);   // drops are born through the whole column, so it is full at once
                var vel = rain.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(1.4f, 2.4f); vel.y = new ParticleSystem.MinMaxCurve(-19f, -16f); vel.z = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);
                var r = rain.GetComponent<ParticleSystemRenderer>(); r.velocityScale = 0.045f; r.lengthScale = 1.1f;
            }
            var splash = MakeParticles("TSF_C2_Splashes", splashMat, 0.25f, ParticleSystemRenderMode.HorizontalBillboard, 700);
            {
                var main = splash.main; main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
                splash.GetComponent<ParticleSystemRenderer>().maxParticleSize = 0.06f;   // never a huge ring right under the camera
                var sh = splash.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(22f, 0.01f, 22f);
                var size = splash.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.25f, 1f, 1f));
                var col = splash.colorOverLifetime; col.enabled = true;
                var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                                                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
                col.color = g;
            }

            // ---- lightning: a strong blue-white directional light, dark until a strike ----
            var oldL = GameObject.Find("TSF_C2_Lightning"); if (oldL != null) Object.DestroyImmediate(oldL);
            var lightning = new GameObject("TSF_C2_Lightning").AddComponent<Light>();
            lightning.type = LightType.Directional; lightning.color = new Color(0.75f, 0.82f, 1f); lightning.intensity = 0f;
            lightning.shadows = LightShadows.None; lightning.transform.rotation = Quaternion.Euler(62f, 160f, 0f);

            // ---- the storm ----
            var oldW = GameObject.Find("TSF_C2_Weather"); if (oldW != null) Object.DestroyImmediate(oldW);
            var weather = new GameObject("TSF_C2_Weather").AddComponent<TSF_Weather>();
            weather.Configure(rain, splash, lightning,
                Clip("TSF_C2_Rain_Outdoor.wav", true), Clip("TSF_C2_Rain_Roof.wav", true), null, null, null,   // drips, gutter, wind: dropped (Aritra: rain and thunder only)
                new[] { Clip("TSF_C2_Thunder_Near_1.wav", false) },       // Aritra's thunder
                new[] { Clip("TSF_C2_Thunder_Far_1.wav", false) });       // the same clap, made distant
            weather.ConfigureAmbience(AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Music/TSF_Music_Tension_Drone.wav"));
            EditorUtility.SetDirty(weather);

            // ---- the Chapter 2 night grade: cold, desaturated, wet highlights glow ----
            var oldV = GameObject.Find("TSF_C2_NightGrade"); if (oldV != null) Object.DestroyImmediate(oldV);
            string profilePath = Tex + "TSF_C2_NightRain.asset";
            AssetDatabase.DeleteAsset(profilePath);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, profilePath);
            var tone = profile.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0f); ca.contrast.Override(10f); ca.saturation.Override(-16f); ca.colorFilter.Override(new Color(1f, 0.96f, 0.9f));   // overcast evening: muted, cool, greens still read
            var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(8f); wb.tint.Override(2f);
            var bloom = profile.Add<Bloom>(true); bloom.threshold.Override(0.9f); bloom.intensity.Override(0.7f); bloom.scatter.Override(0.65f);
            var vig = profile.Add<Vignette>(true); vig.intensity.Override(0.26f); vig.smoothness.Override(0.45f);
            var grain = profile.Add<FilmGrain>(true); grain.type.Override(FilmGrainLookup.Medium1); grain.intensity.Override(0.18f);
            foreach (var comp in profile.components) AssetDatabase.AddObjectToAsset(comp, profile);
            EditorUtility.SetDirty(profile); AssetDatabase.SaveAssets();
            var vol = new GameObject("TSF_C2_NightGrade").AddComponent<Volume>();
            vol.isGlobal = true; vol.priority = 10f; vol.sharedProfile = profile;

            Debug.Log("[TSF C2 Weather] Rainy night: " + wet + " wet surfaces, " + puddles + " puddles, " + lit + " working streetlights, lightning, thunder, night grade. In Play mode: F9 = next rain phase, F10 = lightning now.");
        }

        private static Light NewLight(GameObject root, string name, Vector3 pos, Color color, float intensity, float range)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(root.transform, true); l.transform.position = pos;
            l.type = LightType.Point; l.color = color; l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
            return l;
        }
    }
}
