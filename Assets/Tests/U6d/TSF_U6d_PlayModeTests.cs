using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using NUnit.Framework;
using TSF.Audio;
using TSF.Doors;
using TSF.Interaction;
using TSF.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U6d.PlayMode
{
    public class TSF_U6d_PlayModeTests
    {
        private const string U6dScenePath = "Assets/Scenes/TSF_U6d_PlayTest.unity";
        private const float RoomFloorY = 0.49f;

        private int _savedCaptureFramerate;

        private static readonly (string relPath, string expectedSha256)[] Step0Baselines =
        {
            ("Assets/Lighting/U6a/TSF_Player_U6a.prefab", "0024cb0ac9c3d0776134a90d22cc95e38226d81089c2d9d89c271993c59d90a5"),
            ("Assets/Lighting/U6a/TSF_U6a_PostProcess.asset", "a0d135705af2f4593c68b1a2200d3b39d00af6ea485d9cc8ad6396e6094996bb"),
            ("Assets/Lighting/U6a/TSF_U6a_DuskSky.mat", "e4637fa77e687475a584c9131990c7b8e3864a8fc52843ab3e55893c8ba63795"),
            ("Assets/Lighting/U6b/TSF_Mat_Glass_Night.mat", "9384e243f0313ebcef0770e18c4b8146e796914db9751cf2fd3c765acabe3f47"),
            ("Assets/Lighting/U6c/TSF_Mat_Glass_Night2.mat", "485b5290360dd60aee5c401de627770169cdcba2241e751750c1a8cfc5cc1344"),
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
            ("Assets/Scenes/TSF_U6c_LightingTest.unity", "22c3cc2964884b61d5429c9e312b224e55a076cb6a24be03207204537bd06631"),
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
        private class MaterialHashManifest { public MaterialHashEntry[] materials; }

        [Serializable]
        private class MaterialHashEntry
        {
            public string name;
            public string mat_sha256;
            public string meta_sha256;
            public bool is_prior_16;
        }

        private struct PlayerHarness
        {
            public GameObject Root;
            public TSF_PlayerMotor Motor;
            public TSF_PlayerLook Look;
            public TSF_CursorLock Cursor;
            public TSF_InteractionRaycaster Raycaster;
            public TSF_InteractionPrompt Prompt;
            public TSF_TestPlayerInput Input;
        }

        [OneTimeSetUp]
        public void InitSuite()
        {
            _savedCaptureFramerate = Time.captureFramerate;
            Time.captureFramerate = 60;
        }

        [OneTimeTearDown]
        public void CleanupSuite()
        {
            Time.captureFramerate = _savedCaptureFramerate;
            TSF_SoundEventBus.Clear();
        }

        [TearDown]
        public void CleanupPerTest()
        {
            TSF_SoundEventBus.Clear();
        }

        private static IEnumerator LoadU6dScene()
        {
#if UNITY_EDITOR
            var op = EditorSceneManager.LoadSceneAsyncInPlayMode(U6dScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            Assert.IsNotNull(op, "LoadSceneAsyncInPlayMode returned null for " + U6dScenePath);
            while (!op.isDone) yield return null;
            yield return null;
#else
            Assert.Fail("U6d PlayMode tests require UNITY_EDITOR.");
            yield break;
#endif
        }

        private static PlayerHarness AttachPlayerHarness()
        {
            var go = GameObject.Find("TSF_Player");
            Assert.IsNotNull(go, "TSF_Player missing in U6d scene");

            var inputSys = go.GetComponent<TSF_InputSystemPlayerInput>();
            if (inputSys != null) inputSys.enabled = false;

            var input = new TSF_TestPlayerInput();
            var motor = go.GetComponent<TSF_PlayerMotor>();
            var look = go.GetComponent<TSF_PlayerLook>();
            var cursor = go.GetComponent<TSF_CursorLock>();
            var raycaster = go.GetComponentInChildren<TSF_InteractionRaycaster>();
            var prompt = go.GetComponent<TSF_InteractionPrompt>();

            Assert.IsNotNull(motor);
            Assert.IsNotNull(look);
            Assert.IsNotNull(cursor);
            Assert.IsNotNull(raycaster);
            Assert.IsNotNull(prompt);

            motor.SetInputProvider(input);
            look.SetInputProvider(input);
            cursor.SetInputProvider(input);
            raycaster.SetInputProvider(input);
            cursor.SetLocked(true);

            return new PlayerHarness
            {
                Root = go,
                Motor = motor,
                Look = look,
                Cursor = cursor,
                Raycaster = raycaster,
                Prompt = prompt,
                Input = input,
            };
        }

        private static Collider RequireCollider(string objectName)
        {
            GameObject go = GameObject.Find(objectName);
            Assert.IsNotNull(go, $"Missing scene object: {objectName}");
            Collider[] cols = go.GetComponents<Collider>();
            Assert.IsTrue(cols.Length > 0, $"No Collider on {objectName}");
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i].isTrigger) return cols[i];
            }
            return cols[0];
        }

        private static Vector3 GetAimCenter(string objectName)
        {
            Collider col = RequireCollider(objectName);
            var mf = col.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
                return col.transform.TransformPoint(mf.sharedMesh.bounds.center);
            return col.bounds.center;
        }

        private static IEnumerator PositionAndAimAt(PlayerHarness h, Vector3 playerFootPos, Vector3 lookTargetWorld)
        {
            h.Motor.ResetVelocityAndPose(playerFootPos + Vector3.up * 0.15f, 0f);
            h.Input.ResetAll();
            for (int i = 0; i < 6; i++) yield return null;

            AimAtTarget(h, lookTargetWorld);
            yield return null;
        }

        private static void AimAtTarget(PlayerHarness h, Vector3 targetWorld)
        {
            Vector3 camPos = h.Motor.CameraTransform.position;
            Vector3 dir = (targetWorld - camPos).normalized;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
            h.Look.SetOrientation(yaw, pitch);
            Physics.SyncTransforms();
            h.Raycaster.UpdateFocus();
        }

        private static IEnumerator PressInteractOnce(PlayerHarness h)
        {
            h.Input.InteractPressed = true;
            yield return null;
            h.Input.InteractPressed = false;
        }

        // (a) Scene loads with 0 missing references
        [UnityTest]
        public IEnumerator U6d_Test01_SceneLoads_ZeroMissingReferences()
        {
            yield return LoadU6dScene();

            Scene active = SceneManager.GetActiveScene();
            Assert.AreEqual(U6dScenePath, active.path);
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

        // (b) 1 directional light, <= 14 non-directional, shadow-casting non-directional == 1 (Room B desk lamp only)
        [UnityTest]
        public IEnumerator U6d_Test02_LightBudgets_SingleNonDirShadowCaster_DeskLamp()
        {
            yield return LoadU6dScene();

            Light[] lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include);
            int directional = 0, nonDirectional = 0;
            var nonDirShadowCasters = new List<string>();

            foreach (Light l in lights)
            {
                Assert.IsFalse(l.name.Contains("RoomC", StringComparison.OrdinalIgnoreCase));
                Assert.IsFalse(l.name.Contains("RoomE", StringComparison.OrdinalIgnoreCase));
                if (l.type == LightType.Directional)
                {
                    directional++;
                    Assert.AreNotEqual(LightShadows.None, l.shadows);
                }
                else
                {
                    nonDirectional++;
                    if (l.shadows != LightShadows.None)
                        nonDirShadowCasters.Add(l.name);
                }
            }

            Assert.AreEqual(1, directional);
            Assert.LessOrEqual(nonDirectional, 14);
            Assert.AreEqual(1, nonDirShadowCasters.Count, $"Expected 1 non-directional shadow caster, got: {string.Join(",", nonDirShadowCasters)}");
            Assert.AreEqual("TSF_Light_RoomB_DeskLamp", nonDirShadowCasters[0]);

            Light porchLight = GameObject.Find("TSF_Light_Porch_Warm").GetComponent<Light>();
            Assert.AreEqual(LightShadows.None, porchLight.shadows);
        }

        // (c) Real player + test input: E opens fuse box overlay with specified text & raises 1 sound event; E and Esc close it
        [UnityTest]
        public IEnumerator U6d_Test03_FuseBoxNote_Interact_Overlay_Sound_E_Esc()
        {
            yield return LoadU6dScene();
            PlayerHarness h = AttachPlayerHarness();

            GameObject fuseGo = GameObject.Find("TSF_Prop_FuseBox");
            Assert.IsNotNull(fuseGo);
            Assert.IsNull(fuseGo.GetComponent<TSF_SimpleInteractable>(), "TSF_SimpleInteractable must be replaced on TSF_Prop_FuseBox");
            Assert.AreEqual(LayerMask.NameToLayer("Interactable"), fuseGo.layer);

            bool hasTriggerCol = false;
            foreach (var c in fuseGo.GetComponents<Collider>())
                if (c.isTrigger) hasTriggerCol = true;
            Assert.IsTrue(hasTriggerCol, "Trigger collider missing on TSF_Prop_FuseBox");

            var fuseNote = fuseGo.GetComponent<TSF_FuseBoxNote>();
            Assert.IsNotNull(fuseNote);
            Assert.AreEqual("Inspect Fuse Box", fuseNote.PromptText);
            Assert.AreEqual("Fuse Box [PLACEHOLDER]", fuseNote.NoteTitle);
            Assert.AreEqual(
                "[PLACEHOLDER] The fuse panel is open. One fuse slot is empty. A spare fuse is needed before the breakers will hold.",
                fuseNote.NoteBody);

            var events = new List<TSF_SoundEvent>();
            Action<TSF_SoundEvent> onEvt = e => events.Add(e);
            TSF_SoundEventBus.Subscribe(onEvt);
            try
            {
                Vector3 aim = GetAimCenter("TSF_Prop_FuseBox");
                yield return PositionAndAimAt(h, new Vector3(aim.x, RoomFloorY, aim.z) + Vector3.forward, aim);
                Assert.AreEqual("TSF_Prop_FuseBox", h.Raycaster.CurrentFocusCollider?.gameObject.name);
                Assert.AreEqual("[E] Inspect Fuse Box", h.Prompt.DisplayedPromptText);

                // Press E to open
                events.Clear();
                yield return PressInteractOnce(h);
                Assert.IsTrue(fuseNote.IsOpen, "Fuse box overlay did not open on E");
                Assert.AreEqual(fuseNote, TSF_FuseBoxNote.ActiveNote);
                Assert.AreEqual(1, events.Count, "Opening fuse box must raise 1 sound event");
                Assert.AreEqual(TSF_SoundCategory.Object, events[0].Category);
                Assert.AreEqual(0.15f, events[0].Loudness, 0.001f);
                Assert.AreEqual(3.0f, events[0].Radius, 0.001f);

                // Press E to close (0 sound events)
                events.Clear();
                yield return PressInteractOnce(h);
                Assert.IsFalse(fuseNote.IsOpen, "E must close open fuse box overlay");
                Assert.IsNull(TSF_FuseBoxNote.ActiveNote);
                Assert.AreEqual(0, events.Count, "Closing fuse box overlay must raise 0 sound events");

                // Re-open with E, then close with Esc (0 sound events on Esc)
                events.Clear();
                yield return PressInteractOnce(h);
                Assert.IsTrue(fuseNote.IsOpen);
                Assert.AreEqual(1, events.Count);

                events.Clear();
                h.Input.EscapePressed = true;
                yield return null;
                h.Input.EscapePressed = false;
                Assert.IsFalse(fuseNote.IsOpen, "Esc must close open fuse box overlay");
                Assert.IsNull(TSF_FuseBoxNote.ActiveNote);
                Assert.AreEqual(0, events.Count);
            }
            finally
            {
                TSF_SoundEventBus.Unsubscribe(onEvt);
            }
        }

        // (d) Levers, doors and the two other notes still work in TSF_U6d_PlayTest
        [UnityTest]
        public IEnumerator U6d_Test04_Levers_Doors_And_TwoOtherNotes_Work()
        {
            yield return LoadU6dScene();
            PlayerHarness h = AttachPlayerHarness();

            var events = new List<TSF_SoundEvent>();
            Action<TSF_SoundEvent> onEvt = e => events.Add(e);
            TSF_SoundEventBus.Subscribe(onEvt);
            try
            {
                // Doors (Main, D1, D2, D3, D4, D5)
                var doorSpecs = new (string pivot, string leaf, Vector3 standPos, bool expectLocked)[]
                {
                    ("TSF_Door_Main_Pivot", "TSF_Station_Door_Main", new Vector3(-0.15f, 0.02f, -1.45f), false),
                    ("TSF_Door_D1_Pivot", "TSF_Prop_Door_Interior_D1_Leaf", new Vector3(1.00f, RoomFloorY, -4.40f), false),
                    ("TSF_Door_D2_Pivot", "TSF_Prop_Door_Interior_D2_Leaf", new Vector3(-1.05f, RoomFloorY, -4.40f), false),
                    ("TSF_Door_D3_PivotL", "TSF_Prop_Door_Interior_D3_LeafL", new Vector3(-0.35f, RoomFloorY, -4.95f), false),
                    ("TSF_Door_D4_Pivot", "TSF_Prop_Door_Interior_D4_Leaf", new Vector3(3.15f, RoomFloorY, -6.84f), false),
                    ("TSF_Door_D5_Pivot", "TSF_Prop_Door_Interior_D5_Leaf", new Vector3(1.00f, RoomFloorY, -8.80f), true),
                };

                foreach (var s in doorSpecs)
                {
                    var door = GameObject.Find(s.pivot).GetComponent<TSF_Door>();
                    yield return PositionAndAimAt(h, s.standPos, GetAimCenter(s.leaf));
                    Assert.IsNotNull(h.Raycaster.CurrentFocus, $"Door {s.pivot} not focused");
                    Assert.AreEqual(s.expectLocked ? "Locked" : "Open", h.Raycaster.CurrentPrompt);

                    events.Clear();
                    yield return PressInteractOnce(h);
                    for (int f = 0; f < 45; f++) yield return null;
                    Assert.AreEqual(1, events.Count);

                    if (s.expectLocked)
                    {
                        Assert.IsFalse(door.IsOpen);
                        Assert.AreEqual(0.3f, events[0].Loudness, 0.001f);
                    }
                    else
                    {
                        Assert.IsTrue(door.IsOpen, $"{s.pivot} failed to open");
                        Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(door.HingePivot.localEulerAngles.y, door.OpenAngle)), 1.0f);
                        AimAtTarget(h, GetAimCenter(s.leaf));
                        yield return PressInteractOnce(h);
                        for (int f = 0; f < 45; f++) yield return null;
                        Assert.IsFalse(door.IsOpen, $"{s.pivot} failed to close");
                    }
                }

                // All 6 breaker levers + BreakerBank state
                var bank = GameObject.Find("TSF_Prop_BreakerPanel").GetComponent<TSF_BreakerBank>();
                for (int i = 1; i <= 6; i++)
                {
                    string sName = $"TSF_Prop_BreakerPanel_Switch_{i}";
                    var lever = GameObject.Find(sName).GetComponent<TSF_Lever>();
                    Vector3 aim = GetAimCenter(sName);
                    yield return PositionAndAimAt(h, new Vector3(aim.x, RoomFloorY, aim.z + 1.0f), aim);
                    events.Clear();
                    yield return PressInteractOnce(h);
                    for (int f = 0; f < 22; f++) yield return null;
                    Assert.IsTrue(lever.IsOn);
                    Assert.IsTrue(bank.GetState(i - 1));
                    Assert.AreEqual(1, events.Count);
                }

                // Two other notes (ClueNote and PowerNote)
                var clueNote = GameObject.Find("TSF_Prop_ClueNote").GetComponent<TSF_ReadableNote>();
                Vector3 clueAim = GetAimCenter("TSF_Prop_ClueNote");
                yield return PositionAndAimAt(h, new Vector3(clueAim.x + 1.0f, RoomFloorY, clueAim.z), clueAim);
                events.Clear();
                yield return PressInteractOnce(h);
                Assert.IsTrue(clueNote.IsOpen);
                Assert.AreEqual(0, events.Count);
                yield return PressInteractOnce(h);
                Assert.IsFalse(clueNote.IsOpen);

                var powerNote = GameObject.Find("TSF_Prop_PowerNote").GetComponent<TSF_ReadableNote>();
                Vector3 pAim = GetAimCenter("TSF_Prop_PowerNote");
                yield return PositionAndAimAt(h, new Vector3(pAim.x, RoomFloorY, pAim.z + 1.0f), pAim);
                events.Clear();
                yield return PressInteractOnce(h);
                Assert.IsTrue(powerNote.IsOpen);
                Assert.AreEqual(0, events.Count);
                h.Input.EscapePressed = true;
                yield return null;
                h.Input.EscapePressed = false;
                Assert.IsFalse(powerNote.IsOpen);
            }
            finally
            {
                TSF_SoundEventBus.Unsubscribe(onEvt);
            }
        }

        // (e) Every existing scene, prefab, URP/volume asset & 16 prior materials unchanged
        [Test]
        public void U6d_Test05_ExistingAssets_And_16Materials_SHA256_Unchanged()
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
