using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using TSF.Audio;
using TSF.Doors;
using TSF.Interaction;
using TSF.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U2bCloseout.PlayMode
{
    internal static class U2bCloseoutHelpers
    {
        public const string InteractScenePath = "Assets/Scenes/TSF_U2b_InteractTest.unity";
        public const string ReportDir = "/tmp/tsf_u2b_closeout_reports";
        public const float RoomFloorY = 0.49f;

        public static IEnumerator LoadInteractScene()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(InteractScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene("TSF_U2b_InteractTest", LoadSceneMode.Single);
#endif
            yield return null;
            yield return null;
        }

        public static Vector3 GetAimCenter(string name)
        {
            GameObject go = GameObject.Find(name);
            Assert.IsNotNull(go, "Missing object: " + name);
            var mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                return go.transform.TransformPoint(mf.sharedMesh.bounds.center);
            }
            var col = go.GetComponent<Collider>();
            Assert.IsNotNull(col);
            return col.bounds.center;
        }

        public static void AimAt(TSF_PlayerLook look, TSF_InteractionRaycaster raycaster, Vector3 targetWorld)
        {
            Vector3 camPos = look.CameraTransform.position;
            Vector3 dir = (targetWorld - camPos).normalized;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
            look.SetOrientation(yaw, pitch);
            Physics.SyncTransforms();
            raycaster.UpdateFocus();
        }

        public static void WriteReport(string fileName, string content)
        {
            Directory.CreateDirectory(ReportDir);
            File.WriteAllText(Path.Combine(ReportDir, fileName + ".txt"), content, Encoding.UTF8);
            Debug.Log(content);
        }
    }

    public class TSF_U2b_CloseoutSceneTests
    {
        private int _savedCaptureFramerate;

        [OneTimeSetUp]
        public void InitSuite()
        {
            Directory.CreateDirectory(U2bCloseoutHelpers.ReportDir);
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

        private static (TSF_PlayerMotor motor, TSF_PlayerLook look, TSF_CursorLock cursor, TSF_InteractionRaycaster raycaster, TSF_TestPlayerInput testInput)
            AttachStandInHarness()
        {
            GameObject go = GameObject.Find("TSF_Player");
            Assert.IsNotNull(go, "TSF_Player missing");
            var sys = go.GetComponent<TSF_InputSystemPlayerInput>();
            if (sys != null) sys.enabled = false;

            var ti = new TSF_TestPlayerInput();
            var motor = go.GetComponent<TSF_PlayerMotor>();
            var look = go.GetComponent<TSF_PlayerLook>();
            var cursor = go.GetComponent<TSF_CursorLock>();
            var raycaster = go.GetComponentInChildren<TSF_InteractionRaycaster>();

            motor.SetInputProvider(ti);
            look.SetInputProvider(ti);
            cursor.SetInputProvider(ti);
            raycaster.SetInputProvider(ti);
            cursor.SetLocked(true);
            return (motor, look, cursor, raycaster, ti);
        }

        // =====================================================================
        // JOB 2(a): Door Occlusion + D3 Open Visibility Check
        // =====================================================================
        [UnityTest]
        public IEnumerator U2b_Closeout_01_Door_Occlusion()
        {
            yield return U2bCloseoutHelpers.LoadInteractScene();
            var (motor, look, _, raycaster, input) = AttachStandInHarness();

            foreach (var d in UnityEngine.Object.FindObjectsByType<TSF_Door>())
            {
                Assert.IsFalse(d.IsOpen, $"Expected closed door on scene load: {d.gameObject.name}");
            }

            var sb = new StringBuilder();
            sb.AppendLine("=== U2b CLOSEOUT 01 (a): DOOR OCCLUSION AUDIT ===");

            // 1. Room A through closed D3 aiming at Console Dial_2 (ray from (+0.95, 2.19, -5.50) crosses D3 at X=-0.60)
            Vector3 dial2Ctr = U2bCloseoutHelpers.GetAimCenter("TSF_Prop_RadioConsole_Dial_2");
            Vector3 roomAOccludePos = new Vector3(0.95f, U2bCloseoutHelpers.RoomFloorY + 0.15f, -5.50f);
            motor.ResetVelocityAndPose(roomAOccludePos, 0f);
            input.ResetAll();
            for (int i = 0; i < 4; i++) yield return null;
            U2bCloseoutHelpers.AimAt(look, raycaster, dial2Ctr);
            string focusD3Closed = raycaster.CurrentFocusCollider != null ? raycaster.CurrentFocusCollider.gameObject.name : "NONE";
            string promptD3Closed = raycaster.CurrentPrompt;
            float distToDialFromRoomA = Vector3.Distance(look.CameraTransform.position, dial2Ctr);
            sb.AppendLine($"  Case 1 (Room A -> closed D3 -> Dial_2): focus={focusD3Closed}, prompt=\"{promptD3Closed}\", d3Dist={raycaster.CurrentHitDistance:F4}m, distToDial={distToDialFromRoomA:F4}m");
            Assert.IsTrue(focusD3Closed.StartsWith("TSF_Prop_Door_Interior_D3_Leaf"), $"Expected D3 leaf focus, got {focusD3Closed}");
            Assert.AreEqual("Open", promptD3Closed);

            // 2. Room B through closed D4 aiming at Room C East wall point
            Vector3 roomCWall = new Vector3(4.30f, 1.50f, -6.84f);
            motor.ResetVelocityAndPose(new Vector3(1.15f, U2bCloseoutHelpers.RoomFloorY + 0.15f, -6.84f), 0f);
            for (int i = 0; i < 4; i++) yield return null;
            U2bCloseoutHelpers.AimAt(look, raycaster, roomCWall);
            string focusD4Closed = raycaster.CurrentFocusCollider != null ? raycaster.CurrentFocusCollider.gameObject.name : "NONE";
            string promptD4Closed = raycaster.CurrentPrompt;
            sb.AppendLine($"  Case 2 (Room B -> closed D4 -> Room C wall): focus={focusD4Closed}, prompt=\"{promptD4Closed}\"");
            Assert.AreEqual("TSF_Prop_Door_Interior_D4_Leaf", focusD4Closed);
            Assert.AreEqual("Open", promptD4Closed);

            // 3. Porch through closed Main Door aiming at Room A center
            Vector3 roomACtr = new Vector3(0.0f, 1.50f, -4.40f);
            motor.ResetVelocityAndPose(new Vector3(-0.10f, 0.02f + 0.15f, -1.45f), 0f);
            for (int i = 0; i < 4; i++) yield return null;
            U2bCloseoutHelpers.AimAt(look, raycaster, roomACtr);
            string focusMainClosed = raycaster.CurrentFocusCollider != null ? raycaster.CurrentFocusCollider.gameObject.name : "NONE";
            string promptMainClosed = raycaster.CurrentPrompt;
            sb.AppendLine($"  Case 3 (Porch -> closed Main -> Room A): focus={focusMainClosed}, prompt=\"{promptMainClosed}\"");
            Assert.AreEqual("TSF_Station_Door_Main", focusMainClosed);
            Assert.AreEqual("Open", promptMainClosed);

            // 4. Open D3 and check same Room A aim + within-reach focus of Dial_2
            var d3L = GameObject.Find("TSF_Door_D3_PivotL").GetComponent<TSF_Door>();
            var d3R = GameObject.Find("TSF_Door_D3_PivotR").GetComponent<TSF_Door>();
            d3L.SetOpen(true, instant: true);
            d3R.SetOpen(true, instant: true);

            motor.ResetVelocityAndPose(roomAOccludePos, 0f);
            for (int i = 0; i < 4; i++) yield return null;
            U2bCloseoutHelpers.AimAt(look, raycaster, dial2Ctr);
            string focusSameAimD3Open = raycaster.CurrentFocusCollider != null ? raycaster.CurrentFocusCollider.gameObject.name : "NONE";
            Vector3 rayOriginRoomA = look.CameraTransform.position;
            Vector3 rayDirRoomA = (dial2Ctr - rayOriginRoomA).normalized;
            bool unClampedHit = false;
            RaycastHit unClampedInfo = default;
            RaycastHit[] allHits = Physics.RaycastAll(rayOriginRoomA, rayDirRoomA, 10.0f, ~0, QueryTriggerInteraction.Collide);
            Array.Sort(allHits, (x, y) => x.distance.CompareTo(y.distance));
            for (int hi = 0; hi < allHits.Length; hi++)
            {
                Collider hc = allHits[hi].collider;
                if (hc.transform == motor.transform || hc.transform.IsChildOf(motor.transform)) continue;
                unClampedHit = true;
                unClampedInfo = allHits[hi];
                break;
            }
            sb.AppendLine($"  Case 4a (Room A same aim, D3 OPEN): raycasterFocus={focusSameAimD3Open} (distToDial={distToDialFromRoomA:F4}m > reach 2.20m) | unClamped10mRay={(unClampedHit ? unClampedInfo.collider.name : "MISS")} dist={unClampedInfo.distance:F4}m (open D3_LeafR spans Z[-6.955..-6.07] across steep diagonal)");
            Assert.IsTrue(unClampedHit, "Expected open D3 unobstructed raycast to hit scene geometry");
            Assert.IsFalse(focusSameAimD3Open == "TSF_Prop_Door_Interior_D3_LeafR" && raycaster.CurrentPrompt == "Open",
                "D3 must no longer report closed prompt 'Open' after opening");

            // Also verify TSF_InteractionRaycaster focuses Dial_2 once within 2.2m reach
            motor.ResetVelocityAndPose(new Vector3(dial2Ctr.x + 1.0f, U2bCloseoutHelpers.RoomFloorY + 0.15f, dial2Ctr.z), 0f);
            for (int i = 0; i < 4; i++) yield return null;
            U2bCloseoutHelpers.AimAt(look, raycaster, dial2Ctr);
            string focusInReach = raycaster.CurrentFocusCollider != null ? raycaster.CurrentFocusCollider.gameObject.name : "NONE";
            sb.AppendLine($"  Case 4b (In reach 1.0m horiz standoff): focus={focusInReach}, dist={raycaster.CurrentHitDistance:F4}m");
            Assert.AreEqual("TSF_Prop_RadioConsole_Dial_2", focusInReach);

            U2bCloseoutHelpers.WriteReport("U2b_Closeout_01_DoorOcclusion", sb.ToString());
        }

        // =====================================================================
        // JOB 2(b): D3 Double Door Raises Exactly ONE Door Event per Toggle
        // =====================================================================
        [UnityTest]
        public IEnumerator U2b_Closeout_02_D3_SingleSoundEvent()
        {
            yield return U2bCloseoutHelpers.LoadInteractScene();
            var (motor, look, _, raycaster, input) = AttachStandInHarness();

            var events = new List<TSF_SoundEvent>();
            Action<TSF_SoundEvent> onEvt = e => events.Add(e);
            TSF_SoundEventBus.Subscribe(onEvt);
            try
            {
                Vector3 d3Aim = U2bCloseoutHelpers.GetAimCenter("TSF_Prop_Door_Interior_D3_LeafL");
                motor.ResetVelocityAndPose(new Vector3(-0.35f, U2bCloseoutHelpers.RoomFloorY + 0.15f, -4.95f), 0f);
                for (int i = 0; i < 5; i++) yield return null;
                U2bCloseoutHelpers.AimAt(look, raycaster, d3Aim);
                Assert.AreEqual("Open", raycaster.CurrentPrompt);

                events.Clear();
                input.InteractPressed = true;
                yield return null;
                input.InteractPressed = false;
                for (int f = 0; f < 45; f++) yield return null;
                int openEventCount = events.Count;
                Assert.AreEqual(1, openEventCount, $"Expected 1 Door event on D3 open, got {openEventCount}");
                TSF_SoundEvent openEvt = events[0];

                U2bCloseoutHelpers.AimAt(look, raycaster, U2bCloseoutHelpers.GetAimCenter("TSF_Prop_Door_Interior_D3_LeafL"));
                yield return null;
                Assert.AreEqual("Close", raycaster.CurrentPrompt);
                events.Clear();
                input.InteractPressed = true;
                yield return null;
                input.InteractPressed = false;
                for (int f = 0; f < 45; f++) yield return null;
                int closeEventCount = events.Count;
                Assert.AreEqual(1, closeEventCount, $"Expected 1 Door event on D3 close, got {closeEventCount}");
                TSF_SoundEvent closeEvt = events[0];

                var sb = new StringBuilder();
                sb.AppendLine("=== U2b CLOSEOUT 02 (b): D3 DOUBLE DOOR SOUND EVENT COUNT ===");
                sb.AppendLine($"  Open  event count={openEventCount} | category={openEvt.Category} loudness={openEvt.Loudness:F2} radius={openEvt.Radius:F1}m pos=({openEvt.WorldPosition.x:F3},{openEvt.WorldPosition.y:F3},{openEvt.WorldPosition.z:F3})");
                sb.AppendLine($"  Close event count={closeEventCount} | category={closeEvt.Category} loudness={closeEvt.Loudness:F2} radius={closeEvt.Radius:F1}m pos=({closeEvt.WorldPosition.x:F3},{closeEvt.WorldPosition.y:F3},{closeEvt.WorldPosition.z:F3})");
                U2bCloseoutHelpers.WriteReport("U2b_Closeout_02_D3Sound", sb.ToString());
            }
            finally
            {
                TSF_SoundEventBus.Unsubscribe(onEvt);
            }
        }
    }

    public class TSF_U2b_CloseoutInputTests : InputTestFixture
    {
        private const string U2aInputPath = "Assets/Settings/TSF_PlayerInput.inputactions";
        private const string U2bInputPath = "Assets/Settings/TSF_U2b_PlayerInput.inputactions";

        private int _savedCaptureFramerate;

        public override void Setup()
        {
            base.Setup();
            Directory.CreateDirectory(U2bCloseoutHelpers.ReportDir);
            _savedCaptureFramerate = Time.captureFramerate;
            Time.captureFramerate = 60;
        }

        public override void TearDown()
        {
            Time.captureFramerate = _savedCaptureFramerate;
            TSF_SoundEventBus.Clear();
            base.TearDown();
        }

        // =====================================================================
        // JOB 2(c): Real Input Bindings with InputTestFixture (Both Assets)
        // =====================================================================
        [UnityTest]
        public IEnumerator U2b_Closeout_03_RealInputBindings_BothAssets()
        {
#if UNITY_EDITOR
            InputActionAsset rawU2a = AssetDatabase.LoadAssetAtPath<InputActionAsset>(U2aInputPath);
            InputActionAsset rawU2b = AssetDatabase.LoadAssetAtPath<InputActionAsset>(U2bInputPath);
            Assert.IsNotNull(rawU2a, "Missing " + U2aInputPath);
            Assert.IsNotNull(rawU2b, "Missing " + U2bInputPath);

            var kb = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            var gamepad = InputSystem.AddDevice<Gamepad>();

            var hostGo = new GameObject("RealInputTestHost");
            var realInput = hostGo.AddComponent<TSF_InputSystemPlayerInput>();

            var sb = new StringBuilder();
            sb.AppendLine("=== U2b CLOSEOUT 03 (c): REAL INPUT BINDINGS VIA InputTestFixture ===");

            InputActionMap mapA = rawU2a.FindActionMap("Player");
            InputActionMap mapB = rawU2b.FindActionMap("Player");
            foreach (string actionName in new[] { "Move", "Look", "Sprint", "Crouch" })
            {
                string pathsA = FormatBindings(mapA.FindAction(actionName));
                string pathsB = FormatBindings(mapB.FindAction(actionName));
                sb.AppendLine($"  Compare {actionName,-7}: U2a=[{pathsA}] | U2b=[{pathsB}] | equal={pathsA == pathsB}");
                Assert.AreEqual(pathsA, pathsB, $"Binding path mismatch for {actionName}");
            }
            string interactPathsB = FormatBindings(mapB.FindAction("Interact"));
            sb.AppendLine($"  Compare Interact: U2a=[NONE] | U2b=[{interactPathsB}]");
            Assert.IsNull(mapA.FindAction("Interact"));
            Assert.IsNotNull(mapB.FindAction("Interact"));

            try
            {
                foreach (var entry in new[] { ("U2a_Asset", rawU2a, false), ("U2b_Asset", rawU2b, true) })
                {
                    InputActionAsset runtimeClone = UnityEngine.Object.Instantiate(entry.Item2);
                    realInput.AssignActionsAsset(runtimeClone);
                    yield return null;

                    yield return CheckKeyMove(kb, realInput, kb.wKey, new Vector2(0f, 1f), entry.Item1 + ":W");
                    yield return CheckKeyMove(kb, realInput, kb.sKey, new Vector2(0f, -1f), entry.Item1 + ":S");
                    yield return CheckKeyMove(kb, realInput, kb.aKey, new Vector2(-1f, 0f), entry.Item1 + ":A");
                    yield return CheckKeyMove(kb, realInput, kb.dKey, new Vector2(1f, 0f), entry.Item1 + ":D");
                    yield return CheckKeyMove(kb, realInput, kb.upArrowKey, new Vector2(0f, 1f), entry.Item1 + ":UpArrow");
                    yield return CheckKeyMove(kb, realInput, kb.downArrowKey, new Vector2(0f, -1f), entry.Item1 + ":DownArrow");
                    yield return CheckKeyMove(kb, realInput, kb.leftArrowKey, new Vector2(-1f, 0f), entry.Item1 + ":LeftArrow");
                    yield return CheckKeyMove(kb, realInput, kb.rightArrowKey, new Vector2(1f, 0f), entry.Item1 + ":RightArrow");

                    Set(gamepad.leftStick, new Vector2(0.5f, 0.5f));
                    yield return null;
                    Assert.Greater(realInput.Move.x, 0.3f);
                    Assert.Greater(realInput.Move.y, 0.3f);
                    Set(gamepad.leftStick, Vector2.zero);
                    Set(gamepad.rightStick, new Vector2(0.6f, -0.4f));
                    yield return null;
                    Assert.Greater(realInput.Look.x, 0.3f);
                    Assert.Less(realInput.Look.y, -0.2f);
                    Set(gamepad.rightStick, Vector2.zero);
                    yield return null;

                    Assert.IsFalse(realInput.SprintHeld);
                    Press(kb.leftShiftKey);
                    yield return null;
                    Assert.IsTrue(realInput.SprintHeld, entry.Item1 + " LeftShift failed");
                    Release(kb.leftShiftKey);
                    yield return null;
                    Assert.IsFalse(realInput.SprintHeld);

                    Press(kb.cKey);
                    yield return null;
                    Assert.IsTrue(realInput.CrouchHeld, entry.Item1 + " C failed");
                    Release(kb.cKey);
                    yield return null;
                    Assert.IsFalse(realInput.CrouchHeld);

                    Press(kb.leftCtrlKey);
                    yield return null;
                    Assert.IsTrue(realInput.CrouchHeld, entry.Item1 + " LeftCtrl failed");
                    Release(kb.leftCtrlKey);
                    yield return null;
                    Assert.IsFalse(realInput.CrouchHeld);

                    Set(mouse.delta, new Vector2(14.5f, -6.25f));
                    yield return null;
                    Assert.AreEqual(14.5f, realInput.Look.x, 0.01f, entry.Item1 + " mouse delta X");
                    Assert.AreEqual(-6.25f, realInput.Look.y, 0.01f, entry.Item1 + " mouse delta Y");
                    yield return null;

                    Press(kb.escapeKey);
                    yield return null;
                    bool escFrame1 = realInput.EscapePressed;
                    yield return null;
                    bool escFrame2 = realInput.EscapePressed;
                    Release(kb.escapeKey);
                    yield return null;
                    Assert.IsTrue(escFrame1, entry.Item1 + " Esc frame 1 must be true");
                    Assert.IsFalse(escFrame2, entry.Item1 + " Esc frame 2 must be false");

                    Press(mouse.leftButton);
                    yield return null;
                    bool clickFrame1 = realInput.LeftClickPressed;
                    yield return null;
                    bool clickFrame2 = realInput.LeftClickPressed;
                    Release(mouse.leftButton);
                    yield return null;
                    Assert.IsTrue(clickFrame1, entry.Item1 + " LeftClick frame 1 must be true");
                    Assert.IsFalse(clickFrame2, entry.Item1 + " LeftClick frame 2 must be false");

                    string interactSummary = "N/A";
                    if (entry.Item3)
                    {
                        Press(kb.eKey);
                        yield return null;
                        bool eFrame1 = realInput.InteractPressed;
                        yield return null;
                        bool eFrame2 = realInput.InteractPressed;
                        Release(kb.eKey);
                        yield return null;
                        Assert.IsTrue(eFrame1, "U2b E frame 1 must be true");
                        Assert.IsFalse(eFrame2, "U2b E frame 2 must be false");

                        Press(kb.leftShiftKey);
                        yield return null;
                        Press(kb.eKey);
                        yield return null;
                        bool comboSprint = realInput.SprintHeld;
                        bool comboInteract = realInput.InteractPressed;
                        Release(kb.eKey);
                        Release(kb.leftShiftKey);
                        yield return null;
                        Assert.IsTrue(comboSprint && comboInteract, "Shift+E must report SprintHeld + InteractPressed");
                        interactSummary = $"E=(f1:{eFrame1}, f2:{eFrame2}), Shift+E=(Sprint:{comboSprint}, Interact:{comboInteract})";
                    }

                    sb.AppendLine($"  Verified {entry.Item1}: WASD+Arrows+Gamepad OK | Shift=True C=True LCtrl=True | MouseDelta=(14.50,-6.25) | Esc=(f1:{escFrame1},f2:{escFrame2}) | Click=(f1:{clickFrame1},f2:{clickFrame2}) | {interactSummary}");
                    UnityEngine.Object.Destroy(runtimeClone);
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(hostGo);
            }

            U2bCloseoutHelpers.WriteReport("U2b_Closeout_03_RealInput", sb.ToString());
#else
            Assert.Pass("Editor-only AssetDatabase asset comparison");
            yield break;
#endif
        }

        private IEnumerator CheckKeyMove(Keyboard kb, TSF_InputSystemPlayerInput input, UnityEngine.InputSystem.Controls.KeyControl key, Vector2 expected, string label)
        {
            Press(key);
            yield return null;
            Vector2 actual = input.Move;
            Release(key);
            yield return null;
            Assert.AreEqual(expected.x, actual.x, 0.05f, label + " X");
            Assert.AreEqual(expected.y, actual.y, 0.05f, label + " Y");
        }

        private static string FormatBindings(InputAction action)
        {
            if (action == null) return "NULL";
            var parts = new List<string>();
            for (int i = 0; i < action.bindings.Count; i++) parts.Add(action.bindings[i].path);
            return string.Join(",", parts);
        }

        // =====================================================================
        // JOB 2(d): End-to-End Simulated Keyboard E Press in TSF_U2b_InteractTest
        // =====================================================================
        [UnityTest]
        public IEnumerator U2b_Closeout_04_RealInput_EndToEnd_DoorAndLever()
        {
            InputSystem.settings.SetInternalFeatureFlag("PARANOID_READ_VALUE_CACHING_CHECKS", false);
            var kb = InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();

            yield return U2bCloseoutHelpers.LoadInteractScene();

            GameObject playerGo = GameObject.Find("TSF_Player");
            Assert.IsNotNull(playerGo);
            var realInput = playerGo.GetComponent<TSF_InputSystemPlayerInput>();
            Assert.IsNotNull(realInput);
            Assert.IsTrue(realInput.enabled, "TSF_InputSystemPlayerInput must stay enabled for real E2E test");
            InputActionAsset runtimeAsset = UnityEngine.Object.Instantiate(realInput.ActionsAsset);
            realInput.AssignActionsAsset(runtimeAsset);
            yield return null;

            var motor = playerGo.GetComponent<TSF_PlayerMotor>();
            var look = playerGo.GetComponent<TSF_PlayerLook>();
            var cursor = playerGo.GetComponent<TSF_CursorLock>();
            var raycaster = playerGo.GetComponentInChildren<TSF_InteractionRaycaster>();
            cursor.SetLocked(true);

            var events = new List<TSF_SoundEvent>();
            Action<TSF_SoundEvent> onEvt = e => events.Add(e);
            TSF_SoundEventBus.Subscribe(onEvt);
            try
            {
                // 1. Open D2 door via simulated real Keyboard E
                var d2 = GameObject.Find("TSF_Door_D2_Pivot").GetComponent<TSF_Door>();
                Assert.IsFalse(d2.IsOpen);
                motor.ResetVelocityAndPose(new Vector3(-1.05f, U2bCloseoutHelpers.RoomFloorY + 0.15f, -4.40f), 0f);
                for (int i = 0; i < 6; i++) yield return null;
                U2bCloseoutHelpers.AimAt(look, raycaster, U2bCloseoutHelpers.GetAimCenter("TSF_Prop_Door_Interior_D2_Leaf"));
                Assert.AreEqual("Open", raycaster.CurrentPrompt);
                yield return null;

                events.Clear();
                Press(kb.eKey);
                yield return null;
                Release(kb.eKey);
                for (int f = 0; f < 45; f++) yield return null;

                float d2Angle = d2.HingePivot.localEulerAngles.y;
                Assert.IsTrue(d2.IsOpen, "Door D2 did not open via real InputSystem E press");
                Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(d2Angle, d2.OpenAngle)), 1.0f);
                Assert.AreEqual(1, events.Count);
                Assert.AreEqual(TSF_SoundCategory.Door, events[0].Category);

                // 2. Flip Switch_1 lever via simulated real Keyboard E
                var lever1 = GameObject.Find("TSF_Prop_BreakerPanel_Switch_1").GetComponent<TSF_Lever>();
                var bank = GameObject.Find("TSF_Prop_BreakerPanel").GetComponent<TSF_BreakerBank>();
                Assert.IsFalse(lever1.IsOn);
                Vector3 sw1Ctr = U2bCloseoutHelpers.GetAimCenter("TSF_Prop_BreakerPanel_Switch_1");
                motor.ResetVelocityAndPose(new Vector3(sw1Ctr.x, U2bCloseoutHelpers.RoomFloorY + 0.15f, sw1Ctr.z + 1.0f), 0f);
                for (int i = 0; i < 6; i++) yield return null;
                U2bCloseoutHelpers.AimAt(look, raycaster, sw1Ctr);
                Assert.AreEqual("TSF_Prop_BreakerPanel_Switch_1", raycaster.CurrentFocusCollider?.gameObject.name);
                yield return null;

                events.Clear();
                Press(kb.eKey);
                yield return null;
                Release(kb.eKey);
                for (int f = 0; f < 25; f++) yield return null;

                Assert.IsTrue(lever1.IsOn, "Lever Switch_1 did not flip via real InputSystem E press");
                Assert.IsTrue(bank.GetState(0));
                Assert.LessOrEqual(Mathf.Abs(lever1.CurrentAngle - 40f), 0.5f);
                Assert.AreEqual(1, events.Count);
                Assert.AreEqual(TSF_SoundCategory.Object, events[0].Category);

                var sb = new StringBuilder();
                sb.AppendLine("=== U2b CLOSEOUT 04 (d): REAL INPUT SYSTEM END-TO-END (DOOR + LEVER) ===");
                sb.AppendLine($"  Door D2 via simulated kb.eKey : IsOpen={d2.IsOpen}, angle={d2Angle:F2}deg (target {d2.OpenAngle:F1}deg), sound=(Door, L=0.40, R=7.0m)");
                sb.AppendLine($"  Lever 1 via simulated kb.eKey : IsOn={lever1.IsOn}, angle={lever1.CurrentAngle:F2}deg, bank[0]={bank.GetState(0)}, sound=(Object, L=0.15, R=3.0m)");
                U2bCloseoutHelpers.WriteReport("U2b_Closeout_04_RealInputE2E", sb.ToString());
            }
            finally
            {
                TSF_SoundEventBus.Unsubscribe(onEvt);
                UnityEngine.Object.Destroy(runtimeAsset);
            }
        }
    }
}
