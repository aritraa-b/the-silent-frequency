using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U6a.PlayMode
{
    public class TSF_U6a_PlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/TSF_U6a_LightingTest.unity";

        private static readonly (string relPath, string expectedSha256)[] Step0Baselines =
        {
            ("Assets/Prefabs/TSF_Player.prefab", "d92e58a0a3edf82217456d4a4b41696e2359f3bd585c386ab2cb6c4d9cccf7bc"),
            ("Assets/Prefabs/TSF_Player_U2b.prefab", "4221eb465d9ac9d832d18a71ab969185dc96148e522dc375af8471dafa0f14e5"),
            ("Assets/Scenes/SampleScene.unity", "07fce8b04804ddccb3026db5b43d8dc41ba138e49d50d36a5c24877081eacdca"),
            ("Assets/Scenes/TSF_U1_ImportTest.unity", "4d6b2473600d49f05b76881c1c1a0f0dc306923700d2dcd821f99310bc2182f9"),
            ("Assets/Scenes/TSF_U1c_DoorTest.unity", "18e59195fece89e431266185800c65fa57eaeaa19a30f1d1c7b40d99032a495c"),
            ("Assets/Scenes/TSF_U1d_RoomBTest.unity", "9f42fa3d2a380f2a9d0ccd4d0a298a818bd08362c6da9c7f5baad1d81e7930a4"),
            ("Assets/Scenes/TSF_U1e_RoomDTest.unity", "2d91403de7842aa91d45ae36f81f7151cfa4cb9f073fa098814e5d669ccedf3f"),
            ("Assets/Scenes/TSF_U1f_WorldTest.unity", "0c1b44526f4b9220fd8fa88d65adec9bc3b4d0846256218179c17803a66366ce"),
            ("Assets/Scenes/TSF_U2a_PlayerTest.unity", "5ed6b0065ddbe67b6522f0504a92a966b45c5813ff8371055534a1e83f279328"),
            ("Assets/Scenes/TSF_U2b_InteractTest.unity", "1ecd8922ba19271d6c5d72530b16ae5e0fb7560ca6fdfda9f28c376854efe1f8"),
            ("Assets/Settings/DefaultVolumeProfile.asset", "2cd0071e5008eecdca56b4df7554569269751c657cfad07e31387cab0d298cd7"),
            ("Assets/Settings/Mobile_RPAsset.asset", "8d551911e1e411b063203e4ee970b4c1bcc209dc561aa7ecfe8824f85c2498f4"),
            ("Assets/Settings/Mobile_Renderer.asset", "aa93274c9521fa941170becec9e87c5fa36b8587eefd5eeb5c0eed0d1d4b1dbe"),
            ("Assets/Settings/PC_RPAsset.asset", "92cc0975c4ebe398f323d43dc6f68690ae1ae019948bd6491e7542a20f740ace"),
            ("Assets/Settings/PC_Renderer.asset", "3d0b01d8ded3327263b6690be128a3de58d17c514943ae42fe743a3e084a9c79"),
            ("Assets/Settings/SampleSceneProfile.asset", "a8677d4bac051d24caa11cd622e39f968155ee277bfce132274f1de225692fe9"),
            ("Assets/Settings/UniversalRenderPipelineGlobalSettings.asset", "f074f70005181226c7614cbfb06b064e692c1032763bef94ccf334d91d0056d0"),
        };

        private static IEnumerator LoadU6aScene()
        {
#if UNITY_EDITOR
            var op = EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(op, "LoadSceneAsyncInPlayMode returned null for " + ScenePath);
            while (!op.isDone) yield return null;
            yield return null;
#else
            Assert.Fail("U6a PlayMode tests require UNITY_EDITOR for unbuilt test scene loading.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator U6a_Test01_SceneLoads_ZeroMissingReferences()
        {
            yield return LoadU6aScene();

            Scene active = SceneManager.GetActiveScene();
            Assert.AreEqual(ScenePath, active.path);
            Assert.IsTrue(active.isLoaded);
            Assert.Greater(active.rootCount, 0);

            int missingScripts = 0;
            var missingRefs = new List<string>();

#if UNITY_EDITOR
            foreach (GameObject root in active.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    Component[] comps = t.GetComponents<Component>();
                    for (int i = 0; i < comps.Length; i++)
                    {
                        Component c = comps[i];
                        if (c == null)
                        {
                            missingScripts++;
                            missingRefs.Add($"MissingScript on {t.name}");
                            continue;
                        }
                        CheckSerializedRefs(c, $"{t.name}.{c.GetType().Name}", missingRefs);
                    }
                }
            }

            foreach (UnityEngine.Object settingsObj in Resources.FindObjectsOfTypeAll<RenderSettings>())
                CheckSerializedRefs(settingsObj, "RenderSettings", missingRefs);
            foreach (UnityEngine.Object lmObj in Resources.FindObjectsOfTypeAll<LightmapSettings>())
                CheckSerializedRefs(lmObj, "LightmapSettings", missingRefs);
#endif

            Assert.AreEqual(0, missingScripts, "Missing scripts found: " + string.Join("; ", missingRefs));
            Assert.AreEqual(0, missingRefs.Count, "Broken serialized ObjectReferences: " + string.Join("; ", missingRefs));

            GameObject player = GameObject.Find("TSF_Player");
            Assert.IsNotNull(player, "TSF_Player missing from U6a scene.");
            Camera playerCam = player.GetComponentInChildren<Camera>(true);
            Assert.IsNotNull(playerCam, "PlayerCamera missing on TSF_Player.");
            var uacd = playerCam.GetComponent<UniversalAdditionalCameraData>();
            Assert.IsNotNull(uacd, "UniversalAdditionalCameraData missing on PlayerCamera.");
            Assert.IsTrue(uacd.renderPostProcessing, "PlayerCamera must have renderPostProcessing enabled in U6a.");

            GameObject volGo = GameObject.Find("TSF_U6a_GlobalVolume");
            Assert.IsNotNull(volGo, "TSF_U6a_GlobalVolume missing.");
            var vol = volGo.GetComponent<Volume>();
            Assert.IsNotNull(vol);
            Assert.IsTrue(vol.isGlobal);
            Assert.IsNotNull(vol.sharedProfile);
            Assert.IsTrue(vol.sharedProfile.TryGet(out Tonemapping tone) && tone.active);
            Assert.IsTrue(vol.sharedProfile.TryGet(out Bloom bloom) && bloom.active);
            Assert.IsTrue(vol.sharedProfile.TryGet(out Vignette vig) && vig.active);
            Assert.IsTrue(vol.sharedProfile.TryGet(out ColorAdjustments ca) && ca.active);
            Assert.IsTrue(vol.sharedProfile.TryGet(out FilmGrain fg) && fg.active);
        }

        [UnityTest]
        public IEnumerator U6a_Test02_LightBudgets_ShadowCasters_MoonOrientation()
        {
            yield return LoadU6aScene();

            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include);
            int directional = 0;
            int nonDirectional = 0;
            int shadowCasters = 0;
            Light moon = null;

            foreach (Light l in lights)
            {
                Assert.IsFalse(l.name.Contains("RoomC", StringComparison.OrdinalIgnoreCase), $"Forbidden Room C light: {l.name}");
                Assert.IsFalse(l.name.Contains("RoomE", StringComparison.OrdinalIgnoreCase), $"Forbidden Room E light: {l.name}");

                if (l.type == LightType.Directional)
                {
                    directional++;
                    moon = l;
                }
                else
                {
                    nonDirectional++;
                }

                if (l.shadows != LightShadows.None)
                    shadowCasters++;
            }

            Assert.AreEqual(1, directional, "Expected exactly 1 directional light.");
            Assert.LessOrEqual(nonDirectional, 14, $"Non-directional light count {nonDirectional} exceeds budget 14.");
            Assert.LessOrEqual(shadowCasters, 3, $"Shadow caster count {shadowCasters} exceeds budget 3.");
            Assert.IsNotNull(moon);

            Vector3 dir = moon.transform.forward.normalized;
            Assert.Less(dir.z, 0f, $"Moon must travel generally south (-Z in Unity): forward={dir}");
            Assert.Greater(Mathf.Abs(dir.x), 0.05f, $"Moon must be angled sideways: forward={dir}");
            float elevDeg = Mathf.Asin(Mathf.Clamp(-dir.y, -1f, 1f)) * Mathf.Rad2Deg;
            Assert.GreaterOrEqual(elevDeg, 30f, $"Moon elevation {elevDeg:F2} deg below 30 deg.");
            Assert.LessOrEqual(elevDeg, 40f, $"Moon elevation {elevDeg:F2} deg above 40 deg.");

            Assert.LessOrEqual(QualitySettings.shadowDistance, 60f);
            Assert.LessOrEqual(QualitySettings.shadowCascades, 2);
            Assert.IsTrue(RenderSettings.fog);
            Assert.AreEqual(FogMode.ExponentialSquared, RenderSettings.fogMode);
            Assert.IsNotNull(RenderSettings.skybox);
            Assert.AreEqual(AmbientMode.Trilight, RenderSettings.ambientMode);
        }

        [UnityTest]
        public IEnumerator U6a_Test03_PortedLightPositions_Within1mm()
        {
            yield return LoadU6aScene();

            var expectedPorted = new (string name, Vector3 pos)[]
            {
                ("TSF_Light_Porch_Warm",     new Vector3(  0.0000f,  2.7500f,  -2.0800f)),
                ("TSF_Light_EntranceSign",   new Vector3(  4.6200f,  2.2268f,  26.6200f)),
                ("TSF_Light_Tower_Red_Apex", new Vector3(-16.0000f, 23.8000f, -11.0000f)),
                ("TSF_Light_Tower_Red_Deck", new Vector3(-15.2000f, 19.7500f, -10.2000f)),
            };

            foreach (var item in expectedPorted)
            {
                GameObject go = GameObject.Find(item.name);
                Assert.IsNotNull(go, $"Missing ported light {item.name}");
                float dist = Vector3.Distance(go.transform.position, item.pos);
                Assert.LessOrEqual(dist, 0.001f, $"{item.name} offset {dist:F6}m > 1mm (actual={go.transform.position}, expected={item.pos})");
            }

            GameObject deskLampLight = GameObject.Find("TSF_Light_RoomB_DeskLamp");
            GameObject deskLampProp = GameObject.Find("TSF_Prop_DeskLamp");
            Assert.IsNotNull(deskLampLight);
            Assert.IsNotNull(deskLampProp);
            var r = deskLampProp.GetComponentInChildren<Renderer>();
            Assert.IsNotNull(r);
            float lampDist = Vector3.Distance(deskLampLight.transform.position, r.bounds.center);
            Assert.LessOrEqual(lampDist, 0.15f, $"RoomB DeskLamp light is {lampDist:F4}m from TSF_Prop_DeskLamp bounds center.");
        }

        [Test]
        public void U6a_Test04_ExistingAssets_Step0_SHA256_Unchanged()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            using var sha = SHA256.Create();

            foreach (var entry in Step0Baselines)
            {
                string fullPath = Path.Combine(projectRoot, entry.relPath);
                Assert.IsTrue(File.Exists(fullPath), $"Missing baseline asset: {entry.relPath}");
                byte[] bytes = File.ReadAllBytes(fullPath);
                string actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                Assert.AreEqual(64, actual.Length, $"Invalid hash length for {entry.relPath}");
                Assert.AreEqual(entry.expectedSha256, actual, $"Baseline SHA-256 mismatch on {entry.relPath}");
            }
        }

#if UNITY_EDITOR
        private static void CheckSerializedRefs(UnityEngine.Object obj, string label, List<string> errors)
        {
            if (obj == null) return;
            using var so = new SerializedObject(obj);
            SerializedProperty prop = so.GetIterator();
            bool enterChildren = true;
            while (prop.Next(enterChildren))
            {
                enterChildren = prop.propertyType != SerializedPropertyType.String;
                if (prop.propertyType == SerializedPropertyType.ObjectReference)
                {
                    if (prop.objectReferenceValue == null && prop.objectReferenceEntityIdValue != EntityId.None)
                    {
                        errors.Add($"{label}.{prop.propertyPath} (missing entityId {prop.objectReferenceEntityIdValue})");
                    }
                }
            }
        }
#endif
    }
}
