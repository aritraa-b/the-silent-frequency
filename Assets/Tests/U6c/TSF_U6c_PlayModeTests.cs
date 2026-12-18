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

namespace TSF.Tests.U6c.PlayMode
{
    public class TSF_U6c_PlayModeTests
    {
        private const string U6cScenePath = "Assets/Scenes/TSF_U6c_LightingTest.unity";
        private const string U6bScenePath = "Assets/Scenes/TSF_U6b_LightingTest.unity";

        private static readonly string[] WindowNames =
        {
            "TSF_Station_Window_A",
            "TSF_Station_Window_Broken",
            "TSF_Station_Window_East_1",
            "TSF_Station_Window_East_2",
            "TSF_Station_Window_Front_R",
            "TSF_Station_Window_Rear",
        };

        private static readonly (string relPath, string expectedSha256)[] Step0Baselines =
        {
            ("Assets/Lighting/U6a/TSF_Player_U6a.prefab", "0024cb0ac9c3d0776134a90d22cc95e38226d81089c2d9d89c271993c59d90a5"),
            ("Assets/Lighting/U6a/TSF_U6a_PostProcess.asset", "a0d135705af2f4593c68b1a2200d3b39d00af6ea485d9cc8ad6396e6094996bb"),
            ("Assets/Lighting/U6a/TSF_U6a_DuskSky.mat", "e4637fa77e687475a584c9131990c7b8e3864a8fc52843ab3e55893c8ba63795"),
            ("Assets/Lighting/U6b/TSF_Mat_Glass_Night.mat", "9384e243f0313ebcef0770e18c4b8146e796914db9751cf2fd3c765acabe3f47"),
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
            ("Assets/Scenes/TSF_U6a_LightingTest.unity", "1621873872c09ae9d3a3b5ba462bd31e1b34b9bbb43869b79ce618368c4fedcd"),
            ("Assets/Scenes/TSF_U6b_LightingTest.unity", "c70891b406be8d8e06be94b38c92b8d117a6b8969a8132d1ee8a1449d650b2ad"),
            ("Assets/Settings/DefaultVolumeProfile.asset", "2cd0071e5008eecdca56b4df7554569269751c657cfad07e31387cab0d298cd7"),
            ("Assets/Settings/Mobile_RPAsset.asset", "8d551911e1e411b063203e4ee970b4c1bcc209dc561aa7ecfe8824f85c2498f4"),
            ("Assets/Settings/Mobile_Renderer.asset", "aa93274c9521fa941170becec9e87c5fa36b8587eefd5eeb5c0eed0d1d4b1dbe"),
            ("Assets/Settings/PC_RPAsset.asset", "92cc0975c4ebe398f323d43dc6f68690ae1ae019948bd6491e7542a20f740ace"),
            ("Assets/Settings/PC_Renderer.asset", "3d0b01d8ded3327263b6690be128a3de58d17c514943ae42fe743a3e084a9c79"),
            ("Assets/Settings/SampleSceneProfile.asset", "a8677d4bac051d24caa11cd622e39f968155ee277bfce132274f1de225692fe9"),
            ("Assets/Settings/TSF_PlayerInput.inputactions", "afd8ed7508504fb4959984b1040679ba65308b43a1f3f4dfadd1d2175e420e10"),
            ("Assets/Settings/TSF_U2b_PlayerInput.inputactions", "56d0da8834492960543014772669ca8270575e7b7a0e78f0c7c555459675d19f"),
            ("Assets/Settings/UniversalRenderPipelineGlobalSettings.asset", "f074f70005181226c7614cbfb06b064e692c1032763bef94ccf334d91d0056d0"),
        };

        [Serializable]
        private class MaterialHashManifest
        {
            public MaterialHashEntry[] materials;
        }

        [Serializable]
        private class MaterialHashEntry
        {
            public string name;
            public string mat_sha256;
            public string meta_sha256;
            public bool is_prior_16;
        }

