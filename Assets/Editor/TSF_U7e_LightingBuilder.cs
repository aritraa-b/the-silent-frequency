using TSF.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TSF.Editor
{
    /// <summary>
    /// U7e — the boards' moonlit mood. A custom night sky (gradient, moon disc and halo, stars), the moon light turned so
    /// the moon hangs above the station as you walk up the road, a bluer three-tone ambient, lighter blue fog for layered
    /// tree silhouettes, a new post-processing profile (stronger bloom on lamps, beacons and windows; cool shadows, warm
    /// highlights; vignette; light grain), brighter window glass via a night copy of the glass material (the original
    /// .mat files are left untouched), and slow pulsing tower beacons.
    /// </summary>
    public static class TSF_U7e_LightingBuilder
    {
        private const string Folder = "Assets/Lighting/U7e";
        private const string SkyPath = Folder + "/TSF_U7e_NightSky.mat";
        private const string ProfilePath = Folder + "/TSF_U7e_Night.asset";
        private const string GlassNightPath = Folder + "/TSF_Mat_Glass_Warm_Night.mat";
        private const string GlassPath = "Assets/Art/Materials/TSF_Mat_Glass_Warm.mat";

        // moon: up-left above the station seen from the road (camera looking -Z, so "left" is +X)
        public static readonly Vector3 MoonDirection = new Vector3(0.42f, 0.62f, -0.66f).normalized;

        public static void ApplyToOpenSceneNoSave()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Lighting", "U7e");

            // 1. sky
            Shader skyShader = Shader.Find("TSF/NightSky");
            Material sky = AssetDatabase.LoadAssetAtPath<Material>(SkyPath);
            if (skyShader != null)
            {
                if (sky == null) { sky = new Material(skyShader); AssetDatabase.CreateAsset(sky, SkyPath); }
                sky.shader = skyShader;
                sky.SetVector("_MoonDir", MoonDirection);
                sky.SetFloat("_Stars", 0.5f);
                sky.SetFloat("_StarDensity", 0.986f);
                sky.SetFloat("_StarSize", 0.24f);
                EditorUtility.SetDirty(sky);
                RenderSettings.skybox = sky;
            }
            else Debug.LogError("[TSF U7e] Shader TSF/NightSky not found (let Unity compile it, then run again).");

            // 2. moon light
            GameObject moonGo = GameObject.Find("TSF_Light_Moon");
            if (moonGo != null)
            {
                Light moon = moonGo.GetComponent<Light>();
                moonGo.transform.rotation = Quaternion.LookRotation(-MoonDirection);
                moon.color = new Color(0.74f, 0.81f, 1.0f);
                moon.intensity = 0.72f;
                if (moon.shadows == LightShadows.None) moon.shadows = LightShadows.Soft;
                RenderSettings.sun = moon;
            }

            // 3. ambient and fog
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.21f, 0.26f, 0.34f);
            RenderSettings.ambientEquatorColor = new Color(0.17f, 0.21f, 0.25f);
            RenderSettings.ambientGroundColor = new Color(0.09f, 0.10f, 0.11f);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.12f, 0.16f, 0.22f);
            RenderSettings.fogDensity = 0.02f;

            // 4. post-processing
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile != null) AssetDatabase.DeleteAsset(ProfilePath);
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, ProfilePath);
            var tone = profile.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.Neutral);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.85f); bloom.intensity.Override(0.75f); bloom.scatter.Override(0.72f);
            bloom.tint.Override(new Color(1f, 0.92f, 0.82f));
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.32f); vig.smoothness.Override(0.42f); vig.color.Override(new Color(0f, 0f, 0.02f));
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.2f); ca.contrast.Override(12f); ca.saturation.Override(6f);
            ca.colorFilter.Override(new Color(0.97f, 0.99f, 1.02f));
            var split = profile.Add<SplitToning>(true);
            split.shadows.Override(new Color(0.38f, 0.44f, 0.52f)); split.highlights.Override(new Color(1f, 0.82f, 0.6f)); split.balance.Override(-5f);
            var grain = profile.Add<FilmGrain>(true);
            grain.type.Override(FilmGrainLookup.Medium1); grain.intensity.Override(0.12f); grain.response.Override(0.8f);
            foreach (VolumeComponent c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);

            int volumes = 0;
            foreach (Volume v in Object.FindObjectsByType<Volume>(FindObjectsInactive.Include))
            {
                if (!v.isGlobal) continue;
                v.sharedProfile = profile; EditorUtility.SetDirty(v); volumes++;
            }
            if (volumes == 0)
            {
                var go = new GameObject("TSF_U7e_GlobalVolume");
                var v = go.AddComponent<Volume>(); v.isGlobal = true; v.priority = 1; v.sharedProfile = profile;
            }

            // 5. windows follow the power: dim night glass while dark, warm glowing glass when main power is on
            Material warm = AssetDatabase.LoadAssetAtPath<Material>(GlassPath);
            int windowsWired = 0;
            var grid = Object.FindAnyObjectByType<TSF_PowerGrid>();
            if (warm != null && grid != null)
            {
                Material night = AssetDatabase.LoadAssetAtPath<Material>(GlassNightPath);
                if (night == null) { night = new Material(warm) { name = "TSF_Mat_Glass_Warm_Night" }; AssetDatabase.CreateAsset(night, GlassNightPath); }
                night.CopyPropertiesFromMaterial(warm);
                night.EnableKeyword("_EMISSION");
                night.SetColor("_EmissionColor", warm.GetColor("_EmissionColor") * 2.4f);
                night.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                EditorUtility.SetDirty(night);

                var renderers = new System.Collections.Generic.List<Renderer>();
                Material off = null;
                foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
                {
                    if (!r.name.StartsWith("TSF_Station_Window_")) continue;
                    foreach (Material m in r.sharedMaterials)
                        if (m != null && m.name.StartsWith("TSF_Mat_Glass")) { off = off ?? m; renderers.Add(r); break; }
                }
                if (off != null)
                {
                    var glow = grid.GetComponent<TSF_WindowGlow>();
                    if (glow == null) glow = grid.gameObject.AddComponent<TSF_WindowGlow>();
                    glow.Configure(grid, renderers.ToArray(), off, night);
                    EditorUtility.SetDirty(glow);
                    windowsWired = renderers.Count;
                }
            }

            // 6. pulsing beacons
            int beacons = 0;
            foreach (string n in new[] { "TSF_Light_Tower_Red_Apex", "TSF_Light_Tower_Red_Deck" })
            {
                GameObject b = GameObject.Find(n);
                if (b == null) continue;
                var p = b.GetComponent<TSF_BeaconPulse>();
                if (p == null) p = b.AddComponent<TSF_BeaconPulse>();
                p.Configure(1.8f, n.EndsWith("Deck") ? 0.5f : 0f);
                beacons++;
            }

            AssetDatabase.SaveAssets();
            DynamicGI.UpdateEnvironment();
            Debug.Log("[TSF U7e] Night mood applied: sky, moon, ambient, fog, profile on " + Mathf.Max(volumes, 1) + " volume(s), "
                      + windowsWired + " window(s) following the power, " + beacons + " pulsing beacon(s).");
        }

        [MenuItem("TSF/U7e/Apply Night Lighting To Open Scene")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF U7e] Stop Play mode first."); return; }
            ApplyToOpenSceneNoSave();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
