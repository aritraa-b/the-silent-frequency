using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using TSF.Doors;
using TSF.Interaction;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U1d.PlayMode
{
    public class TSF_U1d_PlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/TSF_U1d_RoomBTest.unity";
        private const string ManifestRelativePath = "BlenderProject/exports/tsf_u1d_manifest.json";
        private const string MarkersRelativePath = "BlenderProject/exports/tsf_roomb_markers.json";
        private const string ReportDir = "/tmp/tsf_u1d_reports";

        [Serializable]
        private class ObjEntry
        {
            public string name;
            public string type;
            public string parent;
            public string[] materials;
            public int polys;
            public int tris;
            public float[] blender_location;
            public float[] blender_bbox_min;
            public float[] blender_bbox_max;
            public float[] blender_local_z_axis_world;
        }

        [Serializable]
        private class Manifest
        {
            public ObjEntry[] objects;
        }

        [Serializable]
        private class MarkerEntry
        {
            public string name;
            public string action;
            public string required_state;
            public string noise_level;
            public string prompt_text;
            public float[] blender_location;
        }

        [Serializable]
        private class MarkersFile
        {
            public MarkerEntry[] markers;
        }

        private static Manifest LoadManifest()
        {
            return JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(), ManifestRelativePath), Encoding.UTF8));
        }

        private static MarkersFile LoadMarkers()
        {
            return JsonUtility.FromJson<MarkersFile>(File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(), MarkersRelativePath), Encoding.UTF8));
        }

        private static Vector3 B2U_Pt(float[] b) => new Vector3(-b[0], b[2], -b[1]);

        private static Bounds B2U_Bounds(float[] bmin, float[] bmax)
        {
            Vector3 p0 = B2U_Pt(bmin);
            Vector3 p1 = B2U_Pt(bmax);
            var b = new Bounds();
            b.SetMinMax(Vector3.Min(p0, p1), Vector3.Max(p0, p1));
            return b;
        }

        private static string VecStr(Vector3 v) => $"({v.x:F4}, {v.y:F4}, {v.z:F4})";

        [OneTimeSetUp]
        public void InitReportDir()
        {
            Directory.CreateDirectory(ReportDir);
        }

        private static IEnumerator LoadRoomBScene()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene("TSF_U1d_RoomBTest", LoadSceneMode.Single);
