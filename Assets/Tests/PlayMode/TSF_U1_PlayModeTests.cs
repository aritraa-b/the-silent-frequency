using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.PlayMode
{
    /// <summary>
    /// Unity U1b PlayMode test suite split into individually named verification tests.
    /// </summary>
    public class TSF_U1_PlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/TSF_U1_ImportTest.unity";
        private const string ReportDir = "/tmp/tsf_u1b_reports";

        private static string VecStr(Vector3 v) => $"({v.x:F4}, {v.y:F4}, {v.z:F4})";

        [OneTimeSetUp]
        public void InitReportDir()
        {
            Directory.CreateDirectory(ReportDir);
        }

        private static IEnumerator LoadTestScene()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene("TSF_U1_ImportTest", LoadSceneMode.Single);
#endif
            yield return null;
            yield return null;
        }

        private static void WriteReport(string testName, string body)
        {
            File.WriteAllText(Path.Combine(ReportDir, testName + ".txt"), body, Encoding.UTF8);
            Debug.Log(body);
        }

        private static float GetPorchDeckY(Collider porch, MeshRenderer doorFrame)
        {
            Vector3 probe = new Vector3(doorFrame.bounds.center.x, 1.50f, porch.bounds.center.z);
            Assert.IsTrue(porch.Raycast(new Ray(probe, Vector3.down), out RaycastHit hit, 3.0f), "Porch deck downward ray missed");
            return hit.point.y;
        }

        private static void DisableManualWalker(GameObject playerGo)
        {
            var walker = playerGo.GetComponent("TSF_TempWalker") as MonoBehaviour;
            if (walker != null) walker.enabled = false;
        }

        // =====================================================================
        // TEST 1: Scale, Bounds, Materials, and Collider Rules
        // =====================================================================
        [UnityTest]
        public IEnumerator Test01_Scale_And_Bounds()
        {
            yield return LoadTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== TEST01: SCALE, BOUNDS, MATERIALS & COLLIDER RULES ===");

            var expectedSizes = new (string name, Vector3 size)[]
            {
                ("TSF_Station_Walls", new Vector3(12.22f, 3.33f, 8.22f)),
                ("TSF_Terrain", new Vector3(100.00f, 6.2351f, 100.00f)),
                ("TSF_Station_Porch", new Vector3(6.24f, 2.76f, 2.00f)),
                ("TSF_Station_Stairs", new Vector3(2.36f, 0.41f, 1.25f)),
                ("TSF_Station_DoorFrame_Main", new Vector3(1.44f, 2.32f, 0.30f)),
                ("TSF_Station_Door_Main", new Vector3(1.30f, 2.22f, 0.20f)),
                ("TSF_Int_Floor_A", new Vector3(4.27f, 0.03f, 3.31f)),
                ("TSF_Int_Floor_B", new Vector3(7.86f, 0.03f, 4.21f)),
                ("TSF_Int_Floor_C", new Vector3(3.66f, 0.03f, 4.81f)),
                ("TSF_Int_Floor_D", new Vector3(3.59f, 0.03f, 3.31f)),
                ("TSF_Int_Floor_E", new Vector3(3.66f, 0.03f, 2.71f)),
                ("TSF_Int_Ceiling_A", new Vector3(4.27f, 0.04f, 3.31f)),
                ("TSF_Int_Ceiling_B", new Vector3(7.86f, 0.04f, 4.21f)),
                ("TSF_Int_Ceiling_C", new Vector3(3.66f, 0.04f, 4.81f)),
                ("TSF_Int_Ceiling_D", new Vector3(3.59f, 0.04f, 3.31f)),
                ("TSF_Int_Ceiling_E", new Vector3(3.66f, 0.04f, 2.71f)),
            };

            foreach (var item in expectedSizes)
            {
                var go = GameObject.Find(item.name);
                Assert.IsNotNull(go, $"Missing GameObject {item.name}");
                var mr = go.GetComponent<MeshRenderer>();
                Assert.IsNotNull(mr, $"Missing MeshRenderer on {item.name}");
                Vector3 sz = mr.bounds.size;
                Vector3 diff = sz - item.size;
                float maxErr = Mathf.Max(Mathf.Abs(diff.x), Mathf.Abs(diff.y), Mathf.Abs(diff.z));
                sb.AppendLine($"  {item.name}: size={VecStr(sz)} expected={VecStr(item.size)} maxErr={maxErr:F5}m");
                Assert.Less(maxErr, 0.002f, $"Size mismatch on {item.name}: got {sz}, expected {item.size}");
            }

            var doorMain = GameObject.Find("TSF_Station_Door_Main");
            int doorColCount = doorMain.GetComponents<Collider>().Length;
            sb.AppendLine($"  TSF_Station_Door_Main colliderCount={doorColCount}");
            Assert.AreEqual(0, doorColCount, "TSF_Station_Door_Main must remain without a collider");

            var terrainCol = GameObject.Find("TSF_Terrain").GetComponent<Collider>();
            Assert.IsNotNull(terrainCol, "TSF_Terrain missing Collider");
            bool tHit = terrainCol.Raycast(new Ray(new Vector3(0f, 10f, 5.5f), Vector3.down), out RaycastHit th, 20f);
            sb.AppendLine($"  TSF_Terrain downward ray at (0,10,5.5): hit={tHit} y={th.point.y:F4} normal={VecStr(th.normal)}");
            Assert.IsTrue(tHit && th.normal.y > 0.5f, "TSF_Terrain top surface must collide from above with +Y normal");

            int invalidMats = 0;
            foreach (var mr in UnityEngine.Object.FindObjectsByType<MeshRenderer>())
            {
                if (mr.sharedMaterials == null || mr.sharedMaterials.Length == 0 ||
                    mr.sharedMaterials.Any(m => m == null || m.name == "Default-Material" || !m.name.StartsWith("TSF_Mat_")))
                {
                    invalidMats++;
                    sb.AppendLine($"  INVALID_MAT on {mr.name}");
                }
            }
            sb.AppendLine($"  Invalid/unassigned MeshRenderers={invalidMats}");
            Assert.AreEqual(0, invalidMats, "All MeshRenderers must have valid TSF_Mat_* URP materials");

            WriteReport("Test01_Scale_And_Bounds", sb.ToString());
        }

        // =====================================================================
        // TEST 2: Exterior Route (6m south of porch -> terrain -> stairs -> porch -> entrance -> Room A)
        // =====================================================================
        [UnityTest]
        public IEnumerator Test02_Exterior_Route()
        {
            yield return LoadTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== TEST02: EXTERIOR ROUTE (6m SOUTH OF PORCH -> ROOM A) ===");

            var playerGo = GameObject.Find("TSF_PlayerRig");
            var cc = playerGo.GetComponent<CharacterController>();
            DisableManualWalker(playerGo);

            var terrain = GameObject.Find("TSF_Terrain").GetComponent<Collider>();
            var stairs = GameObject.Find("TSF_Station_Stairs").GetComponent<Collider>();
            var porch = GameObject.Find("TSF_Station_Porch").GetComponent<Collider>();
            var floorA = GameObject.Find("TSF_Int_Floor_A").GetComponent<Collider>();
            var doorFrame = GameObject.Find("TSF_Station_DoorFrame_Main").GetComponent<MeshRenderer>();

            float porchDeckY = GetPorchDeckY(porch, doorFrame);
            float porchSouthZ = porch.bounds.max.z; // south is +Z in Unity
            float spawnZ = porchSouthZ + 6.0f;
            float spawnX = doorFrame.bounds.center.x;

            Assert.IsTrue(terrain.Raycast(new Ray(new Vector3(spawnX, 20f, spawnZ), Vector3.down), out RaycastHit spawnHit, 40f),
                $"Terrain ray missed at ({spawnX}, {spawnZ})");
            Vector3 startPos = new Vector3(spawnX, spawnHit.point.y + 0.05f, spawnZ);
            TeleportCC(cc, startPos);
            yield return SettleFrames(cc, 20);

            sb.AppendLine($"  Spawn 6m south of porch (porchSouthZ={porchSouthZ:F4}): startGroundY={spawnHit.point.y:F4}, settledPos={VecStr(cc.transform.position)}, grounded={cc.isGrounded}");
            Assert.IsTrue(cc.isGrounded, "Controller failed to ground on terrain at spawn");

            Vector3 doorCenterXZ = new Vector3(doorFrame.bounds.center.x, floorA.bounds.max.y, doorFrame.bounds.center.z);
            Vector3 toInterior = new Vector3(floorA.bounds.center.x - porch.bounds.center.x, 0f, floorA.bounds.center.z - porch.bounds.center.z).normalized;

            var ySamples = new List<(float z, float y)>();
            var legs = new (string label, Vector3 target, bool recordStairs)[]
            {
                ("01_Terrain_6m_to_StairsBase", new Vector3(spawnX, spawnHit.point.y, stairs.bounds.max.z + 0.35f), false),
                ("02_Up_Stairs_to_Porch", new Vector3(spawnX, porchDeckY, porch.bounds.center.z), true),
                ("03_Porch_to_MainEntranceThreshold", doorCenterXZ - toInterior * 0.65f, false),
                ("04_MainEntrance_to_RoomA", new Vector3(floorA.bounds.center.x, floorA.bounds.max.y, floorA.bounds.center.z), false),
            };

            foreach (var leg in legs)
            {
                bool ok = false;
                Vector3 endPos = Vector3.zero;
                float errXZ = 0f;
                int frames = 0;
                string hitCol = "None";
                yield return WalkToTarget(cc, leg.target, 3.0f, 0.10f, 360, leg.recordStairs ? ySamples : null, (s, p, d, f, h) =>
                {
                    ok = s; endPos = p; errXZ = d; frames = f; hitCol = h;
                });
                sb.AppendLine($"  Leg {leg.label}: {(ok ? "PASS" : "FAIL")} target={VecStr(leg.target)} actual={VecStr(endPos)} errXZ={errXZ:F4}m frames={frames} grounded={cc.isGrounded} hit={hitCol}");
                Assert.IsTrue(ok && cc.isGrounded, $"Exterior leg {leg.label} failed: actual={VecStr(endPos)} errXZ={errXZ:F4}m grounded={cc.isGrounded} hit={hitCol}");
            }

            // Detect distinct Y levels & vertical step deltas along stair climb
            var plateaus = ExtractPlateaus(ySamples, cc.skinWidth);
            sb.AppendLine("  Observed stair climb ground levels (estimated groundY = posY - skinWidth):");
            float prevY = plateaus.Count > 0 ? plateaus[0].groundY : 0f;
            for (int i = 0; i < plateaus.Count; i++)
            {
                float dy = i == 0 ? 0f : plateaus[i].groundY - prevY;
                sb.AppendLine($"    Level[{i}]: z≈{plateaus[i].z:F3} groundY={plateaus[i].groundY:F4}m (stepΔ={dy:F4}m, samples={plateaus[i].count})");
                prevY = plateaus[i].groundY;
            }

            Assert.AreEqual(floorA.bounds.max.y, cc.transform.position.y - cc.skinWidth, 0.03f, "Should finish standing on Room A floor");
            WriteReport("Test02_Exterior_Route", sb.ToString());
        }

        // =====================================================================
        // TEST 3: Complete Interior Route Entered From Porch
        // =====================================================================
        [UnityTest]
        public IEnumerator Test03_Interior_Route_From_Porch()
        {
            yield return LoadTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== TEST03: COMPLETE INTERIOR ROUTE FROM PORCH ===");

            var playerGo = GameObject.Find("TSF_PlayerRig");
            var cc = playerGo.GetComponent<CharacterController>();
            DisableManualWalker(playerGo);

            var floorA = GameObject.Find("TSF_Int_Floor_A").GetComponent<Collider>();
            var floorB = GameObject.Find("TSF_Int_Floor_B").GetComponent<Collider>();
            var floorC = GameObject.Find("TSF_Int_Floor_C").GetComponent<Collider>();
            var floorD = GameObject.Find("TSF_Int_Floor_D").GetComponent<Collider>();
            var floorE = GameObject.Find("TSF_Int_Floor_E").GetComponent<Collider>();
            var porch = GameObject.Find("TSF_Station_Porch").GetComponent<Collider>();
            var doorFrame = GameObject.Find("TSF_Station_DoorFrame_Main").GetComponent<MeshRenderer>();

            var d1 = GameObject.Find("TSF_Int_DoorMarker_D1").transform.position;
            var d2 = GameObject.Find("TSF_Int_DoorMarker_D2").transform.position;
            var d3 = GameObject.Find("TSF_Int_DoorMarker_D3").transform.position;
            var d4 = GameObject.Find("TSF_Int_DoorMarker_D4").transform.position;
            var d5 = GameObject.Find("TSF_Int_DoorMarker_D5").transform.position;

            float porchDeckY = GetPorchDeckY(porch, doorFrame);
            Vector3 porchStart = new Vector3(doorFrame.bounds.center.x, porchDeckY + 0.05f, porch.bounds.center.z);
            TeleportCC(cc, porchStart);
            yield return SettleFrames(cc, 20);
            Assert.IsTrue(cc.isGrounded, "Failed to ground on porch start");

            Vector3 toInterior = new Vector3(floorA.bounds.center.x - porch.bounds.center.x, 0f, floorA.bounds.center.z - porch.bounds.center.z).normalized;
            Vector3 doorCenterXZ = new Vector3(doorFrame.bounds.center.x, floorA.bounds.max.y, doorFrame.bounds.center.z);

            Vector3 posA = new Vector3(floorA.bounds.center.x, floorA.bounds.max.y, floorA.bounds.center.z);
            Vector3 posB_Mid = new Vector3(floorB.bounds.center.x, floorB.bounds.max.y, floorB.bounds.center.z);
            Vector3 posC = new Vector3(floorC.bounds.center.x, floorC.bounds.max.y, floorC.bounds.center.z);
            Vector3 posD = new Vector3(floorD.bounds.center.x, floorD.bounds.max.y, floorD.bounds.center.z);
            Vector3 posE = new Vector3(floorE.bounds.center.x, floorE.bounds.max.y, floorE.bounds.center.z);

            Vector3 d1Dir = SnapCardinal(posC - posA);
            Vector3 d2Dir = SnapCardinal(posD - posA);
            Vector3 d3Dir = SnapCardinal(posB_Mid - posA);
            Vector3 d4Dir = SnapCardinal(posC - posB_Mid);
            Vector3 d5Dir = SnapCardinal(posE - posB_Mid);

            var routeSteps = new (string label, Vector3 target)[]
            {
                ("01_Porch_to_MainEntrance", doorCenterXZ - toInterior * 0.65f),
                ("02_MainEntrance_into_RoomA", doorCenterXZ + toInterior * 0.90f),
                ("03_RoomA_Center", posA),
                ("04_Approach_D1_A_side", d1 - d1Dir * 0.90f),
                ("05_Through_D1_into_C", d1 + d1Dir * 0.90f),
                ("06_RoomC_Center", posC),
                ("07_Back_Approach_D1_C_side", d1 + d1Dir * 0.90f),
                ("08_Back_Through_D1_into_A", d1 - d1Dir * 0.90f),
                ("09_RoomA_Center_Return", posA),
                ("10_Approach_D2_A_side", d2 - d2Dir * 0.90f),
                ("11_Through_D2_into_D", d2 + d2Dir * 0.90f),
                ("12_RoomD_Center", posD),
                ("13_Back_Approach_D2_D_side", d2 + d2Dir * 0.90f),
                ("14_Back_Through_D2_into_A", d2 - d2Dir * 0.90f),
                ("15_Approach_D3_A_side", d3 - d3Dir * 0.90f),
                ("16_Through_D3_into_B", d3 + d3Dir * 0.90f),
                ("17_RoomB_Approach_D4", d4 - d4Dir * 1.10f),
                ("18_Through_D4_into_C", d4 + d4Dir * 1.10f),
                ("19_Back_Through_D4_into_B_to_D5", d4 - d4Dir * 1.10f),
                ("20_RoomB_Approach_D5", d5 - d5Dir * 1.10f),
                ("21_Through_D5_into_E", d5 + d5Dir * 1.10f),
                ("22_RoomE_Center", posE),
                ("23_Back_Approach_D5_E_side", d5 + d5Dir * 1.10f),
                ("24_Back_Through_D5_into_B", d5 - d5Dir * 1.50f),
            };

            foreach (var step in routeSteps)
            {
                bool ok = false;
                Vector3 endPos = Vector3.zero;
                float errXZ = 0f;
                int frames = 0;
                string hitCol = "None";
                yield return WalkToTarget(cc, step.target, 3.5f, 0.12f, 240, null, (s, p, d, f, h) =>
                {
                    ok = s; endPos = p; errXZ = d; frames = f; hitCol = h;
                });
                sb.AppendLine($"  {step.label}: {(ok ? "PASS" : "FAIL")} pos={VecStr(endPos)} errXZ={errXZ:F4}m frames={frames} grounded={cc.isGrounded}");
                Assert.IsTrue(ok && cc.isGrounded && endPos.y > 0.40f && endPos.y < 0.70f,
                    $"Interior step {step.label} failed: pos={VecStr(endPos)} errXZ={errXZ:F4}m grounded={cc.isGrounded} hit={hitCol}");
            }

            WriteReport("Test03_Interior_Route_From_Porch", sb.ToString());
        }

        // =====================================================================
        // TEST 4: Door Clearances (0.35m Required + Side Free Widths; 0.50m Info Only)
        // =====================================================================
        [UnityTest]
        public IEnumerator Test04_Door_Clearances()
        {
            yield return LoadTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== TEST04: DOORWAY CLEARANCES (r=0.35 REQUIRED, r=0.50 INFO ONLY) ===");

            var floorA = GameObject.Find("TSF_Int_Floor_A").GetComponent<Collider>();
            var porch = GameObject.Find("TSF_Station_Porch").GetComponent<Collider>();
            var doorFrame = GameObject.Find("TSF_Station_DoorFrame_Main").GetComponent<MeshRenderer>();

            var d1 = GameObject.Find("TSF_Int_DoorMarker_D1").transform.position;
            var d2 = GameObject.Find("TSF_Int_DoorMarker_D2").transform.position;
            var d3 = GameObject.Find("TSF_Int_DoorMarker_D3").transform.position;
            var d4 = GameObject.Find("TSF_Int_DoorMarker_D4").transform.position;
            var d5 = GameObject.Find("TSF_Int_DoorMarker_D5").transform.position;

            Vector3 toInterior = new Vector3(floorA.bounds.center.x - porch.bounds.center.x, 0f, floorA.bounds.center.z - porch.bounds.center.z).normalized;
            Vector3 doorCenterXZ = new Vector3(doorFrame.bounds.center.x, floorA.bounds.max.y, doorFrame.bounds.center.z);

            var doors = new (string name, Vector3 pos, Vector3 axis, float expectedClear)[]
            {
                ("MainEntrance", doorCenterXZ, toInterior, 1.40f),
                ("D1", d1, GetDoorAxis("TSF_Int_Wall_P1_hdr_D1", Vector3.right), 1.00f),
                ("D2", d2, GetDoorAxis("TSF_Int_Wall_P2_hdr_D2", Vector3.right), 1.00f),
                ("D3", d3, GetDoorAxis("TSF_Int_Wall_P3_hdr_D3", Vector3.forward), 1.80f),
                ("D4", d4, GetDoorAxis("TSF_Int_Wall_P1_hdr_D4", Vector3.right), 0.90f),
                ("D5", d5, GetDoorAxis("TSF_Int_Wall_P1_hdr_D5", Vector3.right), 1.00f),
            };

            sb.AppendLine("  [REQUIRED] CapsuleCast radius=0.35m (diameter=0.70m):");
            foreach (var d in doors)
            {
                float r = 0.35f;
                float yBot = d.pos.y + 0.05f + r;
                float yTop = d.pos.y + 0.05f + 1.80f - r;
                Vector3 start = d.pos - d.axis * 1.20f;
                bool castHit = Physics.CapsuleCast(new Vector3(start.x, yBot, start.z), new Vector3(start.x, yTop, start.z), r, d.axis, out RaycastHit hitInfo, 2.40f, ~0, QueryTriggerInteraction.Ignore);
                Collider[] overlaps = Physics.OverlapCapsule(new Vector3(d.pos.x, yBot, d.pos.z), new Vector3(d.pos.x, yTop, d.pos.z), r, ~0, QueryTriggerInteraction.Ignore);

                // Measure exact clear distance from doorway centerline to each jamb collider along perpendicular axis
                Vector3 sideAxis = Vector3.Cross(Vector3.up, d.axis).normalized;
                Vector3 probeCenter = new Vector3(d.pos.x, d.pos.y + 1.00f, d.pos.z);
                float negHalfWidth = Physics.Raycast(probeCenter, -sideAxis, out RaycastHit negHit, 5.0f) ? negHit.distance : -1f;
                float posHalfWidth = Physics.Raycast(probeCenter, sideAxis, out RaycastHit posHit, 5.0f) ? posHit.distance : -1f;
                float negFreeSide = negHalfWidth >= 0f ? negHalfWidth - r : -1f;
                float posFreeSide = posHalfWidth >= 0f ? posHalfWidth - r : -1f;

                sb.AppendLine(
                    $"    {d.name}: Cast={(castHit ? "BLOCKED by " + hitInfo.collider.name : "CLEAR")} | Overlap={overlaps.Length} | MeasuredOpening={(negHalfWidth + posHalfWidth):F4}m (expected={d.expectedClear:F2}m) | FreeMarginWith_r0.35: -side={negFreeSide:F4}m ({negHit.collider?.name}), +side={posFreeSide:F4}m ({posHit.collider?.name})"
                );

                Assert.IsFalse(castHit, $"Required r=0.35m CapsuleCast failed at {d.name}: hit {hitInfo.collider?.name} at {VecStr(hitInfo.point)}");
                Assert.AreEqual(0, overlaps.Length, $"Required r=0.35m OverlapCapsule failed at {d.name}");
                Assert.Greater(negFreeSide, 0.05f, $"{d.name} -side free margin too tight");
                Assert.Greater(posFreeSide, 0.05f, $"{d.name} +side free margin too tight");
            }

            sb.AppendLine("  [INFORMATIONAL ONLY] CapsuleCast radius=0.50m (diameter=1.00m):");
            foreach (var d in doors)
            {
                float r = 0.50f;
                float yBot = d.pos.y + 0.05f + r;
                float yTop = d.pos.y + 0.05f + 1.80f - r;
                Vector3 start = d.pos - d.axis * 1.20f;
                bool castHit = Physics.CapsuleCast(new Vector3(start.x, yBot, start.z), new Vector3(start.x, yTop, start.z), r, d.axis, out RaycastHit hitInfo, 2.40f, ~0, QueryTriggerInteraction.Ignore);
                sb.AppendLine($"    {d.name} (expected={d.expectedClear:F2}m): {(castHit ? "BLOCKED by " + hitInfo.collider.name + $" dist={hitInfo.distance:F4}m" : "CLEAR")}");
            }

            WriteReport("Test04_Door_Clearances", sb.ToString());
        }

        // =====================================================================
        // TEST 5: Main Entrance Step Test (0.45 -> 0.49 at stepOffset 0.30 and 0.05)
        // =====================================================================
        [UnityTest]
        public IEnumerator Test05_Main_Entrance_Step()
        {
            yield return LoadTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== TEST05: MAIN ENTRANCE STEP TEST (0.45 -> 0.49) ===");

            var playerGo = GameObject.Find("TSF_PlayerRig");
            var cc = playerGo.GetComponent<CharacterController>();
            DisableManualWalker(playerGo);

            var floorA = GameObject.Find("TSF_Int_Floor_A").GetComponent<Collider>();
            var porch = GameObject.Find("TSF_Station_Porch").GetComponent<Collider>();
            var doorFrame = GameObject.Find("TSF_Station_DoorFrame_Main").GetComponent<MeshRenderer>();

            float porchDeckY = GetPorchDeckY(porch, doorFrame);
            Vector3 toInterior = new Vector3(floorA.bounds.center.x - porch.bounds.center.x, 0f, floorA.bounds.center.z - porch.bounds.center.z).normalized;
            Vector3 doorCenterXZ = new Vector3(doorFrame.bounds.center.x, floorA.bounds.max.y, doorFrame.bounds.center.z);

            foreach (float stepOff in new[] { 0.30f, 0.05f })
            {
                cc.stepOffset = stepOff;
                Vector3 startPos = doorCenterXZ - toInterior * 0.80f;
                startPos.y = porchDeckY + 0.15f;
                Vector3 endPosTarget = doorCenterXZ + toInterior * 0.80f;
                endPosTarget.y = floorA.bounds.max.y;

                TeleportCC(cc, startPos);
                yield return SettleFrames(cc, 20);
                float startY = cc.transform.position.y;
                Assert.IsTrue(cc.isGrounded, $"Not grounded on porch before step test stepOffset={stepOff:F2}");

                bool ok = false;
                Vector3 endPos = Vector3.zero;
                float errXZ = 0f;
                int frames = 0;
                string hitCol = "None";
                yield return WalkToTarget(cc, endPosTarget, 2.5f, 0.10f, 180, null, (s, p, d, f, h) =>
                {
                    ok = s; endPos = p; errXZ = d; frames = f; hitCol = h;
                });

                sb.AppendLine($"  stepOffset={stepOff:F2}m: {(ok ? "PASS" : "FAIL")} startY={startY:F4} (ground≈{startY - cc.skinWidth:F4}) -> endY={endPos.y:F4} (ground≈{endPos.y - cc.skinWidth:F4}) rise={endPos.y - startY:F4}m errXZ={errXZ:F4}m frames={frames} grounded={cc.isGrounded} hit={hitCol}");
                Assert.IsTrue(ok && cc.isGrounded, $"Main entrance step failed at stepOffset={stepOff:F2}m: pos={VecStr(endPos)} errXZ={errXZ:F4}m hit={hitCol}");
                Assert.AreEqual(0.04f, endPos.y - startY, 0.01f, $"Expected 0.04m rise across threshold at stepOffset={stepOff:F2}m");
            }

            WriteReport("Test05_Main_Entrance_Step", sb.ToString());
        }

        // =====================================================================
        // TEST 6: Headroom Across Rooms A-E (incl. Joists) and Doorways
        // =====================================================================
        [UnityTest]
        public IEnumerator Test06_Headroom()
        {
            yield return LoadTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== TEST06: HEADROOM CHECK (vs 1.80m CAPSULE) ===");

            var rooms = new (string name, Collider floor)[]
            {
                ("Room_A", GameObject.Find("TSF_Int_Floor_A").GetComponent<Collider>()),
                ("Room_B", GameObject.Find("TSF_Int_Floor_B").GetComponent<Collider>()),
                ("Room_C", GameObject.Find("TSF_Int_Floor_C").GetComponent<Collider>()),
                ("Room_D", GameObject.Find("TSF_Int_Floor_D").GetComponent<Collider>()),
                ("Room_E", GameObject.Find("TSF_Int_Floor_E").GetComponent<Collider>()),
            };

            foreach (var r in rooms)
            {
                Bounds b = r.floor.bounds;
                float floorTop = b.max.y;
                float minClearance = float.MaxValue;
                string lowestBlocker = "None";
                float ceilingHeadroom = float.NaN;

                for (int ix = 0; ix < 7; ix++)
                {
                    float tx = Mathf.Lerp(b.min.x + 0.30f, b.max.x - 0.30f, ix / 6.0f);
                    for (int iz = 0; iz < 7; iz++)
                    {
                        float tz = Mathf.Lerp(b.min.z + 0.30f, b.max.z - 0.30f, iz / 6.0f);
                        if (Physics.Raycast(new Vector3(tx, floorTop + 0.10f, tz), Vector3.up, out RaycastHit hit, 10f))
                        {
                            float h = hit.point.y - floorTop;
                            if (h < minClearance)
                            {
                                minClearance = h;
                                lowestBlocker = hit.collider.name;
                            }
                            if (hit.collider.name.Contains("Ceiling") && float.IsNaN(ceilingHeadroom))
                            {
                                ceilingHeadroom = h;
                            }
                        }
                    }
                }
                sb.AppendLine($"  {r.name}: floorY={floorTop:F4} minHeadroom={minClearance:F4}m ({lowestBlocker}) ceiling={ceilingHeadroom:F4}m marginAbove1.8m={minClearance - 1.80f:F4}m");
                Assert.Greater(minClearance, 1.80f, $"{r.name} minHeadroom <= 1.80m");
            }

            var doorFrame = GameObject.Find("TSF_Station_DoorFrame_Main").GetComponent<MeshRenderer>();
            var doorPoints = new (string name, Vector3 pos)[]
            {
                ("MainEntrance", new Vector3(doorFrame.bounds.center.x, 0.49f, doorFrame.bounds.center.z)),
                ("D1", GameObject.Find("TSF_Int_DoorMarker_D1").transform.position),
                ("D2", GameObject.Find("TSF_Int_DoorMarker_D2").transform.position),
                ("D3", GameObject.Find("TSF_Int_DoorMarker_D3").transform.position),
                ("D4", GameObject.Find("TSF_Int_DoorMarker_D4").transform.position),
                ("D5", GameObject.Find("TSF_Int_DoorMarker_D5").transform.position),
            };
            foreach (var dp in doorPoints)
            {
                Assert.IsTrue(Physics.Raycast(new Vector3(dp.pos.x, dp.pos.y + 0.10f, dp.pos.z), Vector3.up, out RaycastHit hit, 10f),
                    $"Upward ray missed at {dp.name}");
                float h = hit.point.y - dp.pos.y;
                sb.AppendLine($"  Doorway_{dp.name}: floorY={dp.pos.y:F4} headroom={h:F4}m ({hit.collider.name}) marginAbove1.8m={h - 1.80f:F4}m");
                Assert.Greater(h, 1.80f, $"Doorway {dp.name} headroom <= 1.80m");
            }

            WriteReport("Test06_Headroom", sb.ToString());
        }

        // =====================================================================
        // TEST 7: No-Fall-Through Settlement Check (8 Terrain points + Porch + Room A)
        // =====================================================================
        [UnityTest]
        public IEnumerator Test07_No_Fall_Through()
        {
            yield return LoadTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== TEST07: NO-FALL-THROUGH SETTLEMENT CHECK ===");

            var playerGo = GameObject.Find("TSF_PlayerRig");
            var cc = playerGo.GetComponent<CharacterController>();
            DisableManualWalker(playerGo);

            var terrain = GameObject.Find("TSF_Terrain").GetComponent<Collider>();
            var porch = GameObject.Find("TSF_Station_Porch").GetComponent<Collider>();
            var floorA = GameObject.Find("TSF_Int_Floor_A").GetComponent<Collider>();
            var doorFrame = GameObject.Find("TSF_Station_DoorFrame_Main").GetComponent<MeshRenderer>();

            var terrainPointsXZ = new (string label, float x, float z)[]
            {
                ("Terrain_01_SouthApproach6m", 0.0f, 5.5f),
                ("Terrain_02_WestClearPad", -8.0f, 0.0f),
                ("Terrain_03_EastClearPad", 8.0f, 0.0f),
                ("Terrain_04_NorthBehindCabin", 0.0f, -15.0f),
                ("Terrain_05_SouthSlope", -12.0f, 22.0f),
                ("Terrain_06_SouthEastHill", 20.0f, 18.0f),
                ("Terrain_07_NorthWestHill", -22.0f, -20.0f),
                ("Terrain_08_NorthEastHill", 24.0f, -24.0f),
            };

            foreach (var pt in terrainPointsXZ)
            {
                Assert.IsTrue(terrain.Raycast(new Ray(new Vector3(pt.x, 25f, pt.z), Vector3.down), out RaycastHit hit, 50f),
                    $"Terrain ray missed at {pt.label} ({pt.x}, {pt.z})");
                TeleportCC(cc, hit.point + Vector3.up * 0.15f);
                yield return SettleFrames(cc, 30);
                float restingY = cc.transform.position.y;
                float expectedRestY = hit.point.y + cc.skinWidth;
                float delta = restingY - hit.point.y;
                sb.AppendLine($"  {pt.label} ({pt.x:F1}, {pt.z:F1}): groundY={hit.point.y:F4} restingY={restingY:F4} delta={delta:F4}m grounded={cc.isGrounded} hitNormalY={hit.normal.y:F3}");
                Assert.IsTrue(cc.isGrounded, $"{pt.label} did not ground on terrain");
                Assert.AreEqual(expectedRestY, restingY, 0.05f, $"{pt.label} fell through or hovered unexpectedly");
            }

            // Porch deck check
            float porchDeckY = GetPorchDeckY(porch, doorFrame);
            TeleportCC(cc, new Vector3(doorFrame.bounds.center.x, porchDeckY + 0.15f, porch.bounds.center.z));
            yield return SettleFrames(cc, 30);
            sb.AppendLine($"  Porch_Deck: groundY={porchDeckY:F4} restingY={cc.transform.position.y:F4} delta={cc.transform.position.y - porchDeckY:F4}m grounded={cc.isGrounded}");
            Assert.IsTrue(cc.isGrounded, "Porch deck did not ground controller");
            Assert.AreEqual(porchDeckY + cc.skinWidth, cc.transform.position.y, 0.03f, "Porch resting Y mismatch");

            // Room A floor check
            float floorAY = floorA.bounds.max.y;
            TeleportCC(cc, new Vector3(floorA.bounds.center.x, floorAY + 0.15f, floorA.bounds.center.z));
            yield return SettleFrames(cc, 30);
            sb.AppendLine($"  RoomA_Floor: groundY={floorAY:F4} restingY={cc.transform.position.y:F4} delta={cc.transform.position.y - floorAY:F4}m grounded={cc.isGrounded}");
            Assert.IsTrue(cc.isGrounded, "Room A floor did not ground controller");
            Assert.AreEqual(floorAY + cc.skinWidth, cc.transform.position.y, 0.03f, "Room A resting Y mismatch");

            WriteReport("Test07_No_Fall_Through", sb.ToString());
        }

        // =====================================================================
        // Helpers
        // =====================================================================
        private static Vector3 GetDoorAxis(string headerObjName, Vector3 fallback)
        {
            var go = GameObject.Find(headerObjName);
            if (go == null) return fallback;
            var mr = go.GetComponent<MeshRenderer>();
            if (mr == null) return fallback;
            Vector3 sz = mr.bounds.size;
            return sz.x < sz.z ? Vector3.right : Vector3.forward;
        }

        private static Vector3 SnapCardinal(Vector3 v)
        {
            v.y = 0f;
            if (Mathf.Abs(v.x) >= Mathf.Abs(v.z))
                return new Vector3(Mathf.Sign(v.x), 0f, 0f);
            return new Vector3(0f, 0f, Mathf.Sign(v.z));
        }

        private static void TeleportCC(CharacterController cc, Vector3 pos)
        {
            cc.enabled = false;
            cc.transform.position = pos;
            Physics.SyncTransforms();
            cc.enabled = true;
        }

        private static IEnumerator SettleFrames(CharacterController cc, int frames)
        {
            float dt = 1f / 60f;
            float vy = 0f;
            for (int i = 0; i < frames; i++)
            {
                vy = cc.isGrounded ? -0.5f : vy - 9.81f * dt;
                cc.Move(new Vector3(0f, vy * dt, 0f));
                yield return null;
            }
        }

        private class HitTracker : MonoBehaviour
        {
            public string LastColliderName = "None";
            private void OnControllerColliderHit(ControllerColliderHit hit)
            {
                if (hit.normal.y < 0.5f && hit.collider != null)
                {
                    LastColliderName = hit.collider.name + "@" + hit.point.ToString("F3");
                }
            }
        }

        private static IEnumerator WalkToTarget(
            CharacterController cc,
            Vector3 target,
            float speed,
            float toleranceXZ,
            int maxFrames,
            List<(float z, float y)> sampleRecorder,
            Action<bool, Vector3, float, int, string> onDone)
        {
            var tracker = cc.GetComponent<HitTracker>();
            if (tracker == null) tracker = cc.gameObject.AddComponent<HitTracker>();
            tracker.LastColliderName = "None";

            float dt = 1f / 60f;
            float vy = 0f;
            int frame = 0;
            for (; frame < maxFrames; frame++)
            {
                Vector3 pos = cc.transform.position;
                if (sampleRecorder != null)
                {
                    sampleRecorder.Add((pos.z, pos.y));
                }

                Vector3 toTarget = new Vector3(target.x - pos.x, 0f, target.z - pos.z);
                float distXZ = toTarget.magnitude;
                if (distXZ <= toleranceXZ)
                {
                    onDone(true, pos, distXZ, frame, tracker.LastColliderName);
                    yield break;
                }

                Vector3 dir = toTarget / distXZ;
                float step = Mathf.Min(speed * dt, distXZ);
                Vector3 horiz = dir * step;
                vy = cc.isGrounded ? -0.5f : vy - 9.81f * dt;
                cc.Move(new Vector3(horiz.x, vy * dt, horiz.z));
                yield return null;
            }

            Vector3 finalPos = cc.transform.position;
            float finalDist = new Vector2(target.x - finalPos.x, target.z - finalPos.z).magnitude;
            onDone(finalDist <= toleranceXZ, finalPos, finalDist, frame, tracker.LastColliderName);
        }

        private static List<(float z, float groundY, int count)> ExtractPlateaus(List<(float z, float y)> samples, float skinWidth)
        {
            var result = new List<(float z, float groundY, int count)>();
            if (samples.Count == 0) return result;

            float sumZ = 0f;
            float anchorG = samples[0].y - skinWidth;
            float sumG = 0f;
            int cnt = 0;
            foreach (var s in samples)
            {
                float g = s.y - skinWidth;
                if (Mathf.Abs(g - anchorG) > 0.03f)
                {
                    result.Add((sumZ / cnt, sumG / cnt, cnt));
                    anchorG = g;
                    sumZ = s.z;
                    sumG = g;
                    cnt = 1;
                }
                else
                {
                    sumZ += s.z;
                    sumG += g;
                    cnt++;
                }
            }
            if (cnt > 0)
            {
                result.Add((sumZ / cnt, sumG / cnt, cnt));
            }
            return result;
        }
    }
}