        private static IEnumerator LoadScene(string path)
        {
#if UNITY_EDITOR
            var op = EditorSceneManager.LoadSceneAsyncInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(op, "LoadSceneAsyncInPlayMode returned null for " + path);
            while (!op.isDone) yield return null;
            yield return null;
#else
            Assert.Fail("U6c PlayMode tests require UNITY_EDITOR.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator U6c_Test01_SceneLoads_ZeroMissingReferences()
        {
            yield return LoadScene(U6cScenePath);

            Scene active = SceneManager.GetActiveScene();
            Assert.AreEqual(U6cScenePath, active.path);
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

            Assert.AreEqual(0, missingScripts, "Missing scripts: " + string.Join("; ", missingRefs));
            Assert.AreEqual(0, missingRefs.Count, "Broken refs: " + string.Join("; ", missingRefs));

            GameObject player = GameObject.Find("TSF_Player");
            Assert.IsNotNull(player);
            var uacd = player.GetComponentInChildren<Camera>(true).GetComponent<UniversalAdditionalCameraData>();
            Assert.IsNotNull(uacd);
            Assert.IsTrue(uacd.renderPostProcessing);
        }

        [UnityTest]
        public IEnumerator U6c_Test02_LightBudgets_ShadowCasters()
        {
            yield return LoadScene(U6cScenePath);

            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include);
            int directional = 0, nonDirectional = 0, shadowCasters = 0;

            foreach (Light l in lights)
            {
                Assert.IsFalse(l.name.Contains("RoomC", StringComparison.OrdinalIgnoreCase));
                Assert.IsFalse(l.name.Contains("RoomE", StringComparison.OrdinalIgnoreCase));
                if (l.type == LightType.Directional) directional++;
                else nonDirectional++;
                if (l.shadows != LightShadows.None) shadowCasters++;
            }

            Assert.AreEqual(1, directional);
            Assert.LessOrEqual(nonDirectional, 14);
            Assert.LessOrEqual(shadowCasters, 3);
        }

        [Test]
        public void U6c_Test03_ExistingAssets_And_16Materials_SHA256_Unchanged()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            using var sha = SHA256.Create();

            foreach (var entry in Step0Baselines)
            {
                string fullPath = Path.Combine(projectRoot, entry.relPath);
                Assert.IsTrue(File.Exists(fullPath), $"Missing baseline asset: {entry.relPath}");
                string actual = ComputeSha256(sha, fullPath);
                Assert.AreEqual(64, actual.Length);
                Assert.AreEqual(entry.expectedSha256, actual, $"Baseline mismatch: {entry.relPath}");
            }

            string manifestPath = Path.Combine(projectRoot, "Assets/Tests/Data/tsf_material_hashes.json");
            Assert.IsTrue(File.Exists(manifestPath));
            var manifest = JsonUtility.FromJson<MaterialHashManifest>(File.ReadAllText(manifestPath));
            Assert.IsNotNull(manifest);

            int prior16Checked = 0;
            foreach (var m in manifest.materials)
            {
                if (!m.is_prior_16) continue;
                prior16Checked++;
                string matPath = Path.Combine(projectRoot, "Assets/Art/Materials", m.name + ".mat");
                string metaPath = matPath + ".meta";
                Assert.AreEqual(m.mat_sha256, ComputeSha256(sha, matPath), $"Mat mismatch: {m.name}");
                Assert.AreEqual(m.meta_sha256, ComputeSha256(sha, metaPath), $"Meta mismatch: {m.name}");
            }
            Assert.AreEqual(16, prior16Checked);
        }

        [UnityTest]
        public IEnumerator U6c_Test04_WindowGlass_Night2_InU6c_And_Night_InU6b()
        {
            yield return LoadScene(U6cScenePath);
            foreach (string wn in WindowNames)
            {
                GameObject wgo = GameObject.Find(wn);
                Assert.IsNotNull(wgo, $"U6c missing window {wn}");
                Material[] mats = wgo.GetComponentInChildren<Renderer>(true).sharedMaterials;
                Assert.Greater(mats.Length, 2);
                Assert.AreEqual("TSF_Mat_Glass_Night2", mats[2].name, $"U6c {wn} slot[2] expected TSF_Mat_Glass_Night2");
            }

            yield return LoadScene(U6bScenePath);
            foreach (string wn in WindowNames)
            {
                GameObject wgo = GameObject.Find(wn);
                Assert.IsNotNull(wgo, $"U6b missing window {wn}");
                Material[] mats = wgo.GetComponentInChildren<Renderer>(true).sharedMaterials;
                Assert.Greater(mats.Length, 2);
                Assert.AreEqual("TSF_Mat_Glass_Night", mats[2].name, $"U6b {wn} slot[2] expected TSF_Mat_Glass_Night");
            }
        }

        private static string ComputeSha256(SHA256 sha, string fullPath)
        {
            byte[] bytes = File.ReadAllBytes(fullPath);
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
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