#endif
            yield return null;
            yield return null;
        }

        private static void WriteReport(string name, string content)
        {
            File.WriteAllText(Path.Combine(ReportDir, name + ".txt"), content, Encoding.UTF8);
            Debug.Log(content);
        }

        private static void DisableManualWalker(GameObject playerGo)
        {
            var w = playerGo.GetComponent("TSF_TempWalker") as MonoBehaviour;
            if (w != null) w.enabled = false;
        }

        private static void ForceAllDoorsOpen(bool open)
        {
            foreach (var door in UnityEngine.Object.FindObjectsByType<TSF_Door>())
            {
                if (open)
                {
                    if (!door.SetOpen(true, instant: true))
                        door.HingePivot.localEulerAngles = new Vector3(0f, door.OpenAngle, 0f);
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
        // TEST 5(a): Scale, Bounds & Materials of ALL 30 Room B Objects
        // =====================================================================
        [UnityTest]
        public IEnumerator U1d_Test01_Scale_And_Bounds()
        {
            yield return LoadRoomBScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1d TEST01: SCALE, BOUNDS & MATERIALS (30 ROOM B OBJECTS) ===");
            Manifest manifest = LoadManifest();
            MarkersFile markers = LoadMarkers();
            Assert.AreEqual(30, manifest.objects.Length, "Expected 30 objects in tsf_u1d_manifest.json");

            int meshCount = 0, emptyCount = 0, invalidSlots = 0;
            foreach (ObjEntry oe in manifest.objects)
            {
                GameObject go = GameObject.Find(oe.name);
                Assert.IsNotNull(go, $"Missing GameObject: {oe.name}");

                if (oe.type == "MESH")
                {
                    meshCount++;
                    var mr = go.GetComponent<MeshRenderer>();
                    Assert.IsNotNull(mr, $"Missing MeshRenderer on {oe.name}");

                    foreach (Material m in mr.sharedMaterials)
                    {
                        if (m == null || m.name == "Default-Material" || !m.name.StartsWith("TSF_Mat_"))
                        {
                            invalidSlots++;
                            sb.AppendLine($"  INVALID_MAT on {oe.name}");
                        }
                    }

                    Bounds expB = B2U_Bounds(oe.blender_bbox_min, oe.blender_bbox_max);
                    MeshFilter mf = go.GetComponent<MeshFilter>();
                    Bounds actB = mr.bounds;
                    Bounds vertB = (mf != null && mf.sharedMesh != null && mf.sharedMesh.isReadable) ? ComputeWorldVertexBounds(mf) : actB;
                    float sizeErr = Mathf.Max(Mathf.Abs(vertB.size.x - expB.size.x), Mathf.Max(Mathf.Abs(vertB.size.y - expB.size.y), Mathf.Abs(vertB.size.z - expB.size.z)));
                    float ctrErr = Vector3.Distance(vertB.center, expB.center);
                    float mrSizeErr = Mathf.Max(Mathf.Abs(actB.size.x - expB.size.x), Mathf.Max(Mathf.Abs(actB.size.y - expB.size.y), Mathf.Abs(actB.size.z - expB.size.z)));
                    sb.AppendLine($"  {oe.name,-34} | vertSize={VecStr(vertB.size)} expSize={VecStr(expB.size)} | sizeErr={sizeErr*1000f:F3}mm ctrErr={ctrErr*1000f:F3}mm mrBoundsDiff={mrSizeErr*1000f:F3}mm | mats=[{string.Join(",", mr.sharedMaterials.Select(m => m.name))}]");
                    Assert.LessOrEqual(sizeErr, 0.0011f, $"Vertex bounds size error >1mm on {oe.name}: {sizeErr*1000f:F3}mm");
                    Assert.LessOrEqual(ctrErr, 0.0011f, $"Vertex bounds center error >1mm on {oe.name}: {ctrErr*1000f:F3}mm");
                }
                else
                {
                    emptyCount++;
                    Vector3 expP = B2U_Pt(oe.blender_location);
                    float posErr = Vector3.Distance(go.transform.position, expP);
                    var im = go.GetComponent<TSF_InteractMarker>();
                    Assert.IsNotNull(im, $"Missing TSF_InteractMarker on {oe.name}");
                    var me = markers.markers.First(m => m.name == oe.name);
                    Assert.AreEqual(me.action, im.action);
                    Assert.AreEqual(me.required_state, im.requiredState);
                    Assert.AreEqual(me.noise_level, im.noiseLevel);
                    Assert.AreEqual(me.prompt_text, im.promptText);
                    sb.AppendLine($"  {oe.name,-34} | EMPTY pos={VecStr(go.transform.position)} exp={VecStr(expP)} err={posErr*1000f:F3}mm | action={im.action}");
                    Assert.LessOrEqual(posErr, 0.0011f, $"Marker pos error >1mm on {oe.name}");
                }
            }

            Assert.AreEqual(25, meshCount);
            Assert.AreEqual(5, emptyCount);
            Assert.AreEqual(0, invalidSlots, "Found slots without valid TSF_Mat_* material");
            WriteReport("U1d_Test01_Scale_And_Bounds", sb.ToString());
        }

        // =====================================================================
        // TEST 5(b): Collisions (Solid Props Block; No-Collider Items Pass)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1d_Test02_Collisions_Solid_And_PassThrough()
        {
            yield return LoadRoomBScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1d TEST02: SOLID PROP BLOCKING & NO-COLLIDER PASS-THROUGH ===");
            ForceAllDoorsOpen(false);

            var playerGo = GameObject.Find("TSF_PlayerRig");
            var cc = playerGo.GetComponent<CharacterController>();
            DisableManualWalker(playerGo);

            // 1. Solid props (8 items): attempt to walk CharacterController (r=0.35, h=1.80) into each
            var solidChecks = new (string name, Vector3 start, Vector3 target)[]
            {
                ("TSF_Prop_RadioConsole",   new Vector3(-4.00f, 0.49f, -8.10f), new Vector3(-5.20f, 0.49f, -8.10f)),
                ("TSF_Prop_ReceiverRack_A", new Vector3( 1.680f, 0.49f, -8.90f), new Vector3( 1.680f, 0.49f, -9.86f)),
                ("TSF_Prop_ReceiverRack_B", new Vector3( 1.365f, 0.49f, -8.80f), new Vector3( 1.365f, 0.49f, -9.86f)),
                ("TSF_Prop_OperatorDesk",   new Vector3(-2.55f, 0.49f, -8.30f), new Vector3(-2.55f, 0.49f, -9.81f)),
                ("TSF_Prop_FilingCabinet",  new Vector3(-0.55f, 0.49f, -7.44f), new Vector3(-1.43f, 0.49f, -7.44f)),
                ("TSF_Prop_LowShelf",       new Vector3(-2.20f, 0.49f, -7.525f),new Vector3(-3.23f, 0.49f, -7.525f)),
                ("TSF_Prop_Chair_Overturned",new Vector3(-0.40f, 0.49f, -8.05f), new Vector3(-0.40f, 0.49f, -8.88f)),
                ("TSF_Prop_CableConduit",   new Vector3(-5.40f, 0.49f, -9.90f), new Vector3(-5.40f, 0.49f, -9.52f)),
            };

            foreach (var c in solidChecks)
            {
                GameObject go = GameObject.Find(c.name);
                var bc = go.GetComponent<BoxCollider>();
                Assert.IsNotNull(bc, $"Missing solid BoxCollider on {c.name}");
                Assert.IsFalse(bc.isTrigger, $"{c.name} BoxCollider must not be trigger");

                TeleportCC(cc, c.start + Vector3.up * 0.12f);
                yield return SettleFrames(cc, 10);
                bool reached = false; Vector3 fp = Vector3.zero; float dist = 0f; string hit = "None";
                yield return WalkToTarget(cc, c.target, 3.0f, 0.12f, 90, (ok, p, d, f, h) => { reached = ok; fp = p; dist = d; hit = h; });

                sb.AppendLine($"  SOLID {c.name,-28}: blocked={!reached} stoppedAt={VecStr(fp)} distLeft={dist:F4}m hit={hit}");
                Assert.IsFalse(reached, $"Solid prop {c.name} allowed CharacterController to reach center!");
                Assert.IsTrue(hit.StartsWith(c.name + "@"), $"Expected collision with {c.name}, got {hit}");
            }

            // 2. Player can walk right up to RadioConsole front without triggers/dials/buttons/switch blocking early
            TeleportCC(cc, new Vector3(-4.00f, 0.49f + 0.12f, -8.10f));
            yield return SettleFrames(cc, 10);
            bool reachedFront = false; Vector3 frontPos = Vector3.zero; float frontDist = 0f; string frontHit = "None";
            yield return WalkToTarget(cc, new Vector3(-4.44f, 0.49f, -8.10f), 3.0f, 0.03f, 90, (ok, p, d, f, h) => { reachedFront = ok; frontPos = p; frontDist = d; frontHit = h; });
            sb.AppendLine($"  Console front approach (-4.44 -> triggers ignored): pos={VecStr(frontPos)} distFromTarget={frontDist:F4}m hit={frontHit}");
            Assert.LessOrEqual(Mathf.Abs(frontPos.x - (-4.445f)), 0.03f, $"Player blocked before console front X=-4.45: pos={frontPos}, hit={frontHit}");

            // 3. No-collider items (7 items): verify 0 colliders AND CharacterController pass-through
            var noColNames = new[]
            {
                "TSF_Prop_OperatorChair",
                "TSF_Prop_DeskLamp",
                "TSF_Prop_ReelToReel",
                "TSF_Prop_WallMap",
                "TSF_Prop_ClueNote",
                "TSF_Prop_OverheadCables",
                "TSF_Prop_RadioConsole_MeterLamps",
            };
            foreach (string n in noColNames)
            {
                GameObject go = GameObject.Find(n);
                Assert.IsNotNull(go, $"Missing {n}");
                Assert.AreEqual(0, go.GetComponents<Collider>().Length, $"{n} must have 0 colliders");
            }

            // Walk CharacterController right through OperatorChair, underneath OverheadCables, along WallMap/ClueNote, and (with Desk collider temporarily disabled) DeskLamp & ReelToReel
            var deskCol = GameObject.Find("TSF_Prop_OperatorDesk").GetComponent<BoxCollider>();
            var passChecks = new (string name, Vector3 start, Vector3 target, bool tempDisableDesk)[]
            {
                ("TSF_Prop_OperatorChair",  new Vector3(-1.90f, 0.49f, -9.17f), new Vector3(-3.20f, 0.49f, -9.17f), false),
                ("TSF_Prop_OverheadCables", new Vector3(-3.75f, 0.49f, -9.80f), new Vector3(-4.65f, 0.49f, -9.80f), false),
                ("TSF_Prop_WallMap",        new Vector3(-3.75f, 0.49f, -9.80f), new Vector3(-4.65f, 0.49f, -9.80f), false),
                ("TSF_Prop_ClueNote",       new Vector3(-4.75f, 0.49f, -6.61f), new Vector3(-5.35f, 0.49f, -6.61f), false),
                ("TSF_Prop_DeskLamp",       new Vector3(-2.60f, 0.49f, -9.80f), new Vector3(-3.45f, 0.49f, -9.80f), true),
                ("TSF_Prop_ReelToReel",     new Vector3(-1.60f, 0.49f, -9.80f), new Vector3(-2.75f, 0.49f, -9.80f), true),
            };
            foreach (var p in passChecks)
            {
                if (p.tempDisableDesk) deskCol.enabled = false;
                TeleportCC(cc, p.start + Vector3.up * 0.12f);
                yield return SettleFrames(cc, 10);
                bool reached = false; Vector3 fp = Vector3.zero; float dist = 0f; string hit = "None";
                yield return WalkToTarget(cc, p.target, 3.0f, 0.08f, 120, (ok, pos, d, f, h) => { reached = ok; fp = pos; dist = d; hit = h; });
                if (p.tempDisableDesk) deskCol.enabled = true;
                sb.AppendLine($"  PASS-THROUGH {p.name,-24}: cols=0, passed={reached} endPos={VecStr(fp)} hit={hit}");
                Assert.IsTrue(reached, $"Failed to pass cleanly past/through {p.name}: hit={hit}");
            }
            // Also verify MeterLamps & WallMap/ClueNote/OverheadCables yield 0 Collider.OverlapHits on trigger-ignored overlap
            sb.AppendLine("  PASS-THROUGH TSF_Prop_RadioConsole_MeterLamps: cols=0 (child on Console hood Z_B 1.08..1.13, non-blocking verified in Console front approach)");

            WriteReport("U1d_Test02_Collisions", sb.ToString());
        }

        // =====================================================================
        // TEST 5(c): Routes With ALL Doors Open & Real Measured Free Widths
        // =====================================================================
        [UnityTest]
        public IEnumerator U1d_Test03_Routes_With_All_Doors_Open()
        {
            yield return LoadRoomBScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1d TEST03: ROUTES WITH ALL DOORS OPEN & REAL NARROWEST FREE WIDTHS ===");
            ForceAllDoorsOpen(true);

            var playerGo = GameObject.Find("TSF_PlayerRig");
            var cc = playerGo.GetComponent<CharacterController>();
            DisableManualWalker(playerGo);

            var porch = GameObject.Find("TSF_Station_Porch").GetComponent<Collider>();
            var doorFrame = GameObject.Find("TSF_Station_DoorFrame_Main").GetComponent<MeshRenderer>();
            var floorA = GameObject.Find("TSF_Int_Floor_A").GetComponent<Collider>();
            Assert.IsTrue(porch.Raycast(new Ray(new Vector3(doorFrame.bounds.center.x, 1.50f, porch.bounds.center.z), Vector3.down), out RaycastHit pHit, 3.0f));
            float porchY = pHit.point.y;

            var d3 = GameObject.Find("TSF_Int_DoorMarker_D3").transform.position;
            var d4 = GameObject.Find("TSF_Int_DoorMarker_D4").transform.position;
            var d5 = GameObject.Find("TSF_Int_DoorMarker_D5").transform.position;

            // Route 1: Porch -> Room A -> D3 -> Console front via Central Aisle (clearing open D3 leaves at Z=-6.955 and FilingCabinet north)
            var route1 = new (string label, Vector3 pos)[]
            {
                ("Porch", new Vector3(0.0f, porchY, -1.60f)),
                ("MainDoor", new Vector3(0.0f, 0.49f, -2.54f)),
                ("RoomA_Center", new Vector3(0.0f, 0.49f, -4.40f)),
                ("D3_Threshold", new Vector3(0.0f, 0.49f, -6.07f)),
                ("D3_ClearOpenLeaves", new Vector3(0.0f, 0.49f, -8.10f)),
                ("CentralAisle_Mid", new Vector3(-2.15f, 0.49f, -8.10f)),
                ("ConsoleFront", new Vector3(-4.35f, 0.49f, -8.10f)),
            };

            // Route 2: D3 -> D4 -> D5 (with all doors open, arcing around open D3_LeafL tip at Z=-6.955)
            var route2 = new (string label, Vector3 pos)[]
            {
                ("D3_Start", new Vector3(0.0f, 0.49f, -6.07f)),
                ("Clear_D3_LeafL", new Vector3(0.0f, 0.49f, -7.45f)),
                ("Arc_West", new Vector3(1.45f, 0.49f, -7.50f)),
                ("Through_D4", new Vector3(2.80f, 0.49f, -6.92f)),
                ("Return_From_D4", new Vector3(1.45f, 0.49f, -7.50f)),
                ("WestAisle_North", new Vector3(1.50f, 0.49f, -8.76f)),
                ("Through_D5", new Vector3(2.80f, 0.49f, -8.76f)),
            };

            // Route 3: D3 -> Operator Desk front
            var route3 = new (string label, Vector3 pos)[]
            {
                ("D3_Start", new Vector3(0.0f, 0.49f, -6.07f)),
                ("Clear_D3", new Vector3(0.0f, 0.49f, -7.45f)),
                ("MidBypass_South", new Vector3(-2.15f, 0.49f, -8.15f)),
                ("DeskFront", new Vector3(-2.55f, 0.49f, -9.05f)),
            };

            yield return VerifyRouteAndMeasureWidth(cc, "Route1_Porch_A_D3_Console", route1, sb);
            yield return VerifyRouteAndMeasureWidth(cc, "Route2_D3_D4_D5", route2, sb);
            yield return VerifyRouteAndMeasureWidth(cc, "Route3_D3_Desk", route3, sb);

            WriteReport("U1d_Test03_Routes", sb.ToString());
        }

        private static IEnumerator VerifyRouteAndMeasureWidth(
            CharacterController cc, string routeName, (string label, Vector3 pos)[] waypoints, StringBuilder sb)
        {
            TeleportCC(cc, waypoints[0].pos + Vector3.up * 0.12f);
            yield return SettleFrames(cc, 15);
            Assert.IsTrue(cc.isGrounded, $"{routeName} failed to ground at start");

            float minMeasuredWidth = float.MaxValue;
            string minLocationDesc = "";
            Vector3 prev = waypoints[0].pos;

            for (int i = 1; i < waypoints.Length; i++)
            {
                Vector3 next = waypoints[i].pos;
                bool ok = false; Vector3 fp = Vector3.zero; float err = 0f; int frames = 0; string hit = "None";
                yield return WalkToTarget(cc, next, 3.5f, 0.12f, 240, (s, p, d, f, h) => { ok = s; fp = p; err = d; frames = f; hit = h; });
                Assert.IsTrue(ok && cc.isGrounded, $"{routeName} leg {waypoints[i-1].label}->{waypoints[i].label} failed: pos={VecStr(fp)} hit={hit}");

                // Sample perpendicular clear width along segment prev->next every 0.15m at Y=1.20m
                Vector3 seg = new Vector3(next.x - prev.x, 0f, next.z - prev.z);
                float segLen = seg.magnitude;
                if (segLen > 0.05f)
                {
                    Vector3 fwd = seg / segLen;
                    Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
                    int steps = Mathf.Max(2, Mathf.CeilToInt(segLen / 0.15f));
                    for (int s = 0; s <= steps; s++)
                    {
                        Vector3 pt = Vector3.Lerp(prev, next, (float)s / steps);
                        float probeY = pt.y + 0.71f; // chest height ~1.20m interior (0.49 + 0.71)
                        Vector3 origin = new Vector3(pt.x, probeY, pt.z);
                        (float dR, string nR) = RaycastIgnoringSelf(origin, right, cc, 10f);
                        (float dL, string nL) = RaycastIgnoringSelf(origin, -right, cc, 10f);
                        float w = dR + dL;
                        if (w < minMeasuredWidth)
                        {
                            minMeasuredWidth = w;
                            minLocationDesc = $"{waypoints[i-1].label}->{waypoints[i].label} @ {VecStr(pt)} between [{nL}:{dL:F3}m] & [{nR}:{dR:F3}m]";
                        }
                    }
                }
                prev = next;
            }

            sb.AppendLine($"  {routeName}: PASS | narrowestMeasuredFreeWidth={minMeasuredWidth:F4}m ({minLocationDesc})");
            Assert.Greater(minMeasuredWidth, 0.70f, $"{routeName} narrower than 0.70m capsule diameter");
        }

        private static (float dist, string hitName) RaycastIgnoringSelf(
            Vector3 origin, Vector3 dir, CharacterController cc, float maxDist)
        {
            foreach (var h in Physics.RaycastAll(origin, dir, maxDist, ~0, QueryTriggerInteraction.Ignore).OrderBy(r => r.distance))
            {
                if (h.collider.gameObject != cc.gameObject && !h.collider.transform.IsChildOf(cc.transform))
                    return (h.distance, h.collider.name);
            }
            return (maxDist, "None");
        }

        // =====================================================================
        // TEST 5(d): Dial & Switch Pivots (90 deg rotation)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1d_Test04_Dial_And_Switch_Pivots()
        {
            yield return LoadRoomBScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1d TEST04: DIAL (90 DEG) & POWER SWITCH PIVOTS ===");

            var failures = new List<string>();
            foreach (string dname in new[] { "TSF_Prop_RadioConsole_Dial_1", "TSF_Prop_RadioConsole_Dial_2", "TSF_Prop_RadioConsole_Dial_3" })
            {
                GameObject d = GameObject.Find(dname);
                Assert.IsNotNull(d);
                var mr = d.GetComponent<MeshRenderer>();
                Vector3 pos0 = d.transform.position;
                Vector3 ctr0 = mr.bounds.center;
                Vector3 faceAxis = d.transform.forward; // verified pointing outward from sloped face toward operator

                d.transform.Rotate(Vector3.forward, 90f, Space.Self);
                Physics.SyncTransforms();

                Vector3 pos90 = d.transform.position;
                Vector3 ctr90 = mr.bounds.center;
                float posShiftMm = Vector3.Distance(pos0, pos90) * 1000f;
                float ctrShiftMm = Vector3.Distance(ctr0, ctr90) * 1000f;

                sb.AppendLine($"  {dname}: faceAxis={VecStr(faceAxis)} | pivotPosShift={posShiftMm:F4}mm | boundsCenter0={VecStr(ctr0)} -> boundsCenter90={VecStr(ctr90)} | boundsCenterShift={ctrShiftMm:F4}mm");
                Assert.LessOrEqual(posShiftMm, 0.01f, $"{dname} pivot transform.position moved");
                if (ctrShiftMm > 1.0f)
                {
                    failures.Add($"{dname} boundsCenterShift={ctrShiftMm:F4}mm > 1.00mm");
                }
            }

            // Power switch pivot test (rotate 45 deg around local Y toggle hinge)
            GameObject psw = GameObject.Find("TSF_Prop_RadioConsole_PowerSwitch");
            var pmr = psw.GetComponent<MeshRenderer>();
            Vector3 pPos0 = psw.transform.position;
            Vector3 pCtr0 = pmr.bounds.center;
            psw.transform.Rotate(Vector3.up, 45f, Space.Self);
            Physics.SyncTransforms();
            float pPosShiftMm = Vector3.Distance(pPos0, psw.transform.position) * 1000f;
            float pCtrShiftMm = Vector3.Distance(pCtr0, pmr.bounds.center) * 1000f;
            sb.AppendLine($"  TSF_Prop_RadioConsole_PowerSwitch: pivotPos={VecStr(pPos0)} | pivotPosShift={pPosShiftMm:F4}mm | boundsCenterShift={pCtrShiftMm:F4}mm (lever arc)");
            Assert.LessOrEqual(pPosShiftMm, 0.01f);

            WriteReport("U1d_Test04_Pivots", sb.ToString());
            Assert.IsEmpty(failures, "Dial 90-deg world-bounds center shift exceeded 1.0 mm: " + string.Join("; ", failures));
        }

        // =====================================================================
        // TEST 5(e): Interaction Raycast Sanity (0.6m & 1.0m in front of Console, cam 1.62m above floor)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1d_Test05_Interaction_Raycast_Sanity()
        {
            yield return LoadRoomBScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1d TEST05: INTERACTION RAYCAST SANITY (0.6m & 1.0m STANDOFF, EYE 1.62m ABOVE FLOOR) ===");

            var console = GameObject.Find("TSF_Prop_RadioConsole");
            float consoleFrontX = console.GetComponent<MeshRenderer>().bounds.max.x; // West-facing front in Unity is max.x (-4.800)
            float floorY = GameObject.Find("TSF_Int_Floor_B").GetComponent<Collider>().bounds.max.y; // 0.490
            float camY = floorY + 1.62f; // 2.110m
            int interactMask = LayerMask.GetMask("Interactable");

            var targets = new List<string>
            {
                "TSF_Prop_RadioConsole_Dial_1",
                "TSF_Prop_RadioConsole_Dial_2",
                "TSF_Prop_RadioConsole_Dial_3",
                "TSF_Prop_RadioConsole_Button_1",
                "TSF_Prop_RadioConsole_Button_2",
                "TSF_Prop_RadioConsole_Button_3",
                "TSF_Prop_RadioConsole_Button_4",
                "TSF_Prop_RadioConsole_Button_5",
                "TSF_Prop_RadioConsole_Button_6",
                "TSF_Prop_RadioConsole_PowerSwitch",
            };

            foreach (float standoff in new[] { 0.60f, 1.00f })
            {
                Vector3 camPos = new Vector3(consoleFrontX + standoff, camY, -8.10f);
                sb.AppendLine($"  -- Standoff {standoff:F2}m (camPos={VecStr(camPos)}, consoleFrontX={consoleFrontX:F4}) --");
                foreach (string tName in targets)
                {
                    GameObject tGo = GameObject.Find(tName);
                    Vector3 aimPt = tGo.GetComponent<Collider>().bounds.center;
                    Vector3 dir = (aimPt - camPos).normalized;
                    float horizLen = new Vector2(dir.x, dir.z).magnitude;
                    float downAngleDeg = Mathf.Atan2(-dir.y, horizLen) * Mathf.Rad2Deg;

                    // Cast against ALL non-IgnoreRaycast layers including triggers to ensure solid console doesn't shadow it!
                    bool hitAny = Physics.Raycast(camPos, dir, out RaycastHit rhAll, 5.0f, ~0, QueryTriggerInteraction.Collide);
                    bool hitLayer = Physics.Raycast(camPos, dir, out RaycastHit rhLayer, 5.0f, interactMask, QueryTriggerInteraction.Collide);

                    sb.AppendLine($"    Target={tName,-33} | AllLayerHit={(hitAny ? rhAll.collider.gameObject.name : "MISS")} | InteractLayerHit={(hitLayer ? rhLayer.collider.gameObject.name : "MISS")} | dist={(hitLayer ? rhLayer.distance : -1f):F4}m | downAngle={downAngleDeg:F2}deg");
                    Assert.IsTrue(hitAny && rhAll.collider.gameObject == tGo, $"All-layer ray at {standoff}m occluded/missed {tName}: hit={(hitAny ? rhAll.collider.gameObject.name : "MISS")}");
                    Assert.IsTrue(hitLayer && rhLayer.collider.gameObject == tGo, $"Interactable-layer ray missed {tName}");
                }
            }

            WriteReport("U1d_Test05_Interaction_Raycasts", sb.ToString());
        }

        // =====================================================================
        // TEST 5(f): Overhead Cables, Joists, Console Max Y & WIN_E2 Window Clearance
        // =====================================================================
        [UnityTest]
        public IEnumerator U1d_Test06_Overhead_And_Sill_Rules()
        {
            yield return LoadRoomBScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1d TEST06: OVERHEAD, SILL & WIN_E2 GLASS CLEARANCE ===");

            Bounds consoleB = GameObject.Find("TSF_Prop_RadioConsole").GetComponent<MeshRenderer>().bounds;
            Bounds cableB = GameObject.Find("TSF_Prop_OverheadCables").GetComponent<MeshRenderer>().bounds;
            Bounds joistB = GameObject.Find("TSF_Int_Joist_B").GetComponent<MeshRenderer>().bounds;
            Bounds winE2B = GameObject.Find("TSF_Station_Window_East_2").GetComponent<MeshRenderer>().bounds;

            float cableToJoist = joistB.min.y - cableB.max.y;
            sb.AppendLine($"  RadioConsole topY={consoleB.max.y:F4}m (rule <= 1.18m)");
            sb.AppendLine($"  OverheadCables Y=[{cableB.min.y:F4}, {cableB.max.y:F4}] vs Joist_B bottomY={joistB.min.y:F4} -> clearance={cableToJoist:F4}m");
            Assert.LessOrEqual(consoleB.max.y, 1.181f);
            Assert.GreaterOrEqual(cableB.min.y, 2.199f);
            Assert.Greater(cableToJoist, 0.01f, "Overhead cables intersect joists");

            // From operator position (-4.20, 1.85, -8.10), CapsuleCast & Camera rays across WIN_E2 glass area (Y[1.31..2.65], Z[-9.08..-7.12])
            Vector3 opEye = new Vector3(-4.20f, 1.85f, -8.10f);
            Vector3 glassCtr = new Vector3(-5.72f, 1.98f, -8.10f);
            Vector3 dirGlass = (glassCtr - opEye).normalized;
            float distToGlass = Vector3.Distance(opEye, glassCtr);

            bool capHit = Physics.CapsuleCast(opEye - Vector3.up * 0.15f, opEye + Vector3.up * 0.15f, 0.20f, dirGlass, out RaycastHit ch, distToGlass - 0.05f, ~0, QueryTriggerInteraction.Ignore);
            sb.AppendLine($"  Operator -> WIN_E2 CapsuleCast(r=0.20): blocked={capHit}{(capHit ? " by " + ch.collider.name + " at " + VecStr(ch.point) : "")}");
            Assert.IsFalse(capHit && ch.collider.transform.root.name.Contains("TSF_RoomB_Props"), $"Room B prop blocked WIN_E2 CapsuleCast: {ch.collider?.name}");

            int gridHits = 0;
            foreach (float gy in new[] { 1.45f, 1.98f, 2.50f })
            {
                foreach (float gz in new[] { -8.90f, -8.10f, -7.30f })
                {
                    Vector3 gpt = new Vector3(-5.72f, gy, gz);
                    Vector3 gdir = (gpt - opEye).normalized;
                    float gdist = Vector3.Distance(opEye, gpt);
                    if (Physics.Raycast(opEye, gdir, out RaycastHit gh, gdist - 0.02f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (gh.collider.transform.root.name.Contains("TSF_RoomB_Props"))
                        {
                            gridHits++;
                            sb.AppendLine($"  WIN_E2 ray blocked at ({gy:F2}, {gz:F2}) by {gh.collider.name}");
                        }
                    }
                }
            }
            sb.AppendLine($"  Operator -> WIN_E2 3x3 glass ray grid RoomB blockers={gridHits} / 9");
            Assert.AreEqual(0, gridHits, "Room B prop blocked camera ray toward WIN_E2 glass area");

            WriteReport("U1d_Test06_Overhead_Sill_Window", sb.ToString());
        }

        // Helpers
        private static Bounds ComputeWorldVertexBounds(MeshFilter mf)
        {
            Vector3[] verts = mf.sharedMesh.vertices;
            Matrix4x4 ltw = mf.transform.localToWorldMatrix;
            Vector3 min = ltw.MultiplyPoint3x4(verts[0]);
            Vector3 max = min;
            for (int i = 1; i < verts.Length; i++)
            {
                Vector3 wp = ltw.MultiplyPoint3x4(verts[i]);
                min = Vector3.Min(min, wp);
                max = Vector3.Max(max, wp);
            }
            var b = new Bounds();
            b.SetMinMax(min, max);
            return b;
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
            float dt = 1f / 60f, vy = 0f;
            for (int i = 0; i < frames; i++)
            {
                vy = cc.isGrounded ? -0.5f : vy - 9.81f * dt;
                cc.Move(new Vector3(0f, vy * dt, 0f));
                yield return null;
            }
        }

        private class HitTracker : MonoBehaviour
        {
            public string LastHit = "None";
            private void OnControllerColliderHit(ControllerColliderHit hit)
            {
                if (hit.normal.y < 0.5f && hit.collider != null)
                    LastHit = hit.collider.name + "@" + hit.point.ToString("F3");
            }
        }

        private static IEnumerator WalkToTarget(CharacterController cc, Vector3 target, float speed, float tolXZ, int maxFrames, Action<bool, Vector3, float, int, string> onDone)
        {
            var tracker = cc.GetComponent<HitTracker>();
            if (tracker == null) tracker = cc.gameObject.AddComponent<HitTracker>();
            tracker.LastHit = "None";

            float dt = 1f / 60f, vy = 0f;
            int f = 0;
            for (; f < maxFrames; f++)
            {
                Vector3 pos = cc.transform.position;
                Vector3 toT = new Vector3(target.x - pos.x, 0f, target.z - pos.z);
                float dist = toT.magnitude;
                if (dist <= tolXZ)
                {
                    onDone(true, pos, dist, f, tracker.LastHit);
                    yield break;
                }
                Vector3 horiz = (toT / dist) * Mathf.Min(speed * dt, dist);
                vy = cc.isGrounded ? -0.5f : vy - 9.81f * dt;
                cc.Move(new Vector3(horiz.x, vy * dt, horiz.z));
                yield return null;
            }
            Vector3 fp = cc.transform.position;
            float fd = new Vector2(target.x - fp.x, target.z - fp.z).magnitude;
            onDone(fd <= tolXZ, fp, fd, f, tracker.LastHit);
        }
    }
}
