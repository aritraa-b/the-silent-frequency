using System.Collections.Generic;
using System.IO;
using TSF.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 3, "The Source": builds Assets/Scenes/TSF_Ch3_Source.unity from the Site North-9 blockout
    /// (BlenderProject/TSF_Ch3_NorthNine_Blockout.blend, exported to Assets/Art/Ch3/Blockout/TSF_Ch3_Blockout.fbx).
    /// Menu: TSF → C3 → Build Chapter 3 Scene. Order: import and colliders → surfaces (Poly Haven, world-metre UVs) →
    /// lighting → player → shared systems → blizzard → dressing (masts, lamps, props) → NavMesh and creatures →
    /// puzzles → story (tapes, notes, zones, director) → save → review stills and the title-screen backdrop.
    /// The blockout's Blender coordinates map to Unity as x = −x, y = z, z = −y (B()).
    /// </summary>
    public static partial class TSF_C3_Builder
    {
        private const string ModelPath = "Assets/Art/Ch3/Blockout/TSF_Ch3_Blockout.fbx";
        private const string PlayerPrefab = "Assets/Lighting/U6a/TSF_Player_U6a.prefab";
        public const string ScenePath = "Assets/Scenes/TSF_Ch3_Source.unity";
        private const string ArtDir = "Assets/Art/Ch3";
        private const string MatDir = "Assets/Art/Ch3/Materials";
        private const string SndDir = "Assets/Audio/Ch3/";
        private static readonly Color FogColor = new Color(0.26f, 0.3f, 0.36f);

        /// <summary>A Blender blockout position in Unity space.</summary>
        public static Vector3 B(float x, float y, float z) => new Vector3(-x, z, -y);
        public static readonly Vector3 North = Vector3.back;          // Blender +y

        private static Transform Find(string name) { var g = GameObject.Find(name); return g != null ? g.transform : null; }
        private static Vector3 Mark(string name) { var t = Find(name); if (t == null) Debug.LogWarning("[TSF C3] Missing marker " + name); return t != null ? t.position : Vector3.zero; }

        [MenuItem("TSF/C3/Build Chapter 3 Scene")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF C3] Stop Play mode first."); return; }
            if (File.Exists(ScenePath) && !Application.isBatchMode && !EditorUtility.DisplayDialog("TSF C3", ScenePath + " already exists. Rebuild it?", "Rebuild", "Cancel")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EnsureFolder(ArtDir, "Materials");

            var mi = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (mi == null) { Debug.LogError("[TSF C3] Blockout model not found: " + ModelPath); return; }
            mi.importCameras = false; mi.importLights = false; mi.animationType = ModelImporterAnimationType.None;
            mi.globalScale = 1f; mi.useFileScale = true; mi.isReadable = true;
            mi.SaveAndReimport();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var site = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(site, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            site.name = "TSF_Ch3_NorthNine_Blockout";

            int colliders = 0;
            foreach (Transform t in site.GetComponentsInChildren<Transform>(true))
            {
                var mf = t.GetComponent<MeshFilter>();
                if (mf == null) continue;
                string n = t.name;
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                if (n.StartsWith("BLK_") || n.StartsWith("EDGE_"))
                {
                    var mc = t.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh; colliders++;
                }
                if (n.StartsWith("EDGE_")) t.GetComponent<MeshRenderer>().enabled = false;
            }

            Surfaces(site);
            Lighting();
            Transform player = PlacePlayer();

            Systems();                 // HUD, journal, voice, pause, game over, the full player, radio, battery, checkpoints
            Weather();                 // the blizzard: snow, wind, gust cycle, cold night grade
            Dress(site);               // mast lattices and lamps, floodlights, bunker lamps, props, the truck
            Puzzles();                 // key and guardhouse door, blast door crank, breakers, hall door, phase console, exit
            Art();                     // roofs, frames, windows, signs, painted bands, pipes, real furniture (before the NavMesh)
            Creatures(player);         // NavMesh (doors carve it), Watchers, Choir, Listeners, Drowned and the Crawler
            Story();                   // tapes, notes, batteries, zones, the director, dev jumps

            EditorSceneManager.SaveScene(scene, ScenePath);
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!list.Exists(e => e.path == ScenePath))
            {
                int at = Mathf.Min(2, list.Count);
                list.Insert(at, new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = list.ToArray();
                Debug.Log("[TSF C3] Added " + ScenePath + " to the build (index " + at + ").");
            }
            ReviewStills();
            Debug.Log("[TSF C3] Chapter 3 scene saved: " + ScenePath + " (" + colliders + " colliders).");
        }

        // ------------------------------------------------------------------------------------------- folders, assets

        private static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + child)) AssetDatabase.CreateFolder(parent, child);
        }

        private static Material SaveMat(Material m, string name)
        {
            string path = MatDir + "/" + name + ".mat";
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old != null) { old.shader = m.shader; old.CopyPropertiesFromMaterial(m); old.shaderKeywords = m.shaderKeywords; old.renderQueue = m.renderQueue; EditorUtility.SetDirty(old); return old; }
            AssetDatabase.CreateAsset(m, path); return m;
        }

        private static Texture2D TexAsset(string path, bool normal)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) { Debug.LogWarning("[TSF C3] Missing texture " + path); return null; }
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (ti.maxTextureSize > 2048) { ti.maxTextureSize = 2048; dirty = true; }
            if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (ti.anisoLevel < 4) { ti.anisoLevel = 4; dirty = true; }
            if (dirty) ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>A URP Lit material from a Poly Haven set (colour and GL normal map), tiled once per <paramref name="metres"/>.</summary>
        private static Material Pbr(string name, string dir, string id, float metres, Color tint, float smooth, float metal = 0f, float bump = 1f)
        {
            Texture2D albedo = TexAsset(dir + "/" + id + "/" + id + "_Diffuse.jpg", false);
            Texture2D normal = TexAsset(dir + "/" + id + "/" + id + "_nor_gl.jpg", true);
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", tint); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            if (albedo != null) m.SetTexture("_BaseMap", albedo);
            if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", bump); m.EnableKeyword("_NORMALMAP"); }
            Vector2 tile = Vector2.one / Mathf.Max(0.1f, metres);
            m.SetTextureScale("_BaseMap", tile); m.SetTextureScale("_BumpMap", tile); m.mainTextureScale = tile;
            return SaveMat(m, name);
        }

        public static Material Lit(string name, Color c, float smooth, float metal = 0f, Color? emission = null)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            return SaveMat(m, name);
        }

        private static AudioClip Snd(string file, bool loop = false)
        {
            string path = SndDir + file;
            var ai = AssetImporter.GetAtPath(path) as AudioImporter;
            if (ai != null)
            {
                var s = ai.defaultSampleSettings;
                s.loadType = AudioClipLoadType.CompressedInMemory;
                s.compressionFormat = loop ? AudioCompressionFormat.ADPCM : AudioCompressionFormat.Vorbis;
                s.quality = 0.7f;
                ai.defaultSampleSettings = s; ai.SaveAndReimport();
            }
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (c == null) Debug.LogError("[TSF C3] Missing sound: " + path);
            return c;
        }

        private static AudioClip Voice(string id) => AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Voice/TSF_VO_" + id + ".wav");

        // ------------------------------------------------------------------------------------------- surfaces

        /// <summary>
        /// Every blockout piece gets a real surface. The FBX has no UVs, so each mesh is rebuilt with world-metre box
        /// UVs (each triangle projected along its main axis): textures keep the same scale on every wall and slab.
        /// </summary>
        private static void Surfaces(GameObject site)
        {
            string tex = ArtDir + "/Textures", tex2 = "Assets/Art/Ch2/Textures";
            Material snow = Pbr("TSF_C3_Snow", tex, "snow_02", 7f, new Color(0.9f, 0.93f, 0.98f), 0.3f, 0f, 0.45f);
            Material road = Pbr("TSF_C3_RoadSnow", tex, "snow_field_aerial", 6f, new Color(0.78f, 0.8f, 0.84f), 0.28f, 0f, 0.6f);   // trodden, tyre-churned snow
            Material concrete = Pbr("TSF_C3_Concrete", tex, "concrete_wall_008", 3f, new Color(0.62f, 0.63f, 0.65f), 0.18f);
            Material floor = Pbr("TSF_C3_BunkerFloor", tex, "concrete_floor_worn_001", 2.5f, new Color(0.55f, 0.55f, 0.56f), 0.3f);
            Material steel = Pbr("TSF_C3_RustySteel", tex, "rusty_metal_02", 2f, new Color(0.72f, 0.7f, 0.68f), 0.35f, 0.4f);
            Material plate = Pbr("TSF_C3_SteelPlate", tex, "metal_plate", 1.5f, new Color(0.55f, 0.57f, 0.6f), 0.4f, 0.6f);
            Material iron = Pbr("TSF_C3_Corrugated", tex, "corrugated_iron", 2f, new Color(0.66f, 0.68f, 0.7f), 0.35f, 0.5f);
            Material wood = Pbr("TSF_C3_Wood", tex2, "weathered_planks", 2f, new Color(0.58f, 0.56f, 0.54f), 0.2f);
            Material water = Lit("TSF_C3_BlackWater", new Color(0.02f, 0.035f, 0.045f), 0.96f);
            water.SetFloat("_Cull", 0f);

            int n = 0;
            foreach (MeshRenderer r in site.GetComponentsInChildren<MeshRenderer>(true))
            {
                string name = r.name;
                string fbxMat = r.sharedMaterial != null ? r.sharedMaterial.name : "";
                Material m = null;
                if (name.StartsWith("WATER_")) m = water;
                else if (name.StartsWith("EDGE_")) continue;
                else if (name.Contains("Ground") || name.Contains("Drift") || name.Contains("Berm")) m = snow;
                else if (name.Contains("BLK_C3_Road")) m = road;
                else if (name.Contains("Hut") && name.Contains("Wall")) m = iron;
                else if (name.Contains("Hut") || name.Contains("Fence") || name.Contains("GateBarrier") || name.Contains("Shelf") || name.Contains("Gallery") || name.Contains("Ramp_Gallery") || name.Contains("PumpPlatform")) m = plate;
                else if (name.Contains("Guardhouse") || name.Contains("GuardBooth")) m = wood;
                else if (name.Contains("Floor") || name.Contains("Ramp")) m = floor;
                else if (name.Contains("Pump_") || name.Contains("Console") || name.Contains("TransmitterCore") || name.Contains("BlastDoorFrame") || name.Contains("Mast_")) m = steel;
                else if (fbxMat.Contains("Snow")) m = snow;
                else if (fbxMat.Contains("Steel")) m = steel;
                else if (fbxMat.Contains("Wood")) m = wood;
                else if (fbxMat.Contains("Fence")) m = plate;
                else m = concrete;
                var mf = r.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null && !name.StartsWith("WATER_")) BoxUV(mf);
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = m;
                r.sharedMaterials = mats;
                r.shadowCastingMode = name.StartsWith("WATER_") ? ShadowCastingMode.Off : ShadowCastingMode.On;
                n++;
            }
            Debug.Log("[TSF C3] Surfaces: " + n + " pieces (Poly Haven snow, concrete, rusted steel, corrugated iron, planks).");
        }

        private static void BoxUV(MeshFilter mf)
        {
            Mesh src = mf.sharedMesh;
            Transform tr = mf.transform;
            Vector3[] v = src.vertices;
            var nv = new List<Vector3>(); var nuv = new List<Vector2>();
            var subs = new List<int>[src.subMeshCount];
            for (int s = 0; s < src.subMeshCount; s++)
            {
                subs[s] = new List<int>();
                int[] t = src.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    Vector3 a = tr.TransformPoint(v[t[i]]), b = tr.TransformPoint(v[t[i + 1]]), c = tr.TransformPoint(v[t[i + 2]]);
                    Vector3 nrm = Vector3.Cross(b - a, c - a);
                    Vector3 ax = new Vector3(Mathf.Abs(nrm.x), Mathf.Abs(nrm.y), Mathf.Abs(nrm.z));
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 w = k == 0 ? a : k == 1 ? b : c;
                        Vector2 uv = ax.y >= ax.x && ax.y >= ax.z ? new Vector2(w.x, w.z) : ax.x >= ax.z ? new Vector2(w.z, w.y) : new Vector2(w.x, w.y);
                        subs[s].Add(nv.Count);
                        nv.Add(v[t[i + k]]); nuv.Add(uv);
                    }
                }
            }
            var mesh = new Mesh { name = src.name + "_C3" };
            if (nv.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(nv); mesh.SetUVs(0, nuv);
            mesh.subMeshCount = subs.Length;
            for (int s = 0; s < subs.Length; s++) mesh.SetTriangles(subs[s], s);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            mf.sharedMesh = mesh;
        }

        // ------------------------------------------------------------------------------------------- light, player

        private static void Lighting()
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.3f, 0.35f, 0.44f);
            RenderSettings.ambientEquatorColor = new Color(0.22f, 0.25f, 0.3f);
            RenderSettings.ambientGroundColor = new Color(0.12f, 0.13f, 0.15f);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.02f; RenderSettings.fogColor = FogColor;
            var moon = new GameObject("TSF_C3_Moon").AddComponent<Light>();
            moon.type = LightType.Directional; moon.color = new Color(0.62f, 0.72f, 0.95f); moon.intensity = 0.32f;
            moon.shadows = LightShadows.Soft; moon.shadowStrength = 0.6f; moon.transform.rotation = Quaternion.Euler(38f, 150f, 0f);
        }

        private static Transform PlacePlayer()
        {
            var playerAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab);
            Transform spawn = Find("SPAWN_Player");
            if (playerAsset == null || spawn == null) { Debug.LogError("[TSF C3] Player prefab or SPAWN_Player missing."); return null; }
            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerAsset);
            player.transform.SetPositionAndRotation(spawn.position + Vector3.up * 0.1f, Quaternion.LookRotation(North, Vector3.up));
            var cam = player.GetComponentInChildren<Camera>();
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = FogColor; cam.farClipPlane = 350f;
                if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            }
            return player.transform;
        }

        // ------------------------------------------------------------------------------------------- the blizzard

        private static void Weather()
        {
            // a soft round flake, made once
            string flakePath = ArtDir + "/TSF_C3_Snowflake.png";
            if (!File.Exists(flakePath))
            {
                var t = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < 64; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) / 32f;
                        float a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a);
                        t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                File.WriteAllBytes(flakePath, t.EncodeToPNG());
                Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(flakePath);
            }
            var ti = AssetImporter.GetAtPath(flakePath) as TextureImporter;
            if (ti != null) { ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport(); }
            Texture2D flake = AssetDatabase.LoadAssetAtPath<Texture2D>(flakePath);

            var pm = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            pm.SetFloat("_Surface", 1f); pm.SetFloat("_Blend", 0f);
            pm.SetOverrideTag("RenderType", "Transparent");
            pm.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); pm.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            pm.SetFloat("_ZWrite", 0f); pm.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            pm.renderQueue = (int)RenderQueue.Transparent;
            pm.SetTexture("_BaseMap", flake); pm.SetColor("_BaseColor", new Color(0.86f, 0.9f, 0.98f, 0.75f));
            Material snowMat = SaveMat(pm, "TSF_C3_SnowFlake");

            var go = new GameObject("TSF_C3_Snow");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = true; main.startLifetime = 5f; main.startSpeed = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 9000; main.startColor = Color.white;
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(44f, 16f, 44f); sh.position = new Vector3(-12f, 0f, 0f);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(2.5f, 5.5f); vel.y = new ParticleSystem.MinMaxCurve(-2.6f, -1.2f); vel.z = new ParticleSystem.MinMaxCurve(-1f, 1.2f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.9f; noise.frequency = 0.35f; noise.scrollSpeed = 0.6f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard; r.sharedMaterial = snowMat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.maxParticleSize = 0.02f;

            var weather = new GameObject("TSF_C3_Weather").AddComponent<TSF_Weather>();
            weather.Configure(ps, null, null, Snd("TSF_C3_Wind_Loop.wav", true), Snd("TSF_C3_Wind_Indoor.wav", true), null, null, null, new AudioClip[0], new AudioClip[0]);
            weather.ConfigureSnow(new Vector2(30f, 50f), new Vector2(20f, 32f), new Vector2(18f, 26f), 1700f);
            weather.ConfigureAmbience(AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Music/TSF_Music_Tension_Drone.wav"));
            EditorUtility.SetDirty(weather);

            // the night grade: cold and blue, white highlights bloom a little in the snow
            string profilePath = MatDir + "/TSF_C3_NightSnow.asset";
            AssetDatabase.DeleteAsset(profilePath);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, profilePath);
            var tone = profile.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0f); ca.contrast.Override(12f); ca.saturation.Override(-22f); ca.colorFilter.Override(new Color(0.9f, 0.96f, 1.05f));
            var wb = profile.Add<WhiteBalance>(true); wb.temperature.Override(-14f); wb.tint.Override(0f);
            var bloom = profile.Add<Bloom>(true); bloom.threshold.Override(0.85f); bloom.intensity.Override(0.8f); bloom.scatter.Override(0.7f);
            var vig = profile.Add<Vignette>(true); vig.intensity.Override(0.3f); vig.smoothness.Override(0.45f);
            var grain = profile.Add<FilmGrain>(true); grain.type.Override(FilmGrainLookup.Medium1); grain.intensity.Override(0.2f);
            foreach (var comp in profile.components) AssetDatabase.AddObjectToAsset(comp, profile);
            EditorUtility.SetDirty(profile); AssetDatabase.SaveAssets();
            var vol = new GameObject("TSF_C3_NightGrade").AddComponent<Volume>();
            vol.isGlobal = true; vol.priority = 10f; vol.sharedProfile = profile;

            // the bunker grade (Dec 18 2026): underground the night grade left the rooms unreadable; inside the bunker the
            // exposure comes up and the contrast eases, faded by TSF_C3_BunkerGrade as the camera goes in and out
            string bunkerPath = MatDir + "/TSF_C3_BunkerGrade.asset";
            AssetDatabase.DeleteAsset(bunkerPath);
            var bp = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(bp, bunkerPath);
            var bca = bp.Add<ColorAdjustments>(true);
            bca.postExposure.Override(0.9f); bca.contrast.Override(0f); bca.saturation.Override(-12f); bca.colorFilter.Override(new Color(1f, 0.97f, 0.94f));
            var bwb = bp.Add<WhiteBalance>(true); bwb.temperature.Override(0f);
            var bvig = bp.Add<Vignette>(true); bvig.intensity.Override(0.22f); bvig.smoothness.Override(0.45f);
            foreach (var comp in bp.components) AssetDatabase.AddObjectToAsset(comp, bp);
            EditorUtility.SetDirty(bp); AssetDatabase.SaveAssets();
            var bvol = new GameObject("TSF_C3_BunkerGrade").AddComponent<Volume>();
            bvol.isGlobal = true; bvol.priority = 20f; bvol.sharedProfile = bp; bvol.weight = 0f;
            bvol.gameObject.AddComponent<TSF.Gameplay.TSF_C3_BunkerGrade>()
                .Configure(new[]
                {
                    new Bounds(new Vector3(-6f, -10.5f, -215.5f), new Vector3(50f, 13f, 79f)),       // corridor, comms, Archive, branch, stairs
                    new Bounds(new Vector3(-34f, -13.5f, -263f), new Vector3(26f, 7f, 22f)),          // the pump hall
                }, 4f);
            Debug.Log("[TSF C3] Blizzard: snow column, wind beds, gust cycle (gusts hide noise), no lightning, cold night grade.");
        }
    }
}
