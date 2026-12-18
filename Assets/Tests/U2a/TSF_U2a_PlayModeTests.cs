using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using TSF.Audio;
using TSF.Doors;
using TSF.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U2a.PlayMode
{
    public class TSF_U2a_PlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/TSF_U2a_PlayerTest.unity";
        private const string PrefabPath = "Assets/Prefabs/TSF_Player.prefab";
        private const string ReportDir = "/tmp/tsf_u2a_reports";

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

        private static IEnumerator LoadPlayerScene()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene("TSF_U2a_PlayerTest", LoadSceneMode.Single);
#endif
            yield return null;
            yield return null;
        }

        private static (TSF_PlayerMotor motor, TSF_PlayerLook look, TSF_PlayerNoise noise, TSF_CursorLock cursor, TSF_TestPlayerInput input) AttachTestInput()
        {
            var go = GameObject.Find("TSF_Player");
            Assert.IsNotNull(go, "Missing TSF_Player in scene");

            var inputSys = go.GetComponent<TSF_InputSystemPlayerInput>();
            if (inputSys != null) inputSys.enabled = false;

            var testInput = new TSF_TestPlayerInput();
            var motor = go.GetComponent<TSF_PlayerMotor>();
            var look = go.GetComponent<TSF_PlayerLook>();
            var noise = go.GetComponent<TSF_PlayerNoise>();
            var cursor = go.GetComponent<TSF_CursorLock>();

            Assert.IsNotNull(motor);
            Assert.IsNotNull(look);
            Assert.IsNotNull(noise);
            Assert.IsNotNull(cursor);

            motor.SetInputProvider(testInput);
            look.SetInputProvider(testInput);
            cursor.SetInputProvider(testInput);
            cursor.SetLocked(true);

            return (motor, look, noise, cursor, testInput);
        }

        private static void WriteReport(string name, string text)
        {
            File.WriteAllText(Path.Combine(ReportDir, name + ".txt"), text, Encoding.UTF8);
            Debug.Log(text);
        }

        private static string VecStr(Vector3 v) => $"({v.x:F4}, {v.y:F4}, {v.z:F4})";

        // =====================================================================
        // TEST 5(a): Steady-State Speeds (Crouch, Walk, Sprint) & Time to 90%
        // =====================================================================
        [UnityTest]
        public IEnumerator U2a_Test01_Speeds()
        {
            yield return LoadPlayerScene();
            var (motor, look, noise, cursor, input) = AttachTestInput();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2a TEST01 (5a): STEADY-STATE SPEEDS (3s) & TIME TO 90% TOP SPEED ===");

            // Temporary flat slab at Y=50 for unobstructed 3s steady-state measurement
            var slab = new GameObject("_TempFlatSlab");
            slab.transform.position = new Vector3(0f, 50f, 0f);
            var bc = slab.AddComponent<BoxCollider>();
            bc.size = new Vector3(40f, 0.5f, 40f);
            Physics.SyncTransforms();

            var cases = new (string name, bool crouch, bool sprint, float expected)[]
            {
                ("Crouch", true,  false, 1.0f),
                ("Walk",   false, false, 1.8f),
                ("Sprint", false, true,  3.6f),
            };

            foreach (var c in cases)
            {
                input.ResetAll();
                motor.ResetVelocityAndPose(new Vector3(-15f, 50.28f, 0f), 90f); // facing +X
                look.SetOrientation(90f, 0f);
                yield return WaitFrames(5);

                input.Move = new Vector2(0f, 1f);
                input.CrouchHeld = c.crouch;
                input.SprintHeld = c.sprint;

                float elapsed = 0f;
                float timeTo90 = -1f;
                Vector3 startPos = motor.transform.position;
                // Measure steady state in final 2.0 s after 1.0 s ramp, plus total 3.0 s travel
                Vector3 steadyStart = Vector3.zero;
                float steadyDt = 0f;
                bool capturedSteadyStart = false;

                while (elapsed < 3.0f)
                {
                    yield return null;
                    elapsed += Time.deltaTime;
                    if (timeTo90 < 0f && motor.CurrentHorizontalSpeed >= 0.90f * c.expected)
                    {
                        timeTo90 = elapsed;
                    }
                    if (!capturedSteadyStart && elapsed >= 1.0f)
                    {
                        steadyStart = motor.transform.position;
                        steadyDt = elapsed;
                        capturedSteadyStart = true;
                    }
                }

                float totalDist = Vector2.Distance(
                    new Vector2(startPos.x, startPos.z),
                    new Vector2(motor.transform.position.x, motor.transform.position.z));
                float steadyDist = Vector2.Distance(
                    new Vector2(steadyStart.x, steadyStart.z),
                    new Vector2(motor.transform.position.x, motor.transform.position.z));
                float steadyElapsed = elapsed - steadyDt;
                float steadySpeed = steadyDist / Mathf.Max(0.001f, steadyElapsed);
                float instantSpeed = motor.CurrentHorizontalSpeed;
                float pctErr = Mathf.Abs(steadySpeed - c.expected) / c.expected * 100f;

                sb.AppendLine($"  {c.name,-6}: target={c.expected:F2}m/s | steadySpeed={steadySpeed:F4}m/s | endSpeed={instantSpeed:F4}m/s | err={pctErr:F2}% | timeTo90%={timeTo90:F4}s | 3sDist={totalDist:F3}m");
                Assert.LessOrEqual(pctErr, 5.0f, $"{c.name} steady speed off by >5%");
                Assert.Greater(timeTo90, 0f, $"{c.name} never reached 90% target speed");
                Assert.Less(timeTo90, 0.50f, $"{c.name} took too long to reach 90% target speed");
            }

            UnityEngine.Object.DestroyImmediate(slab);
            WriteReport("U2a_Test01_Speeds", sb.ToString());
        }

        // =====================================================================
        // TEST 5(b): Crouch Transition, Overhead Block & Sprint Refusal
        // =====================================================================
        [UnityTest]
        public IEnumerator U2a_Test02_Crouch_And_Overhead_Block()
        {
            yield return LoadPlayerScene();
            var (motor, look, noise, cursor, input) = AttachTestInput();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2a TEST02 (5b): CROUCH TRANSITION, OVERHEAD CLEARANCE & SPRINT GUARD ===");

            string layersDesc = FormatLayerMask(motor.StandClearanceMask);
            sb.AppendLine($"  CapsuleCast layers mask=0x{motor.StandClearanceMask.value:X8} [{layersDesc}]");

            // Stand on Room A flat floor (0, 0.49, -4.42)
            input.ResetAll();
            motor.ResetVelocityAndPose(new Vector3(0.00f, 0.52f, -4.42f), 180f);
            look.SetOrientation(180f, 0f);
            yield return WaitFrames(10);

            float hBefore = motor.CurrentHeight;
            float eBefore = motor.CurrentEyeHeight;
            sb.AppendLine($"  Before crouch : height={hBefore:F4}m eye={eBefore:F4}m");
            Assert.AreEqual(1.80f, hBefore, 0.01f);
            Assert.AreEqual(1.62f, eBefore, 0.01f);

            // Start crouch; measure halfway through 0.15s transition (0.067s..0.083s) and after (>=0.20s)
            input.CrouchHeld = true;
            float t = 0f;
            float hDuring = 0f, eDuring = 0f;
            bool capturedMid = false;
            while (t < 0.25f)
            {
                yield return null;
                t += Time.deltaTime;
                if (!capturedMid && t >= 0.070f)
                {
                    hDuring = motor.CurrentHeight;
                    eDuring = motor.CurrentEyeHeight;
                    capturedMid = true;
                }
            }
            float hAfter = motor.CurrentHeight;
            float eAfter = motor.CurrentEyeHeight;
            sb.AppendLine($"  During (~0.08s): height={hDuring:F4}m eye={eDuring:F4}m");
            sb.AppendLine($"  After  (0.25s): height={hAfter:F4}m eye={eAfter:F4}m");
            Assert.Less(hDuring, hBefore);
            Assert.Greater(hDuring, hAfter);
            Assert.AreEqual(1.10f, hAfter, 0.01f);
            Assert.AreEqual(1.00f, eAfter, 0.01f);

            // Place temporary overhead box at Y = 1.40 m above floor (floor Y = 0.49 -> bottom at 0.49 + 1.40 = 1.89 m -> height center 1.99 m, thickness 0.20 m)
            float floorY = motor.transform.position.y;
            var overhead = new GameObject("_TempOverheadCeiling");
            overhead.transform.position = new Vector3(motor.transform.position.x, floorY + 1.50f, motor.transform.position.z);
            var obc = overhead.AddComponent<BoxCollider>();
            obc.size = new Vector3(2.0f, 0.20f, 2.0f); // bottom face sits at floorY + 1.40m
            Physics.SyncTransforms();

            // Attempt sprint while crouched
            input.SprintHeld = true;
            input.Move = new Vector2(0f, 1f);
            for (int f = 0; f < 30; f++) yield return null;
            float speedWhileCrouchedSprint = motor.CurrentHorizontalSpeed;
            bool sprintRefusedCrouched = !motor.IsSprinting && speedWhileCrouchedSprint <= 1.05f;
            sb.AppendLine($"  Sprint while crouched: IsSprinting={motor.IsSprinting}, speed={speedWhileCrouchedSprint:F4}m/s (refused={sprintRefusedCrouched})");
            Assert.IsTrue(sprintRefusedCrouched, "Sprint must not start while crouched");

            // Release crouch while overhead box blocks at +1.40m; keep sprint pressed -> must stay crouched AND sprint refused
            input.CrouchHeld = false;
            input.Move = Vector2.zero;
            for (int f = 0; f < 20; f++) yield return null;
            bool clearBlocked = motor.HasOverheadClearanceForStanding(out string blockerName);
            float hBlocked = motor.CurrentHeight;
            float eBlocked = motor.CurrentEyeHeight;
            sb.AppendLine($"  Release under 1.40m ceiling: clear={clearBlocked} blocker={blockerName} lastStandBlocked={motor.LastStandBlocked} height={hBlocked:F4}m eye={eBlocked:F4}m IsCrouching={motor.IsCrouching}");
            Assert.IsFalse(clearBlocked, "Overhead 1.40m box should block CapsuleCast");
            Assert.AreEqual("_TempOverheadCeiling", blockerName);
            Assert.IsTrue(motor.LastStandBlocked && motor.IsCrouching);
            Assert.AreEqual(1.10f, hBlocked, 0.01f);

            // Also verify sprinting into a crouch drops speed down to crouch speed
            UnityEngine.Object.DestroyImmediate(overhead);
            Physics.SyncTransforms();
            for (int f = 0; f < 25; f++) yield return null; // stand up cleanly once ceiling removed
            float hRestored = motor.CurrentHeight;
            float eRestored = motor.CurrentEyeHeight;
            sb.AppendLine($"  After ceiling removed: height={hRestored:F4}m eye={eRestored:F4}m IsCrouching={motor.IsCrouching}");
            Assert.AreEqual(1.80f, hRestored, 0.01f);
            Assert.AreEqual(1.62f, eRestored, 0.01f);

            // Sprinting into crouch drops to crouch speed
            motor.ResetVelocityAndPose(new Vector3(-15f, floorY + 0.02f, -4.42f), 90f);
            input.ResetAll();
            input.Move = new Vector2(0f, 1f);
            input.SprintHeld = true;
            for (int f = 0; f < 45; f++) yield return null;
            float sprintBefore = motor.CurrentHorizontalSpeed;
            input.CrouchHeld = true; // sprint held, now crouch held
            for (int f = 0; f < 45; f++) yield return null;
            float speedAfterCrouch = motor.CurrentHorizontalSpeed;
            sb.AppendLine($"  Sprint into crouch: before={sprintBefore:F4}m/s -> afterCrouch={speedAfterCrouch:F4}m/s (expected <=1.05m/s)");
            Assert.Greater(sprintBefore, 3.2f);
            Assert.LessOrEqual(speedAfterCrouch, 1.05f);

            WriteReport("U2a_Test02_Crouch", sb.ToString());
        }

        // =====================================================================
        // TEST 5(c): Ground Snapping on Steepest >=20 deg Slope & Entrance Path
        // =====================================================================
        [UnityTest]
        public IEnumerator U2a_Test03_GroundSnapping_Slopes_And_Path()
        {
            yield return LoadPlayerScene();
            var (motor, look, noise, cursor, input) = AttachTestInput();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2a TEST03 (5c): GROUND SNAPPING ON >=20 DEG TERRAIN SLOPE & ENTRANCE PATH ===");

            // Scan TSF_Terrain for steepest walkable slope in 20..30 deg with clear 3.5m downhill run
            float bestAng = 0f;
            Vector3 bestStart = Vector3.zero;
            Vector3 bestDir = Vector3.forward;

            for (int gx = -42; gx <= 42; gx += 2)
            {
                for (int gz = -44; gz <= 44; gz += 2)
                {
                    if (Mathf.Abs(gx) < 22f && Mathf.Abs(gz) < 22f) continue; // skip compound props
                    if (Physics.Raycast(new Vector3(gx, 30f, gz), Vector3.down, out RaycastHit h, 60f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (!h.collider.gameObject.name.StartsWith("TSF_Terrain")) continue;
                        float ang = Vector3.Angle(h.normal, Vector3.up);
                        if (ang >= 20.0f && ang <= 32.0f)
                        {
                            Vector3 down = new Vector3(h.normal.x, 0f, h.normal.z);
                            if (down.sqrMagnitude < 0.01f) continue;
                            down.Normalize();
                            // Verify clean terrain 1.5m and 3.0m downhill with no tree/rock obstacle
                            Vector3 p1 = h.point + down * 1.5f;
                            Vector3 p2 = h.point + down * 3.0f;
                            bool ok1 = Physics.Raycast(new Vector3(p1.x, 30f, p1.z), Vector3.down, out RaycastHit h1, 60f) && h1.collider.gameObject.name.StartsWith("TSF_Terrain");
                            bool ok2 = Physics.Raycast(new Vector3(p2.x, 30f, p2.z), Vector3.down, out RaycastHit h2, 60f) && h2.collider.gameObject.name.StartsWith("TSF_Terrain");
                            bool noObs = !Physics.CheckSphere(h.point + down * 1.5f + Vector3.up * 1.0f, 0.55f, ~0, QueryTriggerInteraction.Ignore);
                            if (ok1 && ok2 && noObs && h2.point.y < h.point.y - 0.5f && ang > bestAng)
                            {
                                bestAng = ang;
                                bestStart = h.point;
                                bestDir = down;
                            }
                        }
                    }
                }
            }

            Assert.GreaterOrEqual(bestAng, 20.0f, "Could not locate unobstructed >=20 deg slope on TSF_Terrain");
            float slopeYaw = Mathf.Atan2(bestDir.x, bestDir.z) * Mathf.Rad2Deg;
            sb.AppendLine($"  Selected terrain slope: start={VecStr(bestStart)}, slopeAngle={bestAng:F2}deg, downhillDir={VecStr(bestDir)}, yaw={slopeYaw:F1}deg");

            foreach (bool sprint in new[] { false, true })
            {
                input.ResetAll();
                motor.ResetVelocityAndPose(bestStart + Vector3.up * 0.03f, slopeYaw);
                look.SetOrientation(slopeYaw, 0f);
                yield return WaitFrames(8);

                input.Move = new Vector2(0f, 1f);
                input.SprintHeld = sprint;

                int totalFrames = 60; // 1.0 s downhill run (~1.8m walk, ~3.6m sprint)
                int groundedFrames = 0;
                int ungroundedRun = 0, maxUngroundedRun = 0;
                for (int f = 0; f < totalFrames; f++)
                {
                    yield return null;
                    if (motor.IsGrounded)
                    {
                        groundedFrames++;
                        ungroundedRun = 0;
                    }
                    else
                    {
                        ungroundedRun++;
                        if (ungroundedRun > maxUngroundedRun) maxUngroundedRun = ungroundedRun;
                    }
                }
                float pct = 100f * groundedFrames / totalFrames;
                sb.AppendLine($"  Slope {(sprint ? "Sprint" : "Walk  ")}: grounded={groundedFrames}/{totalFrames} ({pct:F2}%), maxConsecutiveUngrounded={maxUngroundedRun}, endY={motor.transform.position.y:F4}m (drop={bestStart.y - motor.transform.position.y:F4}m)");
                Assert.GreaterOrEqual(pct, 98.0f, $"Terrain slope {(sprint ? "sprint" : "walk")} grounded < 98%");
                Assert.LessOrEqual(maxUngroundedRun, 2, $"Left ground >2 consecutive frames on slope");
            }

            // Entrance Path walk & sprint (from Z=48.80 down toward Z=25)
            float entStartY = 0f;
            if (Physics.Raycast(new Vector3(5.30f, 20f, 48.80f), Vector3.down, out RaycastHit eh, 40f, ~0, QueryTriggerInteraction.Ignore))
                entStartY = eh.point.y;

            foreach (bool sprint in new[] { false, true })
            {
                input.ResetAll();
                motor.ResetVelocityAndPose(new Vector3(5.30f, entStartY + 0.03f, 48.80f), 197f);
                look.SetOrientation(197f, 0f);
                yield return WaitFrames(8);

                input.Move = new Vector2(0f, 1f);
                input.SprintHeld = sprint;

                int totalFrames = 180; // 3.0 s down entrance path
                int groundedFrames = 0;
                int ungroundedRun = 0, maxUngroundedRun = 0;
                for (int f = 0; f < totalFrames; f++)
                {
                    yield return null;
                    if (motor.IsGrounded) { groundedFrames++; ungroundedRun = 0; }
                    else { ungroundedRun++; if (ungroundedRun > maxUngroundedRun) maxUngroundedRun = ungroundedRun; }
                }
                float pct = 100f * groundedFrames / totalFrames;
                sb.AppendLine($"  EntrancePath {(sprint ? "Sprint" : "Walk  ")}: grounded={groundedFrames}/{totalFrames} ({pct:F2}%), maxConsecutiveUngrounded={maxUngroundedRun}, endPos={VecStr(motor.transform.position)}");
                Assert.GreaterOrEqual(pct, 98.0f, $"Entrance path grounded < 98%");
                Assert.LessOrEqual(maxUngroundedRun, 2);
            }

            WriteReport("U2a_Test03_GroundSnapping", sb.ToString());
        }

        // =====================================================================
        // TEST 5(d): 4cm Porch-to-Floor Step at Main Entrance
        // =====================================================================
        [UnityTest]
        public IEnumerator U2a_Test04_Main_Entrance_Step()
        {
            yield return LoadPlayerScene();
            var (motor, look, noise, cursor, input) = AttachTestInput();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2a TEST04 (5d): 4cm MAIN ENTRANCE STEP (DOOR OPEN VIA TSF_Door.SetOpen) ===");

            var mainPivot = GameObject.Find("TSF_Door_Main_Pivot");
            Assert.IsNotNull(mainPivot);
            var mainDoor = mainPivot.GetComponent<TSF_Door>();
            if (!mainDoor.SetOpen(true, instant: true))
                mainDoor.HingePivot.localEulerAngles = new Vector3(0f, mainDoor.OpenAngle, 0f);
            Physics.SyncTransforms();

            input.ResetAll();
            motor.ResetVelocityAndPose(new Vector3(0.00f, 0.62f, -1.60f), 180f); // settle cleanly onto Porch (0.45m + skinWidth 0.08 = 0.53m)
            look.SetOrientation(180f, 0f);
            yield return WaitFrames(20);
            float porchY = motor.transform.position.y;
            Assert.IsTrue(motor.IsGrounded, "Not grounded on porch");

            input.Move = new Vector2(0f, 1f);
            for (int f = 0; f < 90; f++)
            {
                yield return null;
                if (motor.transform.position.z <= -3.50f) break;
            }
            input.Move = Vector2.zero;
            yield return WaitFrames(10);

            float roomAY = motor.transform.position.y;
            float stepDelta = roomAY - porchY;
            sb.AppendLine($"  PorchY={porchY:F4}m -> RoomAY={roomAY:F4}m (stepDelta={stepDelta * 100f:F2}cm) | endZ={motor.transform.position.z:F4}m | grounded={motor.IsGrounded}");
            Assert.LessOrEqual(motor.transform.position.z, -3.40f, "Failed crossing Main Entrance step into Room A");
            Assert.IsTrue(motor.IsGrounded, "Not grounded after crossing step");
            Assert.AreEqual(0.04f, stepDelta, 0.02f, "Expected ~4cm step from porch to Room A floor");

            WriteReport("U2a_Test04_Step", sb.ToString());
        }

        // =====================================================================
        // TEST 5(e): Full Route & Solid Prop Collision Check with Real Controller
        // =====================================================================
        [UnityTest]
        public IEnumerator U2a_Test05_Collision_And_Interior_Routes()
        {
            yield return LoadPlayerScene();
            var (motor, look, noise, cursor, input) = AttachTestInput();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2a TEST05 (5e): INTERIOR ROUTE (PORCH -> ROOM B CONSOLE -> ROOM D BREAKER) & PROP BLOCKING ===");

            // Open Main, D3 (both leaves), and D2 cleanly via TSF_Door.SetOpen
            foreach (var door in UnityEngine.Object.FindObjectsByType<TSF_Door>(FindObjectsInactive.Include))
            {
                if (door.name.Contains("Main") || door.name.Contains("_D3_") || door.name.Contains("_D2_"))
                {
                    if (!door.SetOpen(true, instant: true))
                        door.HingePivot.localEulerAngles = new Vector3(0f, door.OpenAngle, 0f);
                }
            }
            Physics.SyncTransforms();

            input.ResetAll();
            motor.ResetVelocityAndPose(new Vector3(0.00f, 0.47f, -1.60f), 180f);
            yield return WaitFrames(10);

            var waypoints = new (string label, Vector3 target)[]
            {
                ("RoomA_Center",       new Vector3( 0.00f, 0.49f, -4.42f)),
                ("D3_Doorway",         new Vector3( 0.00f, 0.49f, -6.05f)),
                ("RoomB_Center",       new Vector3( 0.00f, 0.49f, -8.10f)),
                ("RoomB_ConsoleFront", new Vector3(-4.25f, 0.49f, -8.10f)),
                ("RoomB_ReturnMid",    new Vector3( 0.00f, 0.49f, -8.10f)),
                ("RoomA_Return",       new Vector3( 0.00f, 0.49f, -4.42f)),
                ("D2_Threshold",       new Vector3(-2.17f, 0.49f, -4.44f)),
                ("RoomD_PastD2",       new Vector3(-3.55f, 0.49f, -4.44f)),
                ("RoomD_BreakerFront", new Vector3(-4.38f, 0.49f, -5.35f)),
            };

            Vector3 prev = motor.transform.position;
            foreach (var wp in waypoints)
            {
                yield return DriveMotorToPoint(motor, look, input, wp.target, 0.14f, 360);
                float distToGoal = new Vector2(wp.target.x - motor.transform.position.x, wp.target.z - motor.transform.position.z).magnitude;

                // Measure narrowest lateral clearance along segment
                float minWidth = float.MaxValue;
                string minDesc = "";
                Vector3 curr = motor.transform.position;
                Vector3 seg = new Vector3(curr.x - prev.x, 0f, curr.z - prev.z);
                float len = seg.magnitude;
                if (len > 0.05f)
                {
                    Vector3 fwd = seg / len;
                    Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
                    int steps = Mathf.Max(2, Mathf.CeilToInt(len / 0.15f));
                    for (int s = 0; s <= steps; s++)
                    {
                        Vector3 pt = Vector3.Lerp(prev, curr, s / (float)steps);
                        Vector3 origin = new Vector3(pt.x, 1.25f, pt.z);
                        (float dR, string nR) = RaycastIgnoring(origin, right, motor.transform, 10f);
                        (float dL, string nL) = RaycastIgnoring(origin, -right, motor.transform, 10f);
                        float w = dR + dL;
                        if (w < minWidth)
                        {
                            minWidth = w;
                            minDesc = $"{nL}:{dL:F3}m + {nR}:{dR:F3}m @ {VecStr(pt)}";
                        }
                    }
                }
                sb.AppendLine($"  Leg -> {wp.label,-20}: reached={distToGoal <= 0.16f} err={distToGoal:F4}m grounded={motor.IsGrounded} | minClearance={minWidth:F4}m ({minDesc})");
                Assert.LessOrEqual(distToGoal, 0.16f, $"Failed reaching {wp.label}");
                Assert.IsTrue(motor.IsGrounded);
                Assert.Greater(minWidth, 0.70f, $"Clearance narrower than capsule on leg to {wp.label}");
                prev = curr;
            }

            // Solid prop collision test: walk straight into BreakerPanel, Console, and Generator -> must be blocked cleanly
            var solidProps = new (string name, Vector3 start, Vector3 target, float yaw)[]
            {
                ("TSF_Prop_BreakerPanel", new Vector3(-4.38f, 0.51f, -5.20f), new Vector3(-4.38f, 0.51f, -5.92f), 180f),
                ("TSF_Prop_RadioConsole", new Vector3(-4.15f, 0.51f, -8.10f), new Vector3(-5.20f, 0.51f, -8.10f), 270f),
                ("TSF_Prop_Generator",    new Vector3(-12.70f, 0.25f, 5.50f), new Vector3(-14.41f, 0.25f, 5.50f), 270f),
            };
            foreach (var sp in solidProps)
            {
                input.ResetAll();
                motor.ResetVelocityAndPose(sp.start, sp.yaw);
                look.SetOrientation(sp.yaw, 0f);
                yield return WaitFrames(8);

                yield return DriveMotorToPoint(motor, look, input, sp.target, 0.15f, 120);
                float remaining = new Vector2(sp.target.x - motor.transform.position.x, sp.target.z - motor.transform.position.z).magnitude;
                sb.AppendLine($"  Solid block {sp.name,-22}: stoppedAt={VecStr(motor.transform.position)} remainingToCenter={remaining:F4}m");
                Assert.Greater(remaining, 0.35f, $"Player passed into solid prop {sp.name}!");
            }

            WriteReport("U2a_Test05_Routes_And_Collisions", sb.ToString());
        }

        // =====================================================================
        // TEST 5(f): Footstep Noise Events, Idle Silence, API & 0-Alloc Raise
        // =====================================================================
        [UnityTest]
        public IEnumerator U2a_Test06_Noise_And_EventBus()
        {
            yield return LoadPlayerScene();
            var (motor, look, noise, cursor, input) = AttachTestInput();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2a TEST06 (5f): SOUND EVENT BUS, FOOTSTEPS, SILENCE & 0-ALLOC RAISE ===");

            var slab = new GameObject("_TempNoiseSlab");
            slab.transform.position = new Vector3(0f, 50f, 0f);
            slab.AddComponent<BoxCollider>().size = new Vector3(40f, 0.5f, 40f);
            Physics.SyncTransforms();

            var received = new List<TSF_SoundEvent>(32);
            Action<TSF_SoundEvent> handler = evt => received.Add(evt);

            // 1. Standing still for 3 s emits 0 events
            TSF_SoundEventBus.Clear();
            TSF_SoundEventBus.Subscribe(handler);
            input.ResetAll();
            motor.ResetVelocityAndPose(new Vector3(0f, 50.28f, 0f), 90f);
            noise.ResetAccumulator();
            for (int f = 0; f < 180; f++) yield return null;
            sb.AppendLine($"  Idle 3s event count: {received.Count} (expected 0)");
            Assert.AreEqual(0, received.Count, "Standing still emitted sound events");

            // 2. Walk/Crouch/Sprint 10m checks
            var noiseCases = new (string label, bool crouch, bool sprint, float stride, float expRadius, float expLoud)[]
            {
                ("Crouch", true,  false, 1.5f,  2.5f, 0.2f),
                ("Walk",   false, false, 1.7f,  6.0f, 0.5f),
                ("Sprint", false, true,  2.2f, 12.0f, 1.0f),
            };

            foreach (var nc in noiseCases)
            {
                received.Clear();
                input.ResetAll();
                Vector3 p0 = new Vector3(-15f, 50.28f, 0f);
                motor.ResetVelocityAndPose(p0, 90f);
                noise.ResetAccumulator();
                yield return WaitFrames(5);

                input.Move = new Vector2(0f, 1f);
                input.CrouchHeld = nc.crouch;
                input.SprintHeld = nc.sprint;

                float dist = 0f;
                int guard = 0;
                while (dist < 10.0f && guard < 1200)
                {
                    yield return null;
                    guard++;
                    dist = Vector2.Distance(new Vector2(p0.x, p0.z), new Vector2(motor.transform.position.x, motor.transform.position.z));
                }
                input.Move = Vector2.zero;

                int expEvents = Mathf.FloorToInt(dist / nc.stride);
                sb.AppendLine($"  {nc.label,-6} 10m (actual={dist:F3}m): events={received.Count} expected~{dist / nc.stride:F2} (floor={expEvents}) | rad={nc.expRadius}m loud={nc.expLoud}");
                Assert.LessOrEqual(Mathf.Abs(received.Count - (dist / nc.stride)), 1.0f, $"{nc.label} event count outside +/-1 tolerance");
                Assert.Greater(received.Count, 0);
                int expectedSourceId = motor.gameObject.GetEntityId().GetHashCode();
                foreach (var e in received)
                {
                    Assert.AreEqual(TSF_SoundCategory.Footstep, e.Category);
                    Assert.AreEqual(nc.expRadius, e.Radius, 0.001f);
                    Assert.AreEqual(nc.expLoud, e.Loudness, 0.001f);
                    Assert.AreEqual(expectedSourceId, e.SourceObjectId);
                }
            }

            // 3. Subscribe / Unsubscribe / Clear API check
            TSF_SoundEventBus.Clear();
            Assert.AreEqual(0, TSF_SoundEventBus.SubscriberCount);
            int counterA = 0, counterB = 0;
            Action<TSF_SoundEvent> hA = _ => counterA++;
            Action<TSF_SoundEvent> hB = _ => counterB++;
            TSF_SoundEventBus.Subscribe(hA);
            TSF_SoundEventBus.Subscribe(hB);
            var ping = new TSF_SoundEvent(Vector3.zero, 0.4f, 5f, TSF_SoundCategory.Object, 1);
            TSF_SoundEventBus.Raise(in ping);
            TSF_SoundEventBus.Unsubscribe(hA);
            TSF_SoundEventBus.Raise(in ping);
            Assert.AreEqual(1, counterA);
            Assert.AreEqual(2, counterB);
            TSF_SoundEventBus.Clear();
            TSF_SoundEventBus.Raise(in ping);
            Assert.AreEqual(2, counterB);
            sb.AppendLine($"  Subscribe/Unsubscribe/Clear: counterA={counterA}, counterB={counterB}, postClearSubs={TSF_SoundEventBus.SubscriberCount}");

            // 4. Zero heap allocations per Raise measured via GC.GetAllocatedBytesForCurrentThread()
            _allocSinkCount = 0;
            TSF_SoundEventBus.Subscribe(StaticNoAllocSink);
            var warmEvt = new TSF_SoundEvent(Vector3.one, 0.5f, 6.0f, TSF_SoundCategory.Footstep, 42);
            for (int w = 0; w < 32; w++) TSF_SoundEventBus.Raise(in warmEvt); // warmup JIT

            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 10000; k++)
            {
                TSF_SoundEventBus.Raise(in warmEvt);
            }
            long bytesAfter = GC.GetAllocatedBytesForCurrentThread();
            long allocDelta = bytesAfter - bytesBefore;
            TSF_SoundEventBus.Clear();

            sb.AppendLine($"  Zero-alloc Raise check (GC.GetAllocatedBytesForCurrentThread over 10,000 calls): deltaBytes={allocDelta}, sinkHits={_allocSinkCount}");
            Assert.AreEqual(0L, allocDelta, $"Expected 0 bytes allocated per Raise, got {allocDelta} bytes over 10,000 calls!");

            UnityEngine.Object.DestroyImmediate(slab);
            WriteReport("U2a_Test06_Noise", sb.ToString());
        }

        private static int _allocSinkCount;
        private static void StaticNoAllocSink(TSF_SoundEvent e)
        {
            if (e.Radius >= 0f) _allocSinkCount++;
        }

        // =====================================================================
        // TEST 5(g): Look Pitch Clamp +-85, Yaw Wrap, Sensitivity & Invert-Y
        // =====================================================================
        [UnityTest]
        public IEnumerator U2a_Test07_Look_Controls()
        {
            yield return LoadPlayerScene();
            var (motor, look, noise, cursor, input) = AttachTestInput();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2a TEST07 (5g): LOOK PITCH CLAMP +-85, YAW WRAP, SENSITIVITY & INVERT-Y ===");

            input.ResetAll();
            look.Sensitivity = 0.15f;
            look.InvertY = false;
            look.SetOrientation(350f, 0f);
            yield return null;

            // Yaw wrap-around + -> >360 wraps to ~5 deg
            input.Look = new Vector2(100f, 0f); // +15 deg -> 365 -> 5 deg
            yield return null;
            float yawWrapPlus = look.YawDegrees;
            Assert.AreEqual(5.0f, yawWrapPlus, 0.05f);

            // Yaw wrap-around - -> <0 wraps to ~350 deg
            input.Look = new Vector2(-100f, 0f); // -15 deg -> 350 deg
            yield return null;
            float yawWrapMinus = look.YawDegrees;
            Assert.AreEqual(350.0f, yawWrapMinus, 0.05f);

            // Pitch up clamp (-85 deg) & down clamp (+85 deg)
            input.Look = new Vector2(0f, 2000f); // invertY=false: +Y delta decreases pitch -> clamped -85
            yield return null;
            float pitchMin = look.PitchDegrees;
            Assert.AreEqual(-85.0f, pitchMin, 0.01f);

            input.Look = new Vector2(0f, -4000f); // clamped +85
            yield return null;
            float pitchMax = look.PitchDegrees;
            Assert.AreEqual(85.0f, pitchMax, 0.01f);

            // Sensitivity scaling & Invert-Y
            look.SetOrientation(0f, 0f);
            look.Sensitivity = 0.30f;
            look.InvertY = true;
            input.Look = new Vector2(50f, 50f); // yaw=+15, pitch=+15 (inverted!)
            yield return null;
            float yawScaled = look.YawDegrees;
            float pitchInverted = look.PitchDegrees;
            Assert.AreEqual(15.0f, yawScaled, 0.05f);
            Assert.AreEqual(15.0f, pitchInverted, 0.05f);

            sb.AppendLine($"  yawWrap+= {yawWrapPlus:F2}deg | yawWrap-= {yawWrapMinus:F2}deg | pitchClamp=[{pitchMin:F2}, {pitchMax:F2}]deg | sens0.30+invertY: yaw={yawScaled:F2} pitch={pitchInverted:F2}");
            WriteReport("U2a_Test07_Look", sb.ToString());
        }

        // =====================================================================
        // TEST 5(h): Cursor Lock (Esc Releases, Left Click Recaptures)
        // =====================================================================
        [UnityTest]
        public IEnumerator U2a_Test08_CursorLock()
        {
            yield return LoadPlayerScene();
            var (motor, look, noise, cursor, input) = AttachTestInput();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2a TEST08 (5h): CURSOR LOCK (ESC RELEASES, LEFT CLICK RECAPTURES) ===");

            Assert.IsTrue(cursor.IsLocked, "Cursor should start locked");
            float yawInitial = look.YawDegrees;

            // Esc releases cursor lock; look stops responding while unlocked
            input.EscapePressed = true;
            yield return null;
            input.EscapePressed = false;
            bool lockedAfterEsc = cursor.IsLocked;
            CursorLockMode modeAfterEsc = Cursor.lockState;
            Assert.IsFalse(lockedAfterEsc, "Esc failed to release cursor lock");
            Assert.AreEqual(CursorLockMode.None, modeAfterEsc);

            input.Look = new Vector2(200f, 0f);
            yield return null;
            Assert.AreEqual(yawInitial, look.YawDegrees, 0.01f, "Look rotated while cursor unlocked!");
            input.Look = Vector2.zero;

            // Left-click recaptures lock; look responds again
            input.LeftClickPressed = true;
            yield return null;
            input.LeftClickPressed = false;
            bool lockedAfterClick = cursor.IsLocked;
            CursorLockMode modeAfterClick = Cursor.lockState;
            Assert.IsTrue(lockedAfterClick, "Left click failed to recapture cursor lock");

            input.Look = new Vector2(100f, 0f);
            yield return null;
            float yawDelta = Mathf.DeltaAngle(yawInitial, look.YawDegrees);
            Assert.AreEqual(15.0f, yawDelta, 0.1f, "Look failed to resume after recapture");

            sb.AppendLine($"  After Esc: IsLocked={lockedAfterEsc} lockState={modeAfterEsc} | After LeftClick: IsLocked={lockedAfterClick} lockState={modeAfterClick} | postRecaptureYawDelta={yawDelta:F2}deg");
            WriteReport("U2a_Test08_CursorLock", sb.ToString());
        }

        // =====================================================================
        // TEST 5(j): Scene Rig Cleanliness & Prefab Spec Check
        // =====================================================================
        [UnityTest]
        public IEnumerator U2a_Test09_Scene_And_Prefab_Integrity()
        {
            yield return LoadPlayerScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U2a TEST09 (5j): SCENE RIG CLEANLINESS & PREFAB CHECK ===");

            Assert.IsNull(GameObject.Find("TSF_PlayerRig"), "Old TSF_PlayerRig must be removed from TSF_U2a_PlayerTest");
            foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
            {
                Assert.AreNotEqual("TSF_TempWalker", mb.GetType().Name, "TSF_TempWalker must be removed from TSF_U2a_PlayerTest");
            }

            var player = GameObject.Find("TSF_Player");
            Assert.IsNotNull(player);
            var cc = player.GetComponent<CharacterController>();
            var motor = player.GetComponent<TSF_PlayerMotor>();
            var look = player.GetComponent<TSF_PlayerLook>();
            var noise = player.GetComponent<TSF_PlayerNoise>();
            var inputSys = player.GetComponent<TSF_InputSystemPlayerInput>();
            var cam = player.GetComponentInChildren<Camera>();

            Assert.AreEqual(0.35f, cc.radius, 0.001f);
            Assert.AreEqual(1.80f, cc.height, 0.001f);
            Assert.AreEqual(0.90f, cc.center.y, 0.001f);
            Assert.AreEqual(0.30f, cc.stepOffset, 0.001f);
            Assert.AreEqual(45.0f, cc.slopeLimit, 0.01f);
            Assert.AreEqual(0.08f, cc.skinWidth, 0.001f);
            Assert.IsNotNull(cam);
            Assert.AreEqual(1.62f, cam.transform.localPosition.y, 0.001f);
            Assert.AreEqual(0.05f, cam.nearClipPlane, 0.001f);
            Assert.IsTrue(cam.allowHDR);
            Assert.IsNotNull(inputSys.ActionsAsset, "TSF_InputSystemPlayerInput missing actionsAsset ref");
            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include).Length);

            sb.AppendLine($"  TSF_Player pos={VecStr(player.transform.position)} yaw={player.transform.eulerAngles.y:F1}deg | camLocalY={cam.transform.localPosition.y:F2}m HDR={cam.allowHDR} near={cam.nearClipPlane:F2}m | oldRigs=0 | lights=1");
            WriteReport("U2a_Test09_Prefab_Integrity", sb.ToString());
        }

        // Helpers
        private static IEnumerator WaitFrames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
        }

        private static IEnumerator DriveMotorToPoint(
            TSF_PlayerMotor motor, TSF_PlayerLook look, TSF_TestPlayerInput input,
            Vector3 target, float tolXZ, int maxFrames)
        {
            for (int f = 0; f < maxFrames; f++)
            {
                Vector3 pos = motor.transform.position;
                Vector2 toT = new Vector2(target.x - pos.x, target.z - pos.z);
                if (toT.magnitude <= tolXZ)
                {
                    input.Move = Vector2.zero;
                    yield return WaitFrames(3);
                    yield break;
                }
                float yaw = Mathf.Atan2(toT.x, toT.y) * Mathf.Rad2Deg;
                look.SetOrientation(yaw, 0f);
                input.Move = new Vector2(0f, 1f);
                input.SprintHeld = false;
                input.CrouchHeld = false;
                yield return null;
            }
            input.Move = Vector2.zero;
        }

        private static (float dist, string name) RaycastIgnoring(Vector3 origin, Vector3 dir, Transform selfRoot, float maxDist)
        {
            foreach (var h in Physics.RaycastAll(origin, dir, maxDist, ~0, QueryTriggerInteraction.Ignore).OrderBy(r => r.distance))
            {
                if (h.collider.transform != selfRoot && !h.collider.transform.IsChildOf(selfRoot))
                    return (h.distance, h.collider.name);
            }
            return (maxDist, "None");
        }

        private static string FormatLayerMask(LayerMask mask)
        {
            var names = new List<string>();
            for (int i = 0; i < 32; i++)
            {
                if ((mask.value & (1 << i)) != 0)
                {
                    string ln = LayerMask.LayerToName(i);
                    names.Add(string.IsNullOrEmpty(ln) ? $"Layer{i}" : $"{i}:{ln}");
                }
            }
            return string.Join(", ", names);
        }
    }
}
