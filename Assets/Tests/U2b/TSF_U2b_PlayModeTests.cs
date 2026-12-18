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
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U2b.PlayMode
{
    public class TSF_U2b_PlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/TSF_U2b_InteractTest.unity";
        private const string ReportDir = "/tmp/tsf_u2b_reports";
        private const float RoomFloorY = 0.49f;

        private int _savedCaptureFramerate;

        [OneTimeSetUp]
        public void InitSuite()
        {
            Directory.CreateDirectory(ReportDir);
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

        private static IEnumerator LoadInteractScene()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene("TSF_U2b_InteractTest", LoadSceneMode.Single);
#endif
            yield return null;
            yield return null;
        }

        private static PlayerHarness AttachPlayerHarness()
        {
            var go = GameObject.Find("TSF_Player");
            Assert.IsNotNull(go, "TSF_Player missing in U2b scene");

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

        private static void WriteReport(string name, string content)
        {
            File.WriteAllText(Path.Combine(ReportDir, name + ".txt"), content, Encoding.UTF8);
            Debug.Log(content);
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
            {
                return col.transform.TransformPoint(mf.sharedMesh.bounds.center);
            }
            return col.bounds.center;
        }

        private static IEnumerator PressInteractOnce(PlayerHarness h)
        {
            h.Input.InteractPressed = true;
            yield return null;
            h.Input.InteractPressed = false;
        }

        private static IEnumerator DriveMotorTo(PlayerHarness h, Vector3 targetXZ, float tolXZ, int maxFrames)
        {
            for (int f = 0; f < maxFrames; f++)
            {
                Vector3 pos = h.Motor.transform.position;
                Vector2 delta = new Vector2(targetXZ.x - pos.x, targetXZ.z - pos.z);
                if (delta.magnitude <= tolXZ)
                {
                    h.Input.Move = Vector2.zero;
                    yield return null;
                    yield break;
                }
                float yaw = Mathf.Atan2(delta.x, delta.y) * Mathf.Rad2Deg;
                h.Look.SetOrientation(yaw, 0f);
                h.Input.Move = Vector2.up;
                h.Input.SprintHeld = false;
                h.Input.CrouchHeld = false;
                yield return null;
            }
            h.Input.Move = Vector2.zero;
        }

        private static string VecStr(Vector3 v) => $"({v.x:F4}, {v.y:F4}, {v.z:F4})";

        // =====================================================================
        // (a) Raycaster: Focus 18 targets from ~1.0m, wall occlusion, >2.2m cutoff, cursor released gate
        // =====================================================================
        [UnityTest]
        public IEnumerator U2b_Test01_Raycaster_Focus_Reach_Blocking_And_CursorGate()
        {
            yield return LoadInteractScene();
            PlayerHarness h = AttachPlayerHarness();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2b TEST01 (a): RAYCASTER FOCUS (19 TARGETS), WALL BLOCKING, >2.2m CUTOFF & CURSOR GATE ===");

            var targets = new List<(string name, Vector3 standOffsetDir, float standDistXZ)>
            {
                ("TSF_Prop_BreakerPanel_Switch_1", Vector3.forward, 1.0f),
                ("TSF_Prop_BreakerPanel_Switch_2", Vector3.forward, 1.0f),
                ("TSF_Prop_BreakerPanel_Switch_3", Vector3.forward, 1.0f),
                ("TSF_Prop_BreakerPanel_Switch_4", Vector3.forward, 1.0f),
                ("TSF_Prop_BreakerPanel_Switch_5", Vector3.forward, 1.0f),
                ("TSF_Prop_BreakerPanel_Switch_6", Vector3.forward, 1.0f),
                ("TSF_Prop_FuseBox", Vector3.forward, 1.0f),
                ("TSF_Prop_PowerNote", Vector3.forward, 1.0f),
                ("TSF_Prop_RadioConsole_Dial_1", Vector3.right, 1.0f),
                ("TSF_Prop_RadioConsole_Dial_2", Vector3.right, 1.0f),
                ("TSF_Prop_RadioConsole_Dial_3", Vector3.right, 1.0f),
                ("TSF_Prop_RadioConsole_Button_1", Vector3.right, 1.0f),
                ("TSF_Prop_RadioConsole_Button_2", Vector3.right, 1.0f),
                ("TSF_Prop_RadioConsole_Button_3", Vector3.right, 1.0f),
                ("TSF_Prop_RadioConsole_Button_4", Vector3.right, 1.0f),
                ("TSF_Prop_RadioConsole_Button_5", Vector3.right, 1.0f),
                ("TSF_Prop_RadioConsole_Button_6", Vector3.right, 1.0f),
                ("TSF_Prop_RadioConsole_PowerSwitch", Vector3.right, 1.0f),
                ("TSF_Prop_ClueNote", Vector3.right, 1.0f),
            };

            Assert.AreEqual(19, targets.Count); // 6 levers + 3 dials + 6 buttons + power switch + fuse box + 2 notes
            foreach (var t in targets)
            {
                Vector3 center = GetAimCenter(t.name);
                Vector3 footPos = new Vector3(center.x, RoomFloorY, center.z) + t.standOffsetDir * t.standDistXZ;
                yield return PositionAndAimAt(h, footPos, center);

                Assert.IsNotNull(h.Raycaster.CurrentFocus, $"Raycaster missed {t.name}");
                Assert.IsNotNull(h.Raycaster.CurrentFocusCollider);
                string hitName = h.Raycaster.CurrentFocusCollider.gameObject.name;
                float hitDist = h.Raycaster.CurrentHitDistance;
                sb.AppendLine($"  [1.0m Standoff] target={t.name,-34} | hit={hitName,-34} | dist={hitDist:F4}m | prompt=\"{h.Raycaster.CurrentPrompt}\"");
                Assert.AreEqual(t.name, hitName, $"Focused wrong target for {t.name}");
                Assert.LessOrEqual(hitDist, 2.20f);
                Assert.Greater(hitDist, 0.30f);
            }

            // Wall blocking check: stand in Room B south of P3 partition wall (-4.155, -6.70), look through P3 toward Breaker Switch 1 (-5.84)
            Vector3 sw1Center = GetAimCenter("TSF_Prop_BreakerPanel_Switch_1");
            Vector3 blockedFoot = new Vector3(sw1Center.x, RoomFloorY, sw1Center.z - 0.90f);
            yield return PositionAndAimAt(h, blockedFoot, sw1Center);
            sb.AppendLine($"  [Wall Block Check] foot={VecStr(blockedFoot)} aiming through P3 at Switch_1 -> focus={(h.Raycaster.CurrentFocus == null ? "NONE" : h.Raycaster.CurrentFocusCollider.name)}");
            Assert.IsNull(h.Raycaster.CurrentFocus, "Solid P3 partition wall should block ray to Switch_1");

            // Beyond 2.2m reach cutoff: stand 2.35m from ClueNote in clear Room B space
            Vector3 clueCenter = GetAimCenter("TSF_Prop_ClueNote");
            Vector3 farFoot = new Vector3(clueCenter.x + 2.35f, RoomFloorY, clueCenter.z);
            yield return PositionAndAimAt(h, farFoot, clueCenter);
            sb.AppendLine($"  [Beyond 2.2m Reach] horizDist=2.35m from ClueNote -> focus={(h.Raycaster.CurrentFocus == null ? "NONE" : h.Raycaster.CurrentFocusCollider.name)}");
            Assert.IsNull(h.Raycaster.CurrentFocus, "Target > 2.2m away must not focus");

            // Cursor released gate: aim at Lever 1 inside reach, unlock cursor, press E -> must NOT flip or emit sound
            Vector3 sw1Stand = new Vector3(sw1Center.x, RoomFloorY, sw1Center.z + 1.0f);
            yield return PositionAndAimAt(h, sw1Stand, sw1Center);
            var lever1 = GameObject.Find("TSF_Prop_BreakerPanel_Switch_1").GetComponent<TSF_Lever>();
            Assert.IsNotNull(lever1);
            bool initialLeverState = lever1.IsOn;

            var events = new List<TSF_SoundEvent>();
            Action<TSF_SoundEvent> onEvt = e => events.Add(e);
            TSF_SoundEventBus.Subscribe(onEvt);
            try
            {
                h.Cursor.SetLocked(false);
                yield return PressInteractOnce(h);
                sb.AppendLine($"  [Cursor Released Gate] focus={h.Raycaster.CurrentFocusCollider?.name}, IsLocked={h.Cursor.IsLocked}, leverChanged={lever1.IsOn != initialLeverState}, soundEvents={events.Count}");
                Assert.IsFalse(h.Cursor.IsLocked);
                Assert.AreEqual(initialLeverState, lever1.IsOn, "Lever must not flip while cursor is unlocked");
                Assert.AreEqual(0, events.Count, "No sound event should fire while cursor is unlocked");
            }
            finally
            {
                TSF_SoundEventBus.Unsubscribe(onEvt);
            }

            WriteReport("U2b_Test01_Raycaster", sb.ToString());
        }

        // =====================================================================
        // (b) Doors: E toggles Main & D1..D4 (within 1 deg), D5 stays locked + rattle, sounds & prompts
        // =====================================================================
        [UnityTest]
        public IEnumerator U2b_Test02_Doors_Toggle_LockedRattle_Angles_Sounds_Prompts()
        {
            yield return LoadInteractScene();
            PlayerHarness h = AttachPlayerHarness();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2b TEST02 (b): DOORS TOGGLE, LOCKED RATTLE, ANGLES, SOUNDS & PROMPTS ===");

            var events = new List<TSF_SoundEvent>();
            Action<TSF_SoundEvent> onEvt = e => events.Add(e);
            TSF_SoundEventBus.Subscribe(onEvt);
            try
            {
                var specs = new (string pivot, string leaf, Vector3 standPos, bool expectLocked)[]
                {
                    ("TSF_Door_Main_Pivot", "TSF_Station_Door_Main", new Vector3(-0.15f, 0.02f, -1.45f), false),
                    ("TSF_Door_D1_Pivot", "TSF_Prop_Door_Interior_D1_Leaf", new Vector3(1.00f, RoomFloorY, -4.40f), false),
                    ("TSF_Door_D2_Pivot", "TSF_Prop_Door_Interior_D2_Leaf", new Vector3(-1.05f, RoomFloorY, -4.40f), false),
                    ("TSF_Door_D3_PivotL", "TSF_Prop_Door_Interior_D3_LeafL", new Vector3(-0.35f, RoomFloorY, -4.95f), false),
                    ("TSF_Door_D4_Pivot", "TSF_Prop_Door_Interior_D4_Leaf", new Vector3(3.15f, RoomFloorY, -6.84f), false),
                    ("TSF_Door_D5_Pivot", "TSF_Prop_Door_Interior_D5_Leaf", new Vector3(1.00f, RoomFloorY, -8.80f), true),
                };

                foreach (var s in specs)
                {
                    var door = GameObject.Find(s.pivot).GetComponent<TSF_Door>();
                    var doorInt = GameObject.Find(s.pivot).GetComponent<TSF_DoorInteractable>();
                    Vector3 aimPt = GetAimCenter(s.leaf);
                    yield return PositionAndAimAt(h, s.standPos, aimPt);

                    Assert.IsNotNull(h.Raycaster.CurrentFocus, $"Door {s.pivot} not focused");
                    string prompt0 = h.Raycaster.CurrentPrompt;
                    Assert.AreEqual(s.expectLocked ? "Locked" : "Open", prompt0);

                    events.Clear();
                    yield return PressInteractOnce(h);
                    for (int f = 0; f < 45; f++) yield return null;

                    float angleAfter1 = door.HingePivot.localEulerAngles.y;
                    AimAtTarget(h, GetAimCenter(s.leaf));
                    yield return null;
                    string prompt1 = h.Raycaster.CurrentPrompt;
                    Assert.AreEqual(1, events.Count, $"{s.pivot} first E must raise 1 event");
                    Assert.AreEqual(TSF_SoundCategory.Door, events[0].Category);

                    if (s.expectLocked)
                    {
                        Assert.IsFalse(door.IsOpen, "Locked door D5 must remain closed");
                        Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(angleAfter1, door.ClosedAngle)), 0.1f);
                        Assert.AreEqual("Locked", prompt1);
                        Assert.AreEqual(0.3f, events[0].Loudness, 0.001f);
                        Assert.AreEqual(5.0f, events[0].Radius, 0.001f);
                        sb.AppendLine($"  {s.pivot,-20}: LOCKED rattle | angle={angleAfter1:F2}deg | prompt={prompt0}->{prompt1} | sound=({events[0].Category}, L={events[0].Loudness:F2}, R={events[0].Radius:F1}m)");
                    }
                    else
                    {
                        float openErr = Mathf.Abs(Mathf.DeltaAngle(angleAfter1, door.OpenAngle));
                        Assert.IsTrue(door.IsOpen, $"{s.pivot} did not open");
                        Assert.LessOrEqual(openErr, 1.0f, $"{s.pivot} open angle error={openErr:F2}");
                        Assert.AreEqual("Close", prompt1);
                        Assert.AreEqual(0.4f, events[0].Loudness, 0.001f);
                        Assert.AreEqual(7.0f, events[0].Radius, 0.001f);

                        if (s.pivot == "TSF_Door_D3_PivotL")
                        {
                            var d3r = GameObject.Find("TSF_Door_D3_PivotR").GetComponent<TSF_Door>();
                            Assert.IsTrue(d3r.IsOpen, "Linked D3 right leaf must also open");
                            Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(d3r.HingePivot.localEulerAngles.y, d3r.OpenAngle)), 1.0f);
                        }

                        // Toggle back closed (keep aiming at leaf center)
                        AimAtTarget(h, GetAimCenter(s.leaf));
                        events.Clear();
                        yield return PressInteractOnce(h);
                        for (int f = 0; f < 45; f++) yield return null;

                        float angleAfter2 = door.HingePivot.localEulerAngles.y;
                        AimAtTarget(h, GetAimCenter(s.leaf));
                        yield return null;
                        float closeErr = Mathf.Abs(Mathf.DeltaAngle(angleAfter2, door.ClosedAngle));
                        Assert.IsFalse(door.IsOpen, $"{s.pivot} did not close");
                        Assert.LessOrEqual(closeErr, 1.0f, $"{s.pivot} close angle error={closeErr:F2}");
                        Assert.AreEqual("Open", h.Raycaster.CurrentPrompt);
                        Assert.AreEqual(1, events.Count, $"{s.pivot} close must raise 1 event");
                        Assert.AreEqual(TSF_SoundCategory.Door, events[0].Category);
                        Assert.AreEqual(0.4f, events[0].Loudness, 0.001f);
                        Assert.AreEqual(7.0f, events[0].Radius, 0.001f);

                        sb.AppendLine($"  {s.pivot,-20}: OPEN {angleAfter1:F2}deg (target {door.OpenAngle:F1}deg, err={openErr:F3}deg) -> CLOSE {angleAfter2:F2}deg (err={closeErr:F3}deg) | prompts={prompt0}->{prompt1}->Open | sound=({events[0].Category}, L=0.40, R=7.0m)");
                    }
                }
            }
            finally
            {
                TSF_SoundEventBus.Unsubscribe(onEvt);
            }

            WriteReport("U2b_Test02_Doors", sb.ToString());
        }

        // =====================================================================
        // (c) Levers: 6 flips to +40 & back to -40, BreakerBank bool[6], pivot <= 1mm, sounds, reach
        // =====================================================================
        [UnityTest]
        public IEnumerator U2b_Test03_Levers_BreakerBank_Angles_Pivots_Reach()
        {
            yield return LoadInteractScene();
            PlayerHarness h = AttachPlayerHarness();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2b TEST03 (c): 6 BREAKER LEVERS (+40/-40 DEG), BREAKER BANK & REACH GATE ===");

            var bank = GameObject.Find("TSF_Prop_BreakerPanel").GetComponent<TSF_BreakerBank>();
            Assert.IsNotNull(bank);
            int bankChangedCount = 0;
            bank.OnStateChanged += _ => bankChangedCount++;

            var events = new List<TSF_SoundEvent>();
            Action<TSF_SoundEvent> onEvt = e => events.Add(e);
            TSF_SoundEventBus.Subscribe(onEvt);
            try
            {
                for (int i = 1; i <= 6; i++)
                {
                    string sName = $"TSF_Prop_BreakerPanel_Switch_{i}";
                    var lever = GameObject.Find(sName).GetComponent<TSF_Lever>();
                    Assert.IsNotNull(lever);
                    Assert.IsFalse(lever.IsOn);

                    Vector3 pivot0 = lever.transform.position;
                    Vector3 aimPt = GetAimCenter(sName);
                    Vector3 standPos = new Vector3(aimPt.x, RoomFloorY, aimPt.z + 1.0f);
                    yield return PositionAndAimAt(h, standPos, aimPt);
                    Assert.AreEqual(sName, h.Raycaster.CurrentFocusCollider?.gameObject.name);

                    // Flip ON (+40 deg)
                    events.Clear();
                    yield return PressInteractOnce(h);
                    for (int f = 0; f < 22; f++) yield return null;

                    float shiftOnMm = Vector3.Distance(pivot0, lever.transform.position) * 1000f;
                    Assert.IsTrue(lever.IsOn, $"{sName} failed to flip ON");
                    Assert.IsTrue(bank.GetState(i - 1), $"BreakerBank[{i - 1}] mismatch");
                    Assert.LessOrEqual(Mathf.Abs(lever.CurrentAngle - 40f), 0.5f);
                    Assert.LessOrEqual(shiftOnMm, 1.0f);
                    Assert.AreEqual(1, events.Count);
                    Assert.AreEqual(TSF_SoundCategory.Object, events[0].Category);
                    Assert.AreEqual(0.15f, events[0].Loudness, 0.001f);
                    Assert.AreEqual(3.0f, events[0].Radius, 0.001f);

                    // Flip OFF (-40 deg)
                    AimAtTarget(h, GetAimCenter(sName));
                    events.Clear();
                    yield return PressInteractOnce(h);
                    for (int f = 0; f < 22; f++) yield return null;

                    float shiftOffMm = Vector3.Distance(pivot0, lever.transform.position) * 1000f;
                    Assert.IsFalse(lever.IsOn, $"{sName} failed to flip OFF");
                    Assert.IsFalse(bank.GetState(i - 1), $"BreakerBank[{i - 1}] OFF mismatch");
                    Assert.LessOrEqual(Mathf.Abs(lever.CurrentAngle - (-40f)), 0.5f);
                    Assert.LessOrEqual(shiftOffMm, 1.0f);
                    Assert.AreEqual(1, events.Count);
                    Assert.AreEqual(TSF_SoundCategory.Object, events[0].Category);
                    Assert.AreEqual(0.15f, events[0].Loudness, 0.001f);
                    Assert.AreEqual(3.0f, events[0].Radius, 0.001f);

                    sb.AppendLine($"  Switch_{i}: ON=+{lever.OnAngle:F1}deg (pivotShift={shiftOnMm:F4}mm) -> OFF={lever.OffAngle:F1}deg (pivotShift={shiftOffMm:F4}mm) | bank[{i - 1}]={bank.GetState(i - 1)} | events=1/flip (Object, 0.15, 3.0m)");
                }

                // Multi-lever pattern check in BreakerBank bool[6]
                foreach (int idx in new[] { 1, 3, 6 })
                {
                    Vector3 aim = GetAimCenter($"TSF_Prop_BreakerPanel_Switch_{idx}");
                    yield return PositionAndAimAt(h, new Vector3(aim.x, RoomFloorY, aim.z + 1.0f), aim);
                    yield return PressInteractOnce(h);
                }
                bool[] snap = bank.GetStatesSnapshot();
                CollectionAssert.AreEqual(new[] { true, false, true, false, false, true }, snap);
                Assert.GreaterOrEqual(bankChangedCount, 15);
                sb.AppendLine($"  BreakerBank pattern check: [{string.Join(",", snap)}] | OnStateChanged invocations={bankChangedCount}");

                // Out-of-reach (>2.2m) lever flip attempt on Switch_2 (still false)
                Vector3 sw2Aim = GetAimCenter("TSF_Prop_BreakerPanel_Switch_2");
                var sw2 = GameObject.Find("TSF_Prop_BreakerPanel_Switch_2").GetComponent<TSF_Lever>();
                yield return PositionAndAimAt(h, new Vector3(sw2Aim.x, RoomFloorY, sw2Aim.z + 2.40f), sw2Aim);
                events.Clear();
                yield return PressInteractOnce(h);
                Assert.IsNull(h.Raycaster.CurrentFocus);
                Assert.IsFalse(sw2.IsOn, "Out-of-reach lever must not flip");
                Assert.AreEqual(0, events.Count);
                sb.AppendLine("  Out-of-reach (2.40m > 2.2m) Switch_2 flip: blocked (focus=null, state=false, events=0)");
            }
            finally
            {
                TSF_SoundEventBus.Unsubscribe(onEvt);
            }

            WriteReport("U2b_Test03_Levers", sb.ToString());
        }

        // =====================================================================
        // (d) Console: Dial 10 deg + Shift+E reverse + 35<->0 wrap + <=1mm center shift; Buttons 0.1s; PowerSwitch
        // =====================================================================
        [UnityTest]
        public IEnumerator U2b_Test04_Console_Dials_Buttons_PowerSwitch()
        {
            yield return LoadInteractScene();
            PlayerHarness h = AttachPlayerHarness();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2b TEST04 (d): CONSOLE DIALS (10 DEG, SHIFT+E, WRAP), BUTTONS (0.1s) & POWER SWITCH ===");

            var events = new List<TSF_SoundEvent>();
            Action<TSF_SoundEvent> onEvt = e => events.Add(e);
            TSF_SoundEventBus.Subscribe(onEvt);
            try
            {
                // 1. Dial 1: step forward, Shift+E reverse across 0 -> 35, forward wrap 35 -> 0
                GameObject dial1Go = GameObject.Find("TSF_Prop_RadioConsole_Dial_1");
                var dial1 = dial1Go.GetComponent<TSF_Dial>();
                var d1Mr = dial1Go.GetComponent<MeshRenderer>();
                Vector3 d1Center0 = d1Mr.bounds.center;
                Vector3 d1Aim = GetAimCenter("TSF_Prop_RadioConsole_Dial_1");
                yield return PositionAndAimAt(h, new Vector3(d1Aim.x + 1.0f, RoomFloorY, d1Aim.z), d1Aim);
                Assert.AreEqual("TSF_Prop_RadioConsole_Dial_1", h.Raycaster.CurrentFocusCollider?.gameObject.name);

                events.Clear();
                yield return PressInteractOnce(h); // 0 -> 1
                for (int f = 0; f < 10; f++) yield return null;
                Assert.AreEqual(1, dial1.Value);
                Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(dial1.CurrentAngle, 10f)), 0.5f);
                Assert.AreEqual(1, events.Count);
                Assert.AreEqual(TSF_SoundCategory.Object, events[0].Category);
                Assert.AreEqual(0.2f, events[0].Loudness, 0.001f);
                Assert.AreEqual(3.0f, events[0].Radius, 0.001f);

                // Shift+E twice: 1 -> 0 -> 35
                h.Input.SprintHeld = true;
                yield return PressInteractOnce(h);
                for (int f = 0; f < 10; f++) yield return null;
                Assert.AreEqual(0, dial1.Value);

                yield return PressInteractOnce(h);
                for (int f = 0; f < 10; f++) yield return null;
                h.Input.SprintHeld = false;
                Assert.AreEqual(35, dial1.Value);
                Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(dial1.CurrentAngle, 350f)), 0.5f);

                // Wrap 35 -> 0 forward without modifier
                events.Clear();
                yield return PressInteractOnce(h);
                for (int f = 0; f < 10; f++) yield return null;
                float d1ShiftMm = Vector3.Distance(d1Center0, d1Mr.bounds.center) * 1000f;
                Assert.AreEqual(0, dial1.Value);
                Assert.LessOrEqual(Mathf.Abs(Mathf.DeltaAngle(dial1.CurrentAngle, 0f)), 0.5f);
                Assert.LessOrEqual(d1ShiftMm, 1.0f, $"Dial_1 mesh center shifted {d1ShiftMm:F3}mm");
                Assert.AreEqual(1, events.Count);

                // Also verify Dial_2 and Dial_3
                foreach (string dName in new[] { "TSF_Prop_RadioConsole_Dial_2", "TSF_Prop_RadioConsole_Dial_3" })
                {
                    var d = GameObject.Find(dName).GetComponent<TSF_Dial>();
                    Vector3 mr0 = d.GetComponent<MeshRenderer>().bounds.center;
                    Vector3 aim = GetAimCenter(dName);
                    yield return PositionAndAimAt(h, new Vector3(aim.x + 1.0f, RoomFloorY, aim.z), aim);
                    events.Clear();
                    yield return PressInteractOnce(h);
                    for (int f = 0; f < 10; f++) yield return null;
                    float shift = Vector3.Distance(mr0, d.GetComponent<MeshRenderer>().bounds.center) * 1000f;
                    Assert.AreEqual(1, d.Value);
                    Assert.LessOrEqual(shift, 1.0f);
                    Assert.AreEqual(1, events.Count);
                    Assert.AreEqual(0.2f, events[0].Loudness, 0.001f);
                    Assert.AreEqual(3.0f, events[0].Radius, 0.001f);
                    sb.AppendLine($"  {dName}: stepped 0->1 (10deg) centerShift={shift:F4}mm sound=(Object, 0.20, 3.0m)");
                }
                sb.AppendLine($"  TSF_Prop_RadioConsole_Dial_1: 0->1 (10deg) -> Shift+E -> 0 -> 35 (350deg) -> E -> 0 wrap | centerShift={d1ShiftMm:F4}mm");

                // 2. Buttons 1..6: single Pressed event, depresses and returns within ~0.12s
                for (int b = 1; b <= 6; b++)
                {
                    string bName = $"TSF_Prop_RadioConsole_Button_{b}";
                    var btn = GameObject.Find(bName).GetComponent<TSF_PushButton>();
                    Vector3 restLocal = btn.transform.localPosition;
                    int pressedCount = 0;
                    btn.Pressed += () => pressedCount++;

                    Vector3 aim = GetAimCenter(bName);
                    yield return PositionAndAimAt(h, new Vector3(aim.x + 1.0f, RoomFloorY, aim.z), aim);
                    events.Clear();
                    yield return PressInteractOnce(h);

                    Assert.AreEqual(1, pressedCount, $"{bName} Pressed must fire once");
                    Assert.IsTrue(btn.IsDepressing, $"{bName} should be depressing right after press");
                    yield return null;
                    yield return null;
                    float midShiftMm = Vector3.Distance(restLocal, btn.transform.localPosition) * 1000f;
                    Assert.Greater(midShiftMm, 1.0f, $"{bName} did not displace physically during depress");

                    for (int f = 0; f < 10; f++) yield return null;
                    float endShiftMm = Vector3.Distance(restLocal, btn.transform.localPosition) * 1000f;
                    Assert.IsFalse(btn.IsDepressing);
                    Assert.LessOrEqual(endShiftMm, 0.1f, $"{bName} failed to return to rest pos");
                    Assert.AreEqual(1, events.Count);
                    Assert.AreEqual(TSF_SoundCategory.Object, events[0].Category);
                    Assert.AreEqual(0.25f, events[0].Loudness, 0.001f);
                    Assert.AreEqual(4.0f, events[0].Radius, 0.001f);
                    sb.AppendLine($"  {bName}: Pressed=1 midDisp={midShiftMm:F2}mm endReturnErr={endShiftMm:F4}mm sound=(Object, 0.25, 4.0m)");
                }

                // 3. PowerSwitch
                var psw = GameObject.Find("TSF_Prop_RadioConsole_PowerSwitch").GetComponent<TSF_ToggleSwitch>();
                Vector3 pswPivot0 = psw.transform.position;
                Vector3 pswAim = GetAimCenter("TSF_Prop_RadioConsole_PowerSwitch");
                yield return PositionAndAimAt(h, new Vector3(pswAim.x + 1.0f, RoomFloorY, pswAim.z), pswAim);

                Assert.IsFalse(psw.IsOn);
                events.Clear();
                yield return PressInteractOnce(h);
                for (int f = 0; f < 15; f++) yield return null;
                float pswShiftMm = Vector3.Distance(pswPivot0, psw.transform.position) * 1000f;
                Assert.IsTrue(psw.IsOn);
                Assert.LessOrEqual(pswShiftMm, 1.0f);
                Assert.AreEqual(1, events.Count);
                Assert.AreEqual(TSF_SoundCategory.Object, events[0].Category);
                Assert.AreEqual(0.3f, events[0].Loudness, 0.001f);
                Assert.AreEqual(5.0f, events[0].Radius, 0.001f);

                events.Clear();
                yield return PressInteractOnce(h);
                for (int f = 0; f < 15; f++) yield return null;
                Assert.IsFalse(psw.IsOn);
                Assert.AreEqual(1, events.Count);
                sb.AppendLine($"  TSF_Prop_RadioConsole_PowerSwitch: toggled Off->On->Off | pivotShift={pswShiftMm:F4}mm | sound=(Object, 0.30, 5.0m)");
            }
            finally
            {
                TSF_SoundEventBus.Unsubscribe(onEvt);
            }

            WriteReport("U2b_Test04_Console", sb.ToString());
        }

        // =====================================================================
        // (e) Notes: E opens overlay, E or Esc closes it, movement not blocked, zero sound
        // =====================================================================
        [UnityTest]
        public IEnumerator U2b_Test05_Notes_Open_Dismiss_E_Or_Esc_NonBlocking()
        {
            yield return LoadInteractScene();
            PlayerHarness h = AttachPlayerHarness();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2b TEST05 (e): NOTES OPEN, DISMISS (E / ESC), NON-BLOCKING MOVEMENT & ZERO SOUND ===");

            var events = new List<TSF_SoundEvent>();
            Action<TSF_SoundEvent> onEvt = e => events.Add(e);
            TSF_SoundEventBus.Subscribe(onEvt);
            try
            {
                var clueNote = GameObject.Find("TSF_Prop_ClueNote").GetComponent<TSF_ReadableNote>();
                Vector3 clueAim = GetAimCenter("TSF_Prop_ClueNote");
                yield return PositionAndAimAt(h, new Vector3(clueAim.x + 1.0f, RoomFloorY, clueAim.z), clueAim);

                // Open with E
                yield return PressInteractOnce(h);
                Assert.IsTrue(clueNote.IsOpen, "ClueNote did not open on E");
                Assert.AreEqual(clueNote, TSF_ReadableNote.ActiveNote);
                Assert.AreEqual(0, events.Count, "Note open must emit 0 sound events");

                // Confirm movement is NOT blocked while note overlay is open
                Vector3 moveStart = h.Motor.transform.position;
                h.Input.Move = Vector2.up;
                for (int f = 0; f < 20; f++) yield return null;
                h.Input.Move = Vector2.zero;
                float movedDist = Vector3.Distance(moveStart, h.Motor.transform.position);
                Assert.Greater(movedDist, 0.25f, "Player movement was blocked while note overlay open");

                // Dismiss with E (even if turned or moved!)
                yield return PressInteractOnce(h);
                Assert.IsFalse(clueNote.IsOpen, "E must close open note overlay");
                Assert.IsNull(TSF_ReadableNote.ActiveNote);

                // Re-open ClueNote and dismiss with Esc
                yield return PositionAndAimAt(h, new Vector3(clueAim.x + 1.0f, RoomFloorY, clueAim.z), clueAim);
                yield return PressInteractOnce(h);
                Assert.IsTrue(clueNote.IsOpen);
                h.Input.EscapePressed = true;
                yield return null;
                h.Input.EscapePressed = false;
                Assert.IsFalse(clueNote.IsOpen, "Esc must close open note overlay");
                Assert.IsNull(TSF_ReadableNote.ActiveNote);

                // Also verify Room D PowerNote opens cleanly with 0 sound events and closes with E
                h.Cursor.SetLocked(true);
                var powerNote = GameObject.Find("TSF_Prop_PowerNote").GetComponent<TSF_ReadableNote>();
                Vector3 pAim = GetAimCenter("TSF_Prop_PowerNote");
                yield return PositionAndAimAt(h, new Vector3(pAim.x, RoomFloorY, pAim.z + 1.0f), pAim);
                yield return PressInteractOnce(h);
                Assert.IsTrue(powerNote.IsOpen);
                Assert.AreEqual(0, events.Count);
                yield return PressInteractOnce(h);
                Assert.IsFalse(powerNote.IsOpen);

                sb.AppendLine($"  ClueNote opened -> walked {movedDist:F4}m unobstructed while open -> closed via E -> reopened -> closed via Esc | PowerNote OK | soundEvents={events.Count}");
            }
            finally
            {
                TSF_SoundEventBus.Unsubscribe(onEvt);
            }

            WriteReport("U2b_Test05_Notes", sb.ToString());
        }

        // =====================================================================
        // (f) Prompt: right text per target and hides when nothing is in focus
        // =====================================================================
        [UnityTest]
        public IEnumerator U2b_Test06_Prompt_Text_And_Hiding()
        {
            yield return LoadInteractScene();
            PlayerHarness h = AttachPlayerHarness();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2b TEST06 (f): PROMPT DISPLAY PER TARGET & UNLOCKED/UNFOCUSED HIDING ===");

            // Unfocused check
            yield return PositionAndAimAt(h, new Vector3(0f, RoomFloorY, -4.40f), new Vector3(0f, 3.0f, -4.40f));
            Assert.IsNull(h.Raycaster.CurrentFocus);
            Assert.IsFalse(h.Prompt.IsPromptVisible);
            Assert.AreEqual(string.Empty, h.Prompt.DisplayedPromptText);
            Assert.IsTrue(h.Prompt.IsDotVisible);
            sb.AppendLine("  Unfocused: IsPromptVisible=False Displayed=\"\" IsDotVisible=True");

            // Unlocked door D1 -> "[E] Open", then open -> "[E] Close"
            Vector3 d1Aim = GetAimCenter("TSF_Prop_Door_Interior_D1_Leaf");
            yield return PositionAndAimAt(h, new Vector3(1.00f, RoomFloorY, -4.40f), d1Aim);
            Assert.IsTrue(h.Prompt.IsPromptVisible);
            Assert.AreEqual("[E] Open", h.Prompt.DisplayedPromptText);
            yield return PressInteractOnce(h);
            Assert.AreEqual("[E] Close", h.Prompt.DisplayedPromptText);
            sb.AppendLine("  Door D1: closed=\"[E] Open\" -> opened=\"[E] Close\"");

            // Locked door D5 -> "Locked"
            Vector3 d5Aim = GetAimCenter("TSF_Prop_Door_Interior_D5_Leaf");
            yield return PositionAndAimAt(h, new Vector3(1.00f, RoomFloorY, -8.80f), d5Aim);
            Assert.IsTrue(h.Prompt.IsPromptVisible);
            Assert.AreEqual("Locked", h.Prompt.DisplayedPromptText);
            sb.AppendLine("  Door D5: \"Locked\"");

            // Lever, Dial, Button, PowerSwitch, FuseBox, ClueNote
            var checks = new (string obj, Vector3 off, string expected)[]
            {
                ("TSF_Prop_BreakerPanel_Switch_1", Vector3.forward, "[E] Flip Lever On"),
                ("TSF_Prop_RadioConsole_Dial_1", Vector3.right, "[E] Turn Dial"),
                ("TSF_Prop_RadioConsole_Button_1", Vector3.right, "[E] Press Button"),
                ("TSF_Prop_RadioConsole_PowerSwitch", Vector3.right, "[E] Turn Power On"),
                ("TSF_Prop_FuseBox", Vector3.forward, "[E] Inspect Fuse Box"),
                ("TSF_Prop_ClueNote", Vector3.right, "[E] Read Note"),
            };
            foreach (var c in checks)
            {
                Vector3 aim = GetAimCenter(c.obj);
                yield return PositionAndAimAt(h, new Vector3(aim.x, RoomFloorY, aim.z) + c.off, aim);
                Assert.IsTrue(h.Prompt.IsPromptVisible, $"Prompt hidden for {c.obj}");
                Assert.AreEqual(c.expected, h.Prompt.DisplayedPromptText, $"Wrong prompt on {c.obj}");
                sb.AppendLine($"  {c.obj,-34} -> \"{h.Prompt.DisplayedPromptText}\"");
            }

            // While note overlay open, prompt hides cleanly
            yield return PressInteractOnce(h);
            Assert.IsFalse(h.Prompt.IsPromptVisible, "Prompt must hide while note overlay is open");
            yield return PressInteractOnce(h);
            Assert.IsTrue(h.Prompt.IsPromptVisible);

            WriteReport("U2b_Test06_Prompt", sb.ToString());
        }

        // =====================================================================
        // (g) Zero heap allocations per frame in Raycaster while idle (600 frames)
        // =====================================================================
        [UnityTest]
        public IEnumerator U2b_Test07_Raycaster_Idle_ZeroAllocations()
        {
            yield return LoadInteractScene();
            PlayerHarness h = AttachPlayerHarness();

            // Disable Update auto-tick during direct tight measurement? No, Step() itself is what Update() calls.
            Vector3 dialAim = GetAimCenter("TSF_Prop_RadioConsole_Dial_1");
            yield return PositionAndAimAt(h, new Vector3(dialAim.x + 1.0f, RoomFloorY, dialAim.z), dialAim);
            h.Input.ResetAll();

            // Warmup focused & unfocused states
            for (int i = 0; i < 20; i++) h.Raycaster.Step();

            long beforeFocused = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 600; f++)
            {
                h.Raycaster.Step();
            }
            long allocFocused = GC.GetAllocatedBytesForCurrentThread() - beforeFocused;

            // Now aim away (unfocused idle)
            h.Look.SetOrientation(0f, -80f);
            Physics.SyncTransforms();
            for (int i = 0; i < 10; i++) h.Raycaster.Step();

            long beforeUnfocused = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 600; f++)
            {
                h.Raycaster.Step();
            }
            long allocUnfocused = GC.GetAllocatedBytesForCurrentThread() - beforeUnfocused;

            var sb = new StringBuilder();
            sb.AppendLine("=== U2b TEST07 (g): RAYCASTER IDLE ALLOCATIONS (600 FRAMES) ===");
            sb.AppendLine($"  Focused idle 600 calls   : {allocFocused} bytes total ({allocFocused / 600f:F4} B/frame)");
            sb.AppendLine($"  Unfocused idle 600 calls : {allocUnfocused} bytes total ({allocUnfocused / 600f:F4} B/frame)");
            WriteReport("U2b_Test07_ZeroAlloc", sb.ToString());

            Assert.AreEqual(0L, allocFocused, "Raycaster allocated heap memory while idle focused");
            Assert.AreEqual(0L, allocUnfocused, "Raycaster allocated heap memory while idle unfocused");
        }

        // =====================================================================
        // (h) Doors opened solely via E interaction still pass 0.35m capsule route
        // =====================================================================
        [UnityTest]
        public IEnumerator U2b_Test08_InteractionOpened_Doors_Pass_035m_Route()
        {
            yield return LoadInteractScene();
            PlayerHarness h = AttachPlayerHarness();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2b TEST08 (h): INTERACTION-OPENED DOORS PASS r=0.35m ROUTE ===");

            // Start on Porch facing Main Door (-Z)
            yield return PositionAndAimAt(h, new Vector3(-0.10f, 0.02f, -1.40f), GetAimCenter("TSF_Station_Door_Main"));
            Assert.AreEqual("Open", h.Raycaster.CurrentPrompt);
            yield return PressInteractOnce(h);
            for (int f = 0; f < 45; f++) yield return null;

            // Walk Porch -> Room A -> open D3 via E -> Room B -> open D4 via E -> Room C -> open D1 via E -> Room A -> open D2 via E -> Room D
            yield return DriveMotorTo(h, new Vector3(0.00f, RoomFloorY, -2.54f), 0.15f, 180);
            yield return DriveMotorTo(h, new Vector3(0.00f, RoomFloorY, -4.90f), 0.15f, 200);
            Assert.Greater(h.Motor.transform.position.y, 0.45f);

            // Open D3 via E
            AimAtTarget(h, GetAimCenter("TSF_Prop_Door_Interior_D3_LeafL"));
            Assert.AreEqual("Open", h.Raycaster.CurrentPrompt);
            yield return PressInteractOnce(h);
            for (int f = 0; f < 45; f++) yield return null;

            // Walk into Room B through D3 & approach D4
            yield return DriveMotorTo(h, new Vector3(0.00f, RoomFloorY, -7.45f), 0.15f, 200);
            yield return DriveMotorTo(h, new Vector3(1.15f, RoomFloorY, -6.92f), 0.15f, 180);
            AimAtTarget(h, GetAimCenter("TSF_Prop_Door_Interior_D4_Leaf"));
            Assert.AreEqual("Open", h.Raycaster.CurrentPrompt);
            yield return PressInteractOnce(h);
            for (int f = 0; f < 45; f++) yield return null;

            // Walk through D4 into Room C and approach D1
            yield return DriveMotorTo(h, new Vector3(2.85f, RoomFloorY, -6.92f), 0.15f, 180);
            yield return DriveMotorTo(h, new Vector3(2.90f, RoomFloorY, -4.40f), 0.15f, 200);
            AimAtTarget(h, GetAimCenter("TSF_Prop_Door_Interior_D1_Leaf"));
            Assert.AreEqual("Open", h.Raycaster.CurrentPrompt);
            yield return PressInteractOnce(h);
            for (int f = 0; f < 45; f++) yield return null;

            // Walk through D1 back into Room A -> approach D2 -> open via E -> walk into Room D
            yield return DriveMotorTo(h, new Vector3(0.00f, RoomFloorY, -4.40f), 0.15f, 200);
            yield return DriveMotorTo(h, new Vector3(-1.10f, RoomFloorY, -4.40f), 0.15f, 150);
            AimAtTarget(h, GetAimCenter("TSF_Prop_Door_Interior_D2_Leaf"));
            Assert.AreEqual("Open", h.Raycaster.CurrentPrompt);
            yield return PressInteractOnce(h);
            for (int f = 0; f < 45; f++) yield return null;

            yield return DriveMotorTo(h, new Vector3(-3.30f, RoomFloorY, -4.40f), 0.15f, 200);
            Vector2 endXZ = new Vector2(h.Motor.transform.position.x, h.Motor.transform.position.z);
            float endErr = Vector2.Distance(endXZ, new Vector2(-3.30f, -4.40f));
            Assert.LessOrEqual(endErr, 0.15f, $"Player did not reach Room D through E-opened doors (pos={VecStr(h.Motor.transform.position)})");
            Assert.IsTrue(h.Motor.IsGrounded);

            sb.AppendLine($"  Opened Main, D3 (both leaves), D4, D1, D2 via E -> walked r=0.35m player from Porch to Room D at {VecStr(h.Motor.transform.position)} (err={endErr:F4}m, grounded={h.Motor.IsGrounded})");
            WriteReport("U2b_Test08_Route", sb.ToString());
        }
    }
}
