using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TSF.Editor
{
    /// <summary>
    /// Builds all U6a lighting foundation assets under Assets/Lighting/U6a/ and saves a copy of
    /// TSF_U2b_InteractTest.unity as Assets/Scenes/TSF_U6a_LightingTest.unity.
    /// Never modifies any existing scene, prefab, material, URP asset, VolumeProfile, or GI setting.
    /// </summary>
    public static class TSF_U6a_Builder
    {
        private const string SourceScenePath = "Assets/Scenes/TSF_U2b_InteractTest.unity";
        private const string TargetScenePath = "Assets/Scenes/TSF_U6a_LightingTest.unity";
        private const string U6aFolder = "Assets/Lighting/U6a";
        private const string SkyMatPath = "Assets/Lighting/U6a/TSF_U6a_DuskSky.mat";
        private const string VolumeProfilePath = "Assets/Lighting/U6a/TSF_U6a_PostProcess.asset";
        private const string BasePlayerPrefabPath = "Assets/Prefabs/TSF_Player_U2b.prefab";
        private const string U6aPlayerPrefabPath = "Assets/Lighting/U6a/TSF_Player_U6a.prefab";
        private const string ReportPath = "/tmp/tsf_u6a_builder_report.txt";

        [MenuItem("TSF/U6a/Build Lighting Prototype Scene")]
        public static void RunSetupAndBuildScene()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U6a LIGHTING FOUNDATION BUILDER ===");

            EnsureFolder("Assets/Lighting");
            EnsureFolder(U6aFolder);

            // 1. Procedural Dusk-to-Night Skybox Material (Assets/Lighting/U6a/TSF_U6a_DuskSky.mat)
            Shader skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader == null) throw new InvalidOperationException("Shader 'Skybox/Procedural' not found");

            if (File.Exists(SkyMatPath)) AssetDatabase.DeleteAsset(SkyMatPath);
            var skyMat = new Material(skyShader);
            skyMat.SetFloat("_SunDisk", 0f); // None
            skyMat.SetFloat("_SunSize", 0f);
            skyMat.SetFloat("_SunSizeConvergence", 5f);
            skyMat.SetFloat("_AtmosphereThickness", 0.65f);
            skyMat.SetColor("_SkyTint", new Color(0.106f, 0.149f, 0.231f, 1f)); // #1B263B deep blue-grey
            skyMat.SetColor("_GroundColor", new Color(0.125f, 0.173f, 0.243f, 1f)); // #202C3E cold horizon/ground
            skyMat.SetFloat("_Exposure", 0.38f);
            AssetDatabase.CreateAsset(skyMat, SkyMatPath);
            skyMat = AssetDatabase.LoadAssetAtPath<Material>(SkyMatPath);
            sb.AppendLine($"Created Skybox Material: {SkyMatPath}");

            // 2. Post-Processing VolumeProfile (Assets/Lighting/U6a/TSF_U6a_PostProcess.asset)
            if (File.Exists(VolumeProfilePath)) AssetDatabase.DeleteAsset(VolumeProfilePath);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumeProfilePath);

            var tonemap = profile.Add<Tonemapping>(true);
            tonemap.mode.Override(TonemappingMode.Neutral);
            AssetDatabase.AddObjectToAsset(tonemap, profile);

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.30f);
            bloom.scatter.Override(0.65f);
            AssetDatabase.AddObjectToAsset(bloom, profile);

            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.25f);
            vignette.smoothness.Override(0.35f);
            AssetDatabase.AddObjectToAsset(vignette, profile);

            var colorAdj = profile.Add<ColorAdjustments>(true);
            colorAdj.colorFilter.Override(new Color(0.92f, 0.96f, 1.00f, 1f));
            colorAdj.saturation.Override(-10f);
            AssetDatabase.AddObjectToAsset(colorAdj, profile);

            var grain = profile.Add<FilmGrain>(true);
            grain.type.Override(FilmGrainLookup.Medium1);
            grain.intensity.Override(0.18f);
            grain.response.Override(0.80f);
            AssetDatabase.AddObjectToAsset(grain, profile);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            sb.AppendLine($"Created VolumeProfile: {VolumeProfilePath} (Neutral Tonemapping, Bloom 1.0/0.30, Vignette 0.25, Saturation -10 + cool tint, FilmGrain 0.18)");

            // 3. Player Prefab Variant with RenderPostProcessing = true (never modifying TSF_Player.prefab or TSF_Player_U2b.prefab)
            GameObject basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BasePlayerPrefabPath);
            if (basePrefab == null) throw new FileNotFoundException("Missing base player prefab: " + BasePlayerPrefabPath);

            GameObject tempPlayer = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            try
            {
                Transform camTf = tempPlayer.transform.Find("PlayerCamera");
                if (camTf == null) throw new InvalidOperationException("Missing PlayerCamera child");
                var uacd = camTf.GetComponent<UniversalAdditionalCameraData>();
                if (uacd == null) throw new InvalidOperationException("Missing UniversalAdditionalCameraData");
                uacd.renderPostProcessing = true;
                var soUacd = new SerializedObject(uacd);
                soUacd.FindProperty("m_RenderPostProcessing").boolValue = true;
                soUacd.ApplyModifiedPropertiesWithoutUndo();

                if (File.Exists(U6aPlayerPrefabPath)) AssetDatabase.DeleteAsset(U6aPlayerPrefabPath);
                GameObject savedU6aPlayer = PrefabUtility.SaveAsPrefabAsset(tempPlayer, U6aPlayerPrefabPath);
                if (savedU6aPlayer == null) throw new InvalidOperationException("Failed to save U6a player prefab variant");
                sb.AppendLine($"Created Prefab Variant: {U6aPlayerPrefabPath} (m_RenderPostProcessing = true)");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tempPlayer);
            }

            // 4. Open TSF_U2b_InteractTest.unity -> save copy as TSF_U6a_LightingTest.unity
            if (!File.Exists(SourceScenePath)) throw new FileNotFoundException("Source scene missing: " + SourceScenePath);
            Scene scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);

            // Swap player instance to TSF_Player_U6a variant preserving pose
            GameObject oldPlayer = GameObject.Find("TSF_Player");
            if (oldPlayer == null) throw new InvalidOperationException("TSF_Player not found in scene");
            Vector3 pPos = oldPlayer.transform.position;
            Quaternion pRot = oldPlayer.transform.rotation;
            UnityEngine.Object.DestroyImmediate(oldPlayer);

            GameObject u6aPlayerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(U6aPlayerPrefabPath);
            GameObject playerInst = (GameObject)PrefabUtility.InstantiatePrefab(u6aPlayerPrefab, scene);
            playerInst.name = "TSF_Player";
            playerInst.transform.SetPositionAndRotation(pPos, pRot);

            // Remove old single Directional Light (never modifying source scene)
            int deletedDir = 0;
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (l.type == LightType.Directional)
                {
                    UnityEngine.Object.DestroyImmediate(l.gameObject);
                    deletedDir++;
                }
            }
            sb.AppendLine($"Removed {deletedDir} old directional light(s) from U6a copy.");

            // Scene RenderSettings (Sky, Cold Gradient Ambient, Exp2 Fog) - NO GI changes
            RenderSettings.skybox = skyMat;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.25f, 0.29f, 0.35f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.21f, 0.25f, 0.31f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.16f, 0.19f, 0.24f, 1f);
            RenderSettings.ambientIntensity = 1.0f;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.118f, 0.169f, 0.243f, 1f); // #1E2B3E cold blue-grey horizon
            RenderSettings.fogDensity = 0.024f;
            sb.AppendLine($"Configured RenderSettings: Skybox={SkyMatPath}, AmbientMode=Trilight (Sky/Eq/Gnd=0.25..0.16 sRGB / ~0.05..0.10 linear), Fog=Exp2 (#1E2B3E, density=0.024)");

            // Lights hierarchy container
            var lightsRoot = new GameObject("TSF_U6a_Lights");

            // B. Moon (Directional, cool #8FA6D9, intensity 0.65, Soft shadows, Euler (34, 200, 0) traveling toward -Z with -X rim)
            CreateDirectionalLight(
                lightsRoot.transform,
                "TSF_Light_Moon",
                new Vector3(-20.0f, 35.0f, 25.0f),
                new Vector3(34.0f, 200.0f, 0.0f),
                new Color(0.561f, 0.651f, 0.851f, 1f),
                0.65f,
                LightShadows.Soft,
                0.85f,
                sb);

            // C. Ported Practicals from Blender (exact converted positions; Interior_Warm_Fill converted to Room B DeskLamp; Blender Moon replaced by B)
            Color warmPractical = new Color(1.00f, 0.72f, 0.42f, 1f);
            Color redBeacon = new Color(1.00f, 0.14f, 0.12f, 1f);

            CreatePointLight(lightsRoot.transform, "TSF_Light_Porch_Warm", new Vector3(0.0000f, 2.7500f, -2.0800f), warmPractical, 3.2f, 8.5f, LightShadows.Soft, 0.80f, sb);
            CreatePointLight(lightsRoot.transform, "TSF_Light_EntranceSign", new Vector3(4.6200f, 2.2268f, 26.6200f), warmPractical, 2.6f, 8.0f, LightShadows.None, 0f, sb);
            CreatePointLight(lightsRoot.transform, "TSF_Light_Tower_Red_Apex", new Vector3(-16.0000f, 23.8000f, -11.0000f), redBeacon, 4.5f, 14.0f, LightShadows.None, 0f, sb);
            CreatePointLight(lightsRoot.transform, "TSF_Light_Tower_Red_Deck", new Vector3(-15.2000f, 19.7500f, -10.2000f), redBeacon, 2.8f, 10.0f, LightShadows.None, 0f, sb);

            // Room B practicals (1 converted from Interior_Warm_Fill + 3 new)
            CreatePointLight(lightsRoot.transform, "TSF_Light_RoomB_DeskLamp", new Vector3(-3.033f, 1.420f, -9.900f), new Color(1.00f, 0.76f, 0.46f, 1f), 2.4f, 5.5f, LightShadows.Soft, 0.75f, sb);
            CreatePointLight(lightsRoot.transform, "TSF_Light_RoomB_MeterLamps", new Vector3(-4.850f, 1.120f, -7.994f), new Color(0.58f, 0.78f, 1.00f, 1f), 0.55f, 2.5f, LightShadows.None, 0f, sb);
            CreatePointLight(lightsRoot.transform, "TSF_Light_RoomB_Spill_WinE2", new Vector3(-5.350f, 1.980f, -8.100f), new Color(1.00f, 0.74f, 0.44f, 1f), 0.45f, 3.2f, LightShadows.None, 0f, sb);
            CreatePointLight(lightsRoot.transform, "TSF_Light_RoomB_Spill_WinRear", new Vector3(0.000f, 1.980f, -9.850f), new Color(1.00f, 0.74f, 0.44f, 1f), 0.45f, 3.2f, LightShadows.None, 0f, sb);

            // Room A practical (1 dim warm ceiling)
            CreatePointLight(lightsRoot.transform, "TSF_Light_RoomA_Ceiling", new Vector3(-0.035f, 3.100f, -4.395f), new Color(1.00f, 0.78f, 0.52f, 1f), 1.4f, 5.5f, LightShadows.None, 0f, sb);

            // Room D practicals (1 hanging work lamp + 2 window spills)
            CreatePointLight(lightsRoot.transform, "TSF_Light_RoomD_HangingLamp", new Vector3(-4.300f, 2.250f, -3.170f), new Color(1.00f, 0.76f, 0.48f, 1f), 2.2f, 5.5f, LightShadows.None, 0f, sb);
            CreatePointLight(lightsRoot.transform, "TSF_Light_RoomD_Spill_WinFR", new Vector3(-3.500f, 1.980f, -3.150f), new Color(1.00f, 0.74f, 0.44f, 1f), 0.45f, 3.2f, LightShadows.None, 0f, sb);
            CreatePointLight(lightsRoot.transform, "TSF_Light_RoomD_Spill_WinE1", new Vector3(-5.350f, 1.980f, -4.900f), new Color(1.00f, 0.74f, 0.44f, 1f), 0.45f, 3.2f, LightShadows.None, 0f, sb);

            // Global Post-Processing Volume
            var volGo = new GameObject("TSF_U6a_GlobalVolume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 1f;
            vol.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            sb.AppendLine($"Created Global Volume: {volGo.name} -> {VolumeProfilePath}");

            bool saved = EditorSceneManager.SaveScene(scene, TargetScenePath);
            if (!saved) throw new InvalidOperationException("Failed saving " + TargetScenePath);
            AssetDatabase.SaveAssets();

            sb.AppendLine($"Saved Scene: {TargetScenePath}");
            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            string leaf = Path.GetFileName(folder);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static void CreateDirectionalLight(
            Transform parent, string name, Vector3 pos, Vector3 euler, Color color,
            float intensity, LightShadows shadows, float shadowStrength, StringBuilder sb)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(euler);
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = color;
            l.intensity = intensity;
            l.shadows = shadows;
            l.shadowStrength = shadowStrength;
            sb.AppendLine($"LIGHT|{name}|Directional|color=({color.r:F3},{color.g:F3},{color.b:F3})|I={intensity:F2}|euler=({euler.x:F1},{euler.y:F1},{euler.z:F1})|dir={go.transform.forward}|shadows={shadows}");
        }

        private static void CreatePointLight(
            Transform parent, string name, Vector3 pos, Color color,
            float intensity, float range, LightShadows shadows, float shadowStrength, StringBuilder sb)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows;
            if (shadows != LightShadows.None) l.shadowStrength = shadowStrength;
            sb.AppendLine($"LIGHT|{name}|Point|color=({color.r:F3},{color.g:F3},{color.b:F3})|I={intensity:F2}|range={range:F2}|pos=({pos.x:F4},{pos.y:F4},{pos.z:F4})|shadows={shadows}");
        }
    }
}
