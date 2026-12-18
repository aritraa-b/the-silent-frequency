using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using TSF.Doors;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.PlayMode
{
    /// <summary>
    /// Unity U1c PlayMode verification suite for TSF_U1c_DoorTest.unity:
    /// tests hinge accuracy, bounds, closed-door blocking, open-door passage & side margins,
    /// main door 0..90 deg sweep, and regression of exterior/interior routes + entrance step.
    /// </summary>
    public class TSF_U1c_PlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/TSF_U1c_DoorTest.unity";
        private const string ManifestRelativePath = "BlenderProject/exports/tsf_u1c_manifest.json";
        private const string ReportDir = "/tmp/tsf_u1c_reports";

        [Serializable]
        private class ObjEntry
        {
            public string name;
            public string collection;
            public string parent;
            public string[] materials;
            public int polys;
            public int tris;
            public float[] blender_location;
            public float[] blender_bbox_min;
            public float[] blender_bbox_max;
            public float[] blender_size;
        }

        [Serializable]
        private class PivotEntry
        {
            public string leaf_name;
            public string door_id;
            public bool is_locked;
            public float[] blender_hinge;
            public float blender_open_rot_z_deg;
            public float unity_open_angle;
            public float[] closed_bbox_min;
            public float[] closed_bbox_max;
            public float[] open_bbox_min;
            public float[] open_bbox_max;
        }

        [Serializable]
        private class Manifest
        {
            public ObjEntry[] objects;
            public PivotEntry[] door_pivots;
        }

        private static Manifest LoadManifest()
        {
            string p = Path.Combine(Directory.GetCurrentDirectory(), ManifestRelativePath);
            return JsonUtility.FromJson<Manifest>(File.ReadAllText(p, Encoding.UTF8));
        }

        private static Vector3 BlenderToUnityPoint(float[] b) => new Vector3(-b[0], b[2], -b[1]);

        private static Bounds BlenderToUnityBounds(float[] bmin, float[] bmax)
        {
            Vector3 p0 = BlenderToUnityPoint(bmin);
            Vector3 p1 = BlenderToUnityPoint(bmax);
            Vector3 min = Vector3.Min(p0, p1);
            Vector3 max = Vector3.Max(p0, p1);
            var b = new Bounds();
            b.SetMinMax(min, max);
            return b;
        }

        private static string VecStr(Vector3 v) => $"({v.x:F4}, {v.y:F4}, {v.z:F4})";

        [OneTimeSetUp]
        public void InitReportDir()
        {
            Directory.CreateDirectory(ReportDir);
        }

        private static IEnumerator LoadDoorTestScene()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene("TSF_U1c_DoorTest", LoadSceneMode.Single);
#endif
            yield return null;
            yield return null;
        }

        private static void WriteReport(string testName, string content)
        {
            File.WriteAllText(Path.Combine(ReportDir, testName + ".txt"), content, Encoding.UTF8);
            Debug.Log(content);
        }

        private static void DisableManualWalker(GameObject playerGo)
        {
            var w = playerGo.GetComponent("TSF_TempWalker") as MonoBehaviour;
            if (w != null) w.enabled = false;
        }

        private static float GetPorchDeckY(Collider porch, MeshRenderer doorFrame)
        {
            Vector3 probe = new Vector3(doorFrame.bounds.center.x, 1.50f, porch.bounds.center.z);
            Assert.IsTrue(porch.Raycast(new Ray(probe, Vector3.down), out RaycastHit hit, 3.0f), "Porch deck downward ray missed");
            return hit.point.y;
        }

        private static void ForceAllDoorsOpen(bool open)
        {
            foreach (var door in UnityEngine.Object.FindObjectsByType<TSF_Door>())
            {
                if (open)
                {
                    if (!door.SetOpen(true, instant: true))
                    {
                        // D5 is locked in gameplay; rotate pivot directly for open-path geometry testing
                        door.HingePivot.localEulerAngles = new Vector3(0f, door.OpenAngle, 0f);
                    }
                }
                else
                {
                    door.SetOpen(false, instant: true);
                    door.HingePivot.localEulerAngles = new Vector3(0f, door.ClosedAngle, 0f);
                }
            }
            Physics.SyncTransforms();
        }

        // =====================================================================
        // TEST 1: Hinge Accuracy & Open-Pose Bounds (+ D5 Lock Check)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1c_Test01_Hinge_Accuracy()
        {
            yield return LoadDoorTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1c TEST01: HINGE ACCURACY & OPEN-POSE BOUNDS ===");
            Manifest manifest = LoadManifest();

            var doors = UnityEngine.Object.FindObjectsByType<TSF_Door>().ToDictionary(
                d => d.GetComponentInChildren<MeshRenderer>().gameObject.name,
                d => d
            );

            foreach (PivotEntry pe in manifest.door_pivots)
            {
                Assert.IsTrue(doors.TryGetValue(pe.leaf_name, out TSF_Door door), $"Missing TSF_Door for {pe.leaf_name}");
                Vector3 expectedHinge = BlenderToUnityPoint(pe.blender_hinge);
                Vector3 actualHinge = door.HingePivot.position;
                float hingeErr = Vector3.Distance(expectedHinge, actualHinge);

                if (pe.is_locked)
                {
                    Assert.IsTrue(door.IsLocked, "D5 must have isLocked = true");
                    Assert.IsFalse(door.SetOpen(true, instant: true), "Locked D5 SetOpen(true) must return false");
                    door.HingePivot.localEulerAngles = new Vector3(0f, door.OpenAngle, 0f);
                    Physics.SyncTransforms();
                }
                else
                {
                    Assert.IsTrue(door.SetOpen(true, instant: true), $"Unlocked door {pe.leaf_name} failed SetOpen(true)");
                }

                Bounds expectedOpen = BlenderToUnityBounds(pe.open_bbox_min, pe.open_bbox_max);
                Bounds actualOpen = GameObject.Find(pe.leaf_name).GetComponent<MeshRenderer>().bounds;
                float minErr = Vector3.Distance(expectedOpen.min, actualOpen.min);
                float maxErr = Vector3.Distance(expectedOpen.max, actualOpen.max);
                float boundsErr = Mathf.Max(minErr, maxErr);

                sb.AppendLine(
                    $"  {pe.leaf_name} (angle={door.OpenAngle:+0.##;-0.##;0}deg locked={door.IsLocked}): hingePos={VecStr(actualHinge)} expected={VecStr(expectedHinge)} hingeErr={hingeErr:F5}m | openMin={VecStr(actualOpen.min)} openMax={VecStr(actualOpen.max)} expectedOpen=({VecStr(expectedOpen.min)}..{VecStr(expectedOpen.max)}) openErr={boundsErr:F5}m"
                );
                Assert.LessOrEqual(hingeErr, 0.01f, $"{pe.leaf_name} hinge error {hingeErr:F5}m > 0.01m");
                Assert.LessOrEqual(boundsErr, 0.01f, $"{pe.leaf_name} open bounds error {boundsErr:F5}m > 0.01m");
            }

            WriteReport("U1c_Test01_Hinge_Accuracy", sb.ToString());
        }

        // =====================================================================
        // TEST 2: Scale, Bounds, Materials & Colliders of All New Phase 4.3 Objects
        // =====================================================================
        [UnityTest]
        public IEnumerator U1c_Test02_Scale_And_Bounds()
        {
            yield return LoadDoorTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1c TEST02: SCALE, BOUNDS, MATERIALS & COLLIDERS (41 NEW OBJECTS) ===");
            Manifest manifest = LoadManifest();
            Assert.AreEqual(41, manifest.objects.Length, "Expected 41 new Phase 4.3 objects in manifest");

            foreach (ObjEntry entry in manifest.objects)
            {
                GameObject go = GameObject.Find(entry.name);
                Assert.IsNotNull(go, $"Missing object {entry.name}");
                var mr = go.GetComponent<MeshRenderer>();
                Assert.IsNotNull(mr, $"Missing MeshRenderer on {entry.name}");

                Bounds expectedB = BlenderToUnityBounds(entry.blender_bbox_min, entry.blender_bbox_max);
                Bounds actualB = mr.bounds;
                float sizeErr = Mathf.Max(
                    Mathf.Abs(actualB.size.x - expectedB.size.x),
                    Mathf.Abs(actualB.size.y - expectedB.size.y),
                    Mathf.Abs(actualB.size.z - expectedB.size.z)
                );
                float posErr = Vector3.Distance(actualB.center, expectedB.center);

                Assert.IsFalse(mr.sharedMaterials.Any(m => m == null || m.name == "Default-Material" || !m.name.StartsWith("TSF_Mat_")),
                    $"Invalid material on {entry.name}");

                bool isLeaf = entry.name.Contains("_Leaf");
                int colCount = go.GetComponents<Collider>().Length;
                if (isLeaf)
                {
                    Assert.AreEqual(1, colCount, $"Leaf {entry.name} must have 1 BoxCollider");
                    Assert.IsNotNull(go.GetComponent<BoxCollider>(), $"Leaf {entry.name} must use BoxCollider");
                }
                else
                {
                    Assert.AreEqual(0, colCount, $"Non-leaf {entry.name} must have 0 colliders");
                }

                sb.AppendLine($"  {entry.name}: size={VecStr(actualB.size)} sizeErr={sizeErr:F5}m posErr={posErr:F5}m cols={colCount} mats=[{string.Join(",", mr.sharedMaterials.Select(m => m.name))}]");
                Assert.Less(sizeErr, 0.002f, $"Size mismatch on {entry.name}");
                Assert.Less(posErr, 0.002f, $"Center mismatch on {entry.name}");
            }

            WriteReport("U1c_Test02_Scale_And_Bounds", sb.ToString());
        }

        // =====================================================================
        // TEST 3: Closed Doors Block CharacterController (radius 0.35m from BOTH sides)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1c_Test03_Closed_Doors_Block()
        {
            yield return LoadDoorTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1c TEST03: CLOSED DOORS BLOCK (r=0.35m BOTH SIDES) ===");

            var playerGo = GameObject.Find("TSF_PlayerRig");
            var cc = playerGo.GetComponent<CharacterController>();
            DisableManualWalker(playerGo);
            ForceAllDoorsOpen(false);

            var floorA = GameObject.Find("TSF_Int_Floor_A").GetComponent<Collider>();
            var floorB = GameObject.Find("TSF_Int_Floor_B").GetComponent<Collider>();
            var floorC = GameObject.Find("TSF_Int_Floor_C").GetComponent<Collider>();
            var floorD = GameObject.Find("TSF_Int_Floor_D").GetComponent<Collider>();
            var floorE = GameObject.Find("TSF_Int_Floor_E").GetComponent<Collider>();
            var porch = GameObject.Find("TSF_Station_Porch").GetComponent<Collider>();
            var doorFrame = GameObject.Find("TSF_Station_DoorFrame_Main").GetComponent<MeshRenderer>();

            Vector3 doorMainCenter = new Vector3(doorFrame.bounds.center.x, floorA.bounds.max.y, doorFrame.bounds.center.z);
            Vector3 toInt = SnapCardinal(floorA.bounds.center - porch.bounds.center);

            var d1 = GameObject.Find("TSF_Int_DoorMarker_D1").transform.position;
            var d2 = GameObject.Find("TSF_Int_DoorMarker_D2").transform.position;
            var d3 = GameObject.Find("TSF_Int_DoorMarker_D3").transform.position;
            var d4 = GameObject.Find("TSF_Int_DoorMarker_D4").transform.position;
            var d5 = GameObject.Find("TSF_Int_DoorMarker_D5").transform.position;

            var checks = new (string door, Vector3 center, Vector3 dirAB, float startOffsetY)[]
            {
                ("Main", doorMainCenter, toInt, 0.45f),
                ("D1", d1, SnapCardinal(floorC.bounds.center - floorA.bounds.center), 0.49f),
                ("D2", d2, SnapCardinal(floorD.bounds.center - floorA.bounds.center), 0.49f),
                ("D3", d3, SnapCardinal(floorB.bounds.center - floorA.bounds.center), 0.49f),
                ("D4", d4, SnapCardinal(floorC.bounds.center - floorB.bounds.center), 0.49f),
                ("D5", d5, SnapCardinal(floorE.bounds.center - floorB.bounds.center), 0.49f),
            };

            foreach (var c in checks)
            {
                foreach (int sign in new[] { 1, -1 })
                {
                    Vector3 axis = c.dirAB * sign;
                    Vector3 start = c.center - axis * 0.90f;
                    start.y = (c.door == "Main" && sign == 1 ? 0.45f : 0.49f) + 0.12f;
                    Vector3 target = c.center + axis * 0.90f;

                    TeleportCC(cc, start);
                    yield return SettleFrames(cc, 15);
                    bool reached = false;
                    Vector3 finalPos = Vector3.zero;
                    float distLeft = 0f;
                    string hitCol = "None";
                    yield return WalkToTarget(cc, target, 3.0f, 0.25f, 90, (ok, fp, d, f, h) =>
                    {
                        reached = ok; finalPos = fp; distLeft = d; hitCol = h;
                    });

                    string dirLabel = sign > 0 ? "A->B" : "B->A";
                    sb.AppendLine($"  {c.door} ({dirLabel}): blocked={!reached} stoppedAt={VecStr(finalPos)} distToTarget={distLeft:F4}m hit={hitCol}");
                    Assert.IsFalse(reached, $"Closed door {c.door} ({dirLabel}) allowed r=0.35m CharacterController through!");
                    Assert.IsTrue(hitCol.Contains("Leaf") || hitCol.Contains("Door_Main"), $"Closed door {c.door} ({dirLabel}) stopped by unexpected collider: {hitCol}");
                }
            }

            WriteReport("U1c_Test03_Closed_Doors_Block", sb.ToString());
        }

        // =====================================================================
        // TEST 4: Open Doors Pass + Side Margins + Free Width Beside Open Leaf
        // =====================================================================
        [UnityTest]
        public IEnumerator U1c_Test04_Open_Doors_Pass()
        {
            yield return LoadDoorTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1c TEST04: OPEN DOORS PASS (r=0.35m) & OPEN-LEAF CLEAR WIDTHS ===");
            ForceAllDoorsOpen(true);

            var floorA = GameObject.Find("TSF_Int_Floor_A").GetComponent<Collider>();
            var floorB = GameObject.Find("TSF_Int_Floor_B").GetComponent<Collider>();
            var floorC = GameObject.Find("TSF_Int_Floor_C").GetComponent<Collider>();
            var floorD = GameObject.Find("TSF_Int_Floor_D").GetComponent<Collider>();
            var floorE = GameObject.Find("TSF_Int_Floor_E").GetComponent<Collider>();
            var porch = GameObject.Find("TSF_Station_Porch").GetComponent<Collider>();
            var doorFrame = GameObject.Find("TSF_Station_DoorFrame_Main").GetComponent<MeshRenderer>();

            Vector3 toInt = SnapCardinal(floorA.bounds.center - porch.bounds.center);
            Vector3 doorMainCenter = new Vector3(doorFrame.bounds.center.x, floorA.bounds.max.y, doorFrame.bounds.center.z);

            var d1 = GameObject.Find("TSF_Int_DoorMarker_D1").transform.position;
            var d2 = GameObject.Find("TSF_Int_DoorMarker_D2").transform.position;
            var d3 = GameObject.Find("TSF_Int_DoorMarker_D3").transform.position;
            var d4 = GameObject.Find("TSF_Int_DoorMarker_D4").transform.position;
            var d5 = GameObject.Find("TSF_Int_DoorMarker_D5").transform.position;

            var doors = new (string name, Vector3 pos, Vector3 axis, string leafName)[]
            {
                ("Main", doorMainCenter, toInt, "TSF_Station_Door_Main"),
                ("D1", d1, SnapCardinal(floorC.bounds.center - floorA.bounds.center), "TSF_Prop_Door_Interior_D1_Leaf"),
                ("D2", d2, SnapCardinal(floorD.bounds.center - floorA.bounds.center), "TSF_Prop_Door_Interior_D2_Leaf"),
                ("D3", d3, SnapCardinal(floorB.bounds.center - floorA.bounds.center), "TSF_Prop_Door_Interior_D3_LeafL"),
                ("D4", d4, SnapCardinal(floorC.bounds.center - floorB.bounds.center), "TSF_Prop_Door_Interior_D4_Leaf"),
                ("D5", d5, SnapCardinal(floorE.bounds.center - floorB.bounds.center), "TSF_Prop_Door_Interior_D5_Leaf"),
            };

            foreach (var d in doors)
            {
                float r = 0.35f;
                float yBot = d.pos.y + 0.05f + r;
                float yTop = d.pos.y + 0.05f + 1.80f - r;
                Vector3 start = d.pos - d.axis * 1.40f;
                bool hit = Physics.CapsuleCast(new Vector3(start.x, yBot, start.z), new Vector3(start.x, yTop, start.z), r, d.axis, out RaycastHit hitInfo, 2.80f, ~0, QueryTriggerInteraction.Ignore);

                // Side clearance inside doorway opening
                Vector3 sideAxis = Vector3.Cross(Vector3.up, d.axis).normalized;
                Vector3 probeCenter = new Vector3(d.pos.x, d.pos.y + 1.00f, d.pos.z);
                float negDist = Physics.Raycast(probeCenter, -sideAxis, out RaycastHit negHit, 5.0f) ? negHit.distance : -1f;
                float posDist = Physics.Raycast(probeCenter, sideAxis, out RaycastHit posHit, 5.0f) ? posHit.distance : -1f;

                // Measure free width beside the open leaf (from inside face of open leaf across room/opening)
                Bounds leafB = GameObject.Find(d.leafName).GetComponent<MeshRenderer>().bounds;
                string besideInfo;
                if (d.name == "D3")
                {
                    Bounds leafRB = GameObject.Find("TSF_Prop_Door_Interior_D3_LeafR").GetComponent<MeshRenderer>().bounds;
                    float gapBetween = leafB.min.x - leafRB.max.x; // Unity X is negated: LeafL (+X) vs LeafR (-X)
                    besideInfo = $"betweenLeaves={gapBetween:F4}m";
                    Assert.GreaterOrEqual(gapBetween, 0.70f);
                }
                else if (d.name == "Main")
                {
                    // Inside doorway opening from open leaf inner face (leafB.min.x = +0.56) to opposite jamb (-0.70)
                    float clearInOpening = leafB.min.x - (-0.70f);
                    float toPorchEdge = porch.bounds.max.z - leafB.max.z;
                    besideInfo = $"clearInOpeningBesideOpenLeaf={clearInOpening:F4}m, toPorchSouthEdge={toPorchEdge:F4}m";
                    Assert.GreaterOrEqual(clearInOpening, 0.70f);
                }
                else
                {
                    // Raycast perpendicular to open leaf inside its swing room (toward nearest parallel wall/door)
                    Vector3 leafFaceCenter = leafB.center;
                    Vector3 awayDir = d.name == "D4" ? Vector3.back : (d.name == "D5" ? Vector3.forward : Vector3.back);
                    float offsetFromLeaf = (d.name == "D5") ? leafFaceCenter.z - leafB.min.z : leafB.max.z - leafFaceCenter.z;
                    // For D1/D2 (swung open at Z = -3.91..-3.95), cast -Z (into room north) & -X/+X (across room)
                    float besideWall = Physics.Raycast(new Vector3(leafFaceCenter.x, 1.0f, leafFaceCenter.z), awayDir, out RaycastHit bHit, 10f)
                        ? bHit.distance - Mathf.Abs(leafB.extents.z)
                        : -1f;
                    // Also check distance directly across the room past open leaf tip toward adjacent wall/partition
                    float tipToOppositeWall = Physics.Raycast(
                        new Vector3(leafFaceCenter.x, 1.0f, leafFaceCenter.z),
                        (d.name == "D1" ? Vector3.right : Vector3.left),
                        out RaycastHit tHit, 10f) ? tHit.distance - leafB.extents.x : -1f;
                    // Also check D4 opening clear width directly beside the open leaf:
                    float openDoorwayLeftWidth = Mathf.Min(negDist, posDist) * 2f;
                    if (d.name == "D4" || d.name == "D5" || d.name == "D1" || d.name == "D2")
                    {
                        float clearAlongsideOpening = (d.name == "D4")
                            ? (Mathf.Abs(leafB.max.z - d.pos.z) < 1f ? d4OpenClear(d.pos, leafB) : besideWall)
                            : besideWall;
                        besideInfo = $"besideLeafInRoom={clearAlongsideOpening:F4}m (hit={bHit.collider?.name}), pastTipToWall={tipToOppositeWall:F4}m";
                    }
                    else
                    {
                        besideInfo = $"besideLeafInRoom={besideWall:F4}m";
                    }
                }

                sb.AppendLine(
                    $"  {d.name}: CapsuleCast(r=0.35)={(hit ? "BLOCKED by " + hitInfo.collider.name : "CLEAR")} | DoorwayFreeMargin: -side={negDist - r:F4}m ({negHit.collider?.name}), +side={posDist - r:F4}m ({posHit.collider?.name}) | {besideInfo}"
                );
                Assert.IsFalse(hit, $"Open door {d.name} still blocked r=0.35m capsule: {hitInfo.collider?.name}");
            }

            WriteReport("U1c_Test04_Open_Doors_Pass", sb.ToString());
        }

        private static float d4OpenClear(Vector3 dPos, Bounds leafB)
        {
            // D4 swings -X into Room B, hinge at South Z=-6.40 (open leaf Z ∈ [-6.44, -6.40])
            // Clear path inside doorway north of leaf edge to D4 north jamb (Z = -7.29) = |-7.29 - (-6.44)| = 0.85m
            return Mathf.Abs(-7.29f - leafB.min.z);
        }

        // =====================================================================
        // TEST 5: Main Door Sweep (0..90 deg in 15 deg steps)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1c_Test05_Main_Door_Sweep()
        {
            yield return LoadDoorTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1c TEST05: MAIN DOOR SWEEP (0 TO 90 DEG IN 15 DEG STEPS) ===");

            var mainDoorGo = GameObject.Find("TSF_Station_Door_Main");
            var doorComp = GameObject.Find("TSF_Door_Main_Pivot").GetComponent<TSF_Door>();
            var mainCol = mainDoorGo.GetComponent<BoxCollider>();
            var frameMr = GameObject.Find("TSF_Station_DoorFrame_Main").GetComponent<MeshRenderer>();
            var porchMr = GameObject.Find("TSF_Station_Porch").GetComponent<MeshRenderer>();
            var stairsMr = GameObject.Find("TSF_Station_Stairs").GetComponent<MeshRenderer>();
            var wallsMr = GameObject.Find("TSF_Station_Walls").GetComponent<MeshRenderer>();

            // Build exact porch deck surface bounds (Y <= 0.45m) and solid U-frame components (jambs + header, NOT the hollow opening!)
            var porchDeckB = MinMaxB(new Vector3(porchMr.bounds.min.x, 0.38f, porchMr.bounds.min.z), new Vector3(porchMr.bounds.max.x, 0.45f, porchMr.bounds.max.z));
            var frameParts = new Bounds[]
            {
                MinMaxB(new Vector3(0.64f, 0.45f, -2.77f), new Vector3(0.72f, 2.77f, -2.47f)),   // West jamb
                MinMaxB(new Vector3(-0.72f, 0.45f, -2.77f), new Vector3(-0.64f, 2.77f, -2.47f)), // East jamb
                MinMaxB(new Vector3(-0.72f, 2.67f, -2.77f), new Vector3(0.72f, 2.77f, -2.47f)),  // Header lintel
            };

            // Cut trim bar bounds in Unity coords: Blender X=[-6.06,-0.72],[0.72,6.06], Y=[2.45,2.54], Z=[0.45..0.57 & 1.27..1.35]
            var trimBars = new (string name, Bounds b)[]
            {
                ("WestLowerTrim", MinMaxB(new Vector3(0.72f, 0.45f, -2.54f), new Vector3(6.06f, 0.57f, -2.45f))),
                ("WestWaistTrim", MinMaxB(new Vector3(0.72f, 1.27f, -2.54f), new Vector3(6.06f, 1.35f, -2.45f))),
                ("EastLowerTrim", MinMaxB(new Vector3(-6.06f, 0.45f, -2.54f), new Vector3(-0.72f, 0.57f, -2.45f))),
                ("EastWaistTrim", MinMaxB(new Vector3(-6.06f, 1.27f, -2.54f), new Vector3(-0.72f, 1.35f, -2.45f))),
            };

            //Capsule path straight through doorway centerline (X=0, Z=-1.4..-3.2, r=0.35)
            float capsulePathXMin = -0.35f;
            float capsulePathXMax = 0.35f;

            for (int deg = 0; deg <= 90; deg += 15)
            {
                doorComp.HingePivot.localEulerAngles = new Vector3(0f, deg, 0f);
                Physics.SyncTransforms();

                Bounds colB = mainCol.bounds;
                Bounds mrB = mainDoorGo.GetComponent<MeshRenderer>().bounds;

                // Evaluate intersections against porch deck, stairs, frame, trim bars, and Walls via Physics.OverlapBox on solid collider
                Vector3 halfExt = Vector3.Scale(mainCol.size * 0.5f, mainDoorGo.transform.lossyScale) - Vector3.one * 0.002f;
                Vector3 boxCenter = mainDoorGo.transform.TransformPoint(mainCol.center);
                Collider[] physHits = Physics.OverlapBox(boxCenter, halfExt, mainDoorGo.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
                var hitNames = physHits.Where(c => c != mainCol).Select(c => c.name).ToArray();

                float ovFrame = frameParts.Max(fp => MaxMinOverlap(colB, fp));
                float ovPorchDeck = MaxMinOverlap(colB, porchDeckB);
                float ovStairs = MaxMinOverlap(colB, stairsMr.bounds);
                float maxTrimOv = trimBars.Max(t => MaxMinOverlap(colB, t.b));
                float meshOvFrame = frameParts.Max(fp => MaxMinOverlap(mrB, fp));
                bool overlapsCenterCapsulePath = colB.min.x < capsulePathXMax && colB.max.x > capsulePathXMin;

                sb.AppendLine(
                    $"  Angle={deg,2}deg: colBounds=({VecStr(colB.min)}..{VecStr(colB.max)}) meshBounds=({VecStr(mrB.min)}..{VecStr(mrB.max)}) | PhysOverlap=[{string.Join(",", hitNames)}] | colOvFrameJambs={ovFrame:F4}m meshOvFrameJambs={meshOvFrame:F4}m colOvPorchDeck={ovPorchDeck:F4}m colOvStairs={ovStairs:F4}m colOvTrimBars={maxTrimOv:F4}m intersectsCenterCapsulePath={overlapsCenterCapsulePath}"
                );
                WriteReport("U1c_Test05_Main_Door_Sweep", sb.ToString());

                // Assert zero collision with Stairs, TrimBars, Frame jambs, and Walls
                Assert.IsFalse(hitNames.Contains("TSF_Station_Walls"), $"Door collider overlapped TSF_Station_Walls at {deg} deg");
                Assert.IsFalse(hitNames.Contains("TSF_Station_Stairs"), $"Door collider overlapped Stairs at {deg} deg");
                Assert.LessOrEqual(ovFrame, 0.0001f, $"Door collider overlapped DoorFrame_Main jambs/header at {deg} deg");
                Assert.LessOrEqual(maxTrimOv, 0.0001f, $"Door collider overlapped cut trim bars at {deg} deg");

                if (deg == 90)
                {
                    float clearanceToPorchSouthEdge = porchMr.bounds.max.z - mrB.max.z;
                    sb.AppendLine($"  At 90deg open: clear distance from open door outer tip (Z={mrB.max.z:F4}) to Porch south edge (Z={porchMr.bounds.max.z:F4}) = {clearanceToPorchSouthEdge:F4}m | intersectsCenterCapsulePath={overlapsCenterCapsulePath}");
                    WriteReport("U1c_Test05_Main_Door_Sweep", sb.ToString());
                    Assert.IsFalse(overlapsCenterCapsulePath, "90-deg open main door must not intersect central capsule path X=[-0.35,+0.35]");
                    Assert.Greater(clearanceToPorchSouthEdge, 0.50f, "90-deg open door too close to porch edge");
                }
            }

            WriteReport("U1c_Test05_Main_Door_Sweep", sb.ToString());
        }

        // =====================================================================
        // TEST 6: Regression — Exterior Route (6m south -> stairs -> porch -> Room A, all doors open)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1c_Test06_Regression_Exterior_Route()
        {
            yield return LoadDoorTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1c TEST06: REGRESSION EXTERIOR ROUTE (ALL DOORS OPEN) ===");
            ForceAllDoorsOpen(true);

            var playerGo = GameObject.Find("TSF_PlayerRig");
            var cc = playerGo.GetComponent<CharacterController>();
            DisableManualWalker(playerGo);

            var terrain = GameObject.Find("TSF_Terrain").GetComponent<Collider>();
            var stairs = GameObject.Find("TSF_Station_Stairs").GetComponent<Collider>();
            var porch = GameObject.Find("TSF_Station_Porch").GetComponent<Collider>();
            var floorA = GameObject.Find("TSF_Int_Floor_A").GetComponent<Collider>();
            var doorFrame = GameObject.Find("TSF_Station_DoorFrame_Main").GetComponent<MeshRenderer>();

            float porchDeckY = GetPorchDeckY(porch, doorFrame);
            float spawnZ = porch.bounds.max.z + 6.0f;
            float spawnX = doorFrame.bounds.center.x;
            Assert.IsTrue(terrain.Raycast(new Ray(new Vector3(spawnX, 20f, spawnZ), Vector3.down), out RaycastHit sh, 40f));

            TeleportCC(cc, new Vector3(spawnX, sh.point.y + 0.15f, spawnZ));
            yield return SettleFrames(cc, 20);
            Assert.IsTrue(cc.isGrounded);

            Vector3 toInt = SnapCardinal(floorA.bounds.center - porch.bounds.center);
            Vector3 doorCenterXZ = new Vector3(doorFrame.bounds.center.x, floorA.bounds.max.y, doorFrame.bounds.center.z);

            var legs = new (string name, Vector3 target)[]
            {
                ("Terrain_to_Stairs", new Vector3(spawnX, sh.point.y, stairs.bounds.max.z + 0.35f)),
                ("Stairs_to_Porch", new Vector3(spawnX, porchDeckY, porch.bounds.center.z)),
                ("Porch_to_MainThreshold", doorCenterXZ - toInt * 0.65f),
                ("MainEntrance_to_RoomA", new Vector3(floorA.bounds.center.x, floorA.bounds.max.y, floorA.bounds.center.z)),
            };

            foreach (var leg in legs)
            {
                bool ok = false;
                Vector3 fp = Vector3.zero;
                float err = 0f;
                int frames = 0;
                string hit = "None";
                yield return WalkToTarget(cc, leg.target, 3.0f, 0.12f, 360, (s, p, d, f, h) => { ok = s; fp = p; err = d; frames = f; hit = h; });
                sb.AppendLine($"  {leg.name}: {(ok ? "PASS" : "FAIL")} pos={VecStr(fp)} errXZ={err:F4}m frames={frames} grounded={cc.isGrounded} hit={hit}");
                Assert.IsTrue(ok && cc.isGrounded, $"Regression exterior leg {leg.name} failed");
            }

            WriteReport("U1c_Test06_Regression_Exterior_Route", sb.ToString());
        }

        // =====================================================================
        // TEST 7: Regression — Full Interior Route From Porch (All Doors Open)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1c_Test07_Regression_Interior_Route()
        {
            yield return LoadDoorTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1c TEST07: REGRESSION INTERIOR ROUTE FROM PORCH (ALL DOORS OPEN) ===");
            ForceAllDoorsOpen(true);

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

            float porchDeckY = GetPorchDeckY(porch, doorFrame);
            TeleportCC(cc, new Vector3(doorFrame.bounds.center.x, porchDeckY + 0.15f, porch.bounds.center.z));
            yield return SettleFrames(cc, 20);
            Assert.IsTrue(cc.isGrounded);

            var d1 = GameObject.Find("TSF_Int_DoorMarker_D1").transform.position;
            var d2 = GameObject.Find("TSF_Int_DoorMarker_D2").transform.position;
            var d3 = GameObject.Find("TSF_Int_DoorMarker_D3").transform.position;
            var d4 = GameObject.Find("TSF_Int_DoorMarker_D4").transform.position;
            var d5 = GameObject.Find("TSF_Int_DoorMarker_D5").transform.position;

            Vector3 toInt = SnapCardinal(floorA.bounds.center - porch.bounds.center);
            Vector3 doorCenterXZ = new Vector3(doorFrame.bounds.center.x, floorA.bounds.max.y, doorFrame.bounds.center.z);
            Vector3 posA = new Vector3(floorA.bounds.center.x, floorA.bounds.max.y, floorA.bounds.center.z);
            Vector3 posB = new Vector3(floorB.bounds.center.x, floorB.bounds.max.y, floorB.bounds.center.z);
            Vector3 posC = new Vector3(floorC.bounds.center.x, floorC.bounds.max.y, floorC.bounds.center.z);
            Vector3 posD = new Vector3(floorD.bounds.center.x, floorD.bounds.max.y, floorD.bounds.center.z);
            Vector3 posE = new Vector3(floorE.bounds.center.x, floorE.bounds.max.y, floorE.bounds.center.z);

            Vector3 d1Dir = SnapCardinal(posC - posA);
            Vector3 d2Dir = SnapCardinal(posD - posA);
            Vector3 d3Dir = SnapCardinal(posB - posA);
            Vector3 d4Dir = SnapCardinal(posC - posB);
            Vector3 d5Dir = SnapCardinal(posE - posB);

            var routeSteps = new (string label, Vector3 target)[]
            {
                ("01_Porch_to_Main", doorCenterXZ - toInt * 0.65f),
                ("02_Main_to_A", doorCenterXZ + toInt * 0.90f),
                ("03_RoomA_Center", posA),
                ("04_A_Approach_D1", d1 - d1Dir * 0.90f),
                ("05_D1_to_C", d1 + d1Dir * 0.90f),
                ("06_RoomC_Center", posC),
                ("07_C_Approach_D1", d1 + d1Dir * 0.90f),
                ("08_D1_to_A", d1 - d1Dir * 0.90f),
                ("09_RoomA_Return", posA),
                ("10_A_Approach_D2", d2 - d2Dir * 0.90f),
                ("11_D2_to_D", d2 + d2Dir * 0.90f),
                ("12_RoomD_Center", posD),
                ("13_D_Approach_D2", d2 + d2Dir * 0.90f),
                ("14_D2_to_A", d2 - d2Dir * 0.90f),
                ("15_A_Approach_D3", d3 - d3Dir * 0.90f),
                ("16_D3_to_B", d3 + d3Dir * 0.90f),
                ("16b_B_Clear_D3_Leaf", d3 + d3Dir * 1.45f),
                ("16c_B_Go_Around_D3_Leaf", new Vector3(1.45f, 0.49f, -7.50f)),
                ("17_B_Approach_D4", d4 - d4Dir * 0.65f),
                ("18_D4_to_C", d4 + d4Dir * 1.10f),
                ("19_D4_Back_to_B", d4 - d4Dir * 0.65f),
                ("19b_B_Clear_D3_Leaf_North", new Vector3(1.45f, 0.49f, -7.50f)),
                ("20_B_Approach_D5", d5 - d5Dir * 1.10f),
                ("21_D5_to_E", d5 + d5Dir * 1.10f),
                ("22_RoomE_Center", posE),
                ("23_E_Approach_D5", d5 + d5Dir * 1.10f),
                ("24_D5_Back_to_B", d5 - d5Dir * 1.50f),
            };

            foreach (var step in routeSteps)
            {
                bool ok = false;
                Vector3 fp = Vector3.zero;
                float err = 0f;
                int frames = 0;
                string hit = "None";
                yield return WalkToTarget(cc, step.target, 3.5f, 0.12f, 240, (s, p, d, f, h) => { ok = s; fp = p; err = d; frames = f; hit = h; });
                sb.AppendLine($"  {step.label}: {(ok ? "PASS" : "FAIL")} pos={VecStr(fp)} errXZ={err:F4}m grounded={cc.isGrounded} hit={hit}");
                Assert.IsTrue(ok && cc.isGrounded && fp.y > 0.40f && fp.y < 0.70f, $"Interior regression step {step.label} failed: pos={VecStr(fp)} hit={hit}");
            }

            WriteReport("U1c_Test07_Regression_Interior_Route", sb.ToString());
        }

        // =====================================================================
        // TEST 8: Regression — Main Entrance Step (0.45 -> 0.49 at stepOffset 0.30 & 0.05)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1c_Test08_Regression_Main_Entrance_Step()
        {
            yield return LoadDoorTestScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1c TEST08: REGRESSION MAIN ENTRANCE STEP (0.45 -> 0.49, OPEN DOOR) ===");
            ForceAllDoorsOpen(true);

            var playerGo = GameObject.Find("TSF_PlayerRig");
            var cc = playerGo.GetComponent<CharacterController>();
            DisableManualWalker(playerGo);

            var floorA = GameObject.Find("TSF_Int_Floor_A").GetComponent<Collider>();
            var porch = GameObject.Find("TSF_Station_Porch").GetComponent<Collider>();
            var doorFrame = GameObject.Find("TSF_Station_DoorFrame_Main").GetComponent<MeshRenderer>();

            float porchDeckY = GetPorchDeckY(porch, doorFrame);
            Vector3 toInt = SnapCardinal(floorA.bounds.center - porch.bounds.center);
            Vector3 doorCenterXZ = new Vector3(doorFrame.bounds.center.x, floorA.bounds.max.y, doorFrame.bounds.center.z);

            foreach (float stepOff in new[] { 0.30f, 0.05f })
            {
                cc.stepOffset = stepOff;
                Vector3 startPos = doorCenterXZ - toInt * 0.80f;
                startPos.y = porchDeckY + 0.15f;
                Vector3 target = doorCenterXZ + toInt * 0.80f;
                target.y = floorA.bounds.max.y;

                TeleportCC(cc, startPos);
                yield return SettleFrames(cc, 20);
                float sy = cc.transform.position.y;
                Assert.IsTrue(cc.isGrounded);

                bool ok = false;
                Vector3 fp = Vector3.zero;
                float err = 0f;
                int frames = 0;
                string hit = "None";
                yield return WalkToTarget(cc, target, 2.5f, 0.10f, 180, (s, p, d, f, h) => { ok = s; fp = p; err = d; frames = f; hit = h; });
                sb.AppendLine($"  stepOffset={stepOff:F2}m: {(ok ? "PASS" : "FAIL")} startY={sy:F4} -> endY={fp.y:F4} rise={fp.y - sy:F4}m grounded={cc.isGrounded} hit={hit}");
                Assert.IsTrue(ok && cc.isGrounded);
                Assert.AreEqual(0.04f, fp.y - sy, 0.01f);
            }

            WriteReport("U1c_Test08_Regression_Main_Entrance_Step", sb.ToString());
        }

        // =====================================================================
        // Helpers
        // =====================================================================
        private static Bounds MinMaxB(Vector3 min, Vector3 max)
        {
            var b = new Bounds();
            b.SetMinMax(min, max);
            return b;
        }

        private static float MaxMinOverlap(Bounds a, Bounds b)
        {
            float dx = Mathf.Min(a.max.x, b.max.x) - Mathf.Max(a.min.x, b.min.x);
            float dy = Mathf.Min(a.max.y, b.max.y) - Mathf.Max(a.min.y, b.min.y);
            float dz = Mathf.Min(a.max.z, b.max.z) - Mathf.Max(a.min.z, b.min.z);
            return Mathf.Min(dx, Mathf.Min(dy, dz));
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
    }
}
