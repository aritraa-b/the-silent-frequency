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
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U1f.PlayMode
{
    public class TSF_U1f_PlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/TSF_U1f_WorldTest.unity";
        private const string ManifestRelativePath = "BlenderProject/exports/tsf_u1f_manifest.json";
        private const string MaterialsFolder = "Assets/Art/Materials";
        private const string ReportDir = "/tmp/tsf_u1f_reports";

        private class ManifestObj
        {
            public string name;
            public string group;
            public string mesh;
            public string[] materials;
            public int tris;
            public float[] bmin;
            public float[] bmax;
        }

        private class GroupMeta
        {
            public string name;
            public float[] bmin;
            public float[] bmax;
        }

        [OneTimeSetUp]
        public void InitReportDir()
        {
            Directory.CreateDirectory(ReportDir);
        }

        private static IEnumerator LoadWorldScene()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene("TSF_U1f_WorldTest", LoadSceneMode.Single);
#endif
            yield return null;
            yield return null;
        }

        private static void WriteReport(string name, string content)
        {
            File.WriteAllText(Path.Combine(ReportDir, name + ".txt"), content, Encoding.UTF8);
            Debug.Log(content);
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

        private static void DisableManualWalker(GameObject playerGo)
        {
            var w = playerGo.GetComponent("TSF_TempWalker") as MonoBehaviour;
            if (w != null) w.enabled = false;
        }

        // =====================================================================
        // TEST 6(a): Scale & Bounds (4 groups, Tower height, Generator, >=30 random)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1f_Test01_Scale_And_Bounds()
        {
            yield return LoadWorldScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1f TEST01 (6a): SCALE, BOUNDS, TOWER HEIGHT & GENERATOR ===");

            var objs = ParseManifestObjects(out var groups);
            Assert.AreEqual(290, objs.Count, "Expected 290 U1f objects in manifest");

            float worstErrMm = 0f;
            var groupActualBounds = new Dictionary<string, Bounds>();
            foreach (var kv in objs)
            {
                var go = GameObject.Find(kv.Key);
                Assert.IsNotNull(go, $"Missing scene object {kv.Key}");
                var mf = go.GetComponent<MeshFilter>();
                Assert.IsNotNull(mf, $"Missing MeshFilter on {kv.Key}");
                Bounds actual = ComputeWorldVertexBounds(mf);

                if (!groupActualBounds.TryGetValue(kv.Value.group, out Bounds gb))
                    groupActualBounds[kv.Value.group] = actual;
                else
                {
                    gb.Encapsulate(actual);
                    groupActualBounds[kv.Value.group] = gb;
                }
            }

            foreach (var gkv in groups)
            {
                Bounds expG = B2U_Bounds(gkv.Value.bmin, gkv.Value.bmax);
                Bounds actG = groupActualBounds[gkv.Key];
                float errMm = Mathf.Max(
                    MaxAbsDiff(actG.min, expG.min),
                    MaxAbsDiff(actG.max, expG.max)
                ) * 1000f;
                worstErrMm = Mathf.Max(worstErrMm, errMm);
                sb.AppendLine($"  GROUP {gkv.Key,-18}: actSize={VecStr(actG.size)} expSize={VecStr(expG.size)} | min={VecStr(actG.min)} max={VecStr(actG.max)} | maxCornerErr={errMm:F4}mm");
                Assert.LessOrEqual(errMm, 1.0f, $"Group {gkv.Key} bounds error > 1mm ({errMm:F4}mm)");
            }

            // Tower total height & Generator bounds
            Bounds towerBounds = groupActualBounds["TSF_Tower"];
            float towerHeight = towerBounds.size.y;
            sb.AppendLine($"  TOWER HEIGHT: {towerHeight:F4}m (minY={towerBounds.min.y:F4}m, maxY={towerBounds.max.y:F4}m)");
            Assert.AreEqual(23.58f, towerHeight, 0.01f, "Tower height mismatch");

            var genGo = GameObject.Find("TSF_Prop_Generator");
            Bounds genAct = ComputeWorldVertexBounds(genGo.GetComponent<MeshFilter>());
            Bounds genExp = B2U_Bounds(objs["TSF_Prop_Generator"].bmin, objs["TSF_Prop_Generator"].bmax);
            float genErrMm = Mathf.Max(MaxAbsDiff(genAct.min, genExp.min), MaxAbsDiff(genAct.max, genExp.max)) * 1000f;
            sb.AppendLine($"  GENERATOR BOUNDS: center={VecStr(genAct.center)} size={VecStr(genAct.size)} min={VecStr(genAct.min)} max={VecStr(genAct.max)} err={genErrMm:F4}mm");
            Assert.LessOrEqual(genErrMm, 1.0f);

            // 32 randomly chosen objects (fixed seed 42)
            var rng = new System.Random(42);
            var sampleList = objs.Keys.OrderBy(_ => rng.Next()).Take(32).ToList();
            sb.AppendLine("  Random 32 objects (seed=42):");
            foreach (string nm in sampleList)
            {
                var go = GameObject.Find(nm);
                Bounds act = ComputeWorldVertexBounds(go.GetComponent<MeshFilter>());
                Bounds exp = B2U_Bounds(objs[nm].bmin, objs[nm].bmax);
                float szErr = MaxAbsDiff(act.size, exp.size) * 1000f;
                float ctrErr = Vector3.Distance(act.center, exp.center) * 1000f;
                worstErrMm = Mathf.Max(worstErrMm, szErr, ctrErr);
                sb.AppendLine($"    {nm,-30}: size={VecStr(act.size)} exp={VecStr(exp.size)} szErr={szErr:F4}mm ctrErr={ctrErr:F4}mm");
                Assert.LessOrEqual(szErr, 1.0f, $"Size err > 1mm on {nm}");
                Assert.LessOrEqual(ctrErr, 1.0f, $"Center err > 1mm on {nm}");
            }
            sb.AppendLine($"  Worst error across groups & 32 samples: {worstErrMm:F4}mm");
            WriteReport("U1f_Test01_Scale_And_Bounds", sb.ToString());
        }

        // =====================================================================
        // TEST 6(b): Winding & Transform Scale Signs (20+ rays per category)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1f_Test02_Winding_And_Scales()
        {
            yield return LoadWorldScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1f TEST02 (6b): MESH WINDING RAYS & TRANSFORM SCALE SIGNS ===");

            var objs = ParseManifestObjects(out _);
            int negativeScales = 0;
            var negNames = new List<string>();
            var sceneObjects = new List<GameObject>();
            foreach (string nm in objs.Keys)
            {
                var go = GameObject.Find(nm);
                Assert.IsNotNull(go);
                sceneObjects.Add(go);
                Vector3 ls = go.transform.localScale;
                Vector3 ws = go.transform.lossyScale;
                if (ls.x < 0f || ls.y < 0f || ls.z < 0f || ws.x < 0f || ws.y < 0f || ws.z < 0f)
                {
                    negativeScales++;
                    negNames.Add($"{nm}(ls={VecStr(ls)},ws={VecStr(ws)})");
                }
            }
            sb.AppendLine($"  Negative scale transforms among 290 U1f objects: {negativeScales} {(negNames.Count > 0 ? string.Join(", ", negNames) : "")}");
            Assert.AreEqual(0, negativeScales, "Found negative scale transforms!");

            // Bucket objects by type
            var buckets = new Dictionary<string, List<GameObject>>
            {
                ["Trees"] = new List<GameObject>(),
                ["Bushes_Grass"] = new List<GameObject>(),
                ["Rocks"] = new List<GameObject>(),
                ["Logs_Roots_Debris"] = new List<GameObject>(),
                ["Fences_Gate"] = new List<GameObject>(),
                ["Tower"] = new List<GameObject>(),
                ["Paths"] = new List<GameObject>(),
                ["Infrastructure_Signs_Shed"] = new List<GameObject>(),
            };

            foreach (var go in sceneObjects)
            {
                string nm = go.name;
                string grp = objs[nm].group;
                if (nm.StartsWith("TSF_Tree_") || nm.StartsWith("TSF_Inst_Tree_")) buckets["Trees"].Add(go);
                else if (nm.StartsWith("TSF_Bush_") || nm.StartsWith("TSF_Inst_Bush_") || nm.StartsWith("TSF_Grass_") || nm.StartsWith("TSF_Inst_Grass_")) buckets["Bushes_Grass"].Add(go);
                else if (nm.StartsWith("TSF_Rock_") || nm.StartsWith("TSF_Inst_Rock_")) buckets["Rocks"].Add(go);
                else if (grp == "TSF_Forest") buckets["Logs_Roots_Debris"].Add(go);
                else if (nm.Contains("Fence")) buckets["Fences_Gate"].Add(go);
                else if (grp == "TSF_Tower") buckets["Tower"].Add(go);
                else if (grp == "TSF_Paths") buckets["Paths"].Add(go);
                else buckets["Infrastructure_Signs_Shed"].Add(go);
            }

            var rng = new System.Random(101);
            int tempLayer = 31;
            int totalHits = 0;
            int totalInverted = 0;

            foreach (var kv in buckets)
            {
                var pool = kv.Value.OrderBy(_ => rng.Next()).ToList();
                var chosen = pool.Take(Mathf.Min(20, pool.Count)).ToList();
                int grid = chosen.Count < 20 ? 5 : 4;
                int catHits = 0;
                int catInverted = 0;
                float minNormY = float.MaxValue;

                foreach (var go in chosen)
                {
                    var mf = go.GetComponent<MeshFilter>();
                    var scratch = new GameObject("_TempWindingCheck");
                    scratch.layer = tempLayer;
                    scratch.transform.SetPositionAndRotation(go.transform.position, go.transform.rotation);
                    scratch.transform.localScale = go.transform.lossyScale;
                    var mc = scratch.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    Physics.SyncTransforms();

                    Bounds b = mc.bounds;
                    int objHits = 0;
                    for (int ix = 0; ix < grid; ix++)
                    {
                        float rx = Mathf.Lerp(b.min.x + b.size.x * 0.05f, b.max.x - b.size.x * 0.05f, ix / (float)(grid - 1));
                        for (int iz = 0; iz < grid; iz++)
                        {
                            float rz = Mathf.Lerp(b.min.z + b.size.z * 0.05f, b.max.z - b.size.z * 0.05f, iz / (float)(grid - 1));
                            Vector3 origin = new Vector3(rx, b.max.y + 1.0f, rz);
                            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, b.size.y + 3.0f, 1 << tempLayer))
                            {
                                objHits++;
                                catHits++;
                                totalHits++;
                                if (hit.normal.y < minNormY) minNormY = hit.normal.y;
                                if (hit.normal.y <= 0.0f)
                                {
                                    catInverted++;
                                    totalInverted++;
                                }
                            }
                        }
                    }
                    if (objHits == 0)
                    {
                        if (Physics.Raycast(new Vector3(b.center.x, b.max.y + 1.0f, b.center.z), Vector3.down, out RaycastHit hit, b.size.y + 3.0f, 1 << tempLayer))
                        {
                            catHits++;
                            totalHits++;
                            if (hit.normal.y < minNormY) minNormY = hit.normal.y;
                            if (hit.normal.y <= 0.0f) { catInverted++; totalInverted++; }
                        }
                    }
                    UnityEngine.Object.DestroyImmediate(scratch);
                }
                sb.AppendLine($"  Category {kv.Key,-26}: sampledObjs={chosen.Count}/{kv.Value.Count} | topHits={catHits} | minNormalY={minNormY:F4} | inverted={catInverted}");
                Assert.GreaterOrEqual(catHits, 20, $"Category {kv.Key} had < 20 upper-surface ray hits");
                Assert.AreEqual(0, catInverted, $"Inverted upward normals found in {kv.Key}");
            }
            sb.AppendLine($"  TOTAL: hits={totalHits}, inverted={totalInverted}");
            WriteReport("U1f_Test02_Winding_And_Scales", sb.ToString());
        }

        // =====================================================================
        // TEST 6(c): Collider Counts, Blocking & Pass-Through Behavior
        // =====================================================================
        [UnityTest]
        public IEnumerator U1f_Test03_Colliders_Block_And_Pass()
        {
            yield return LoadWorldScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1f TEST03 (6c): COLLIDER COUNTS, BLOCKING & PASS-THROUGH ===");

            var objs = ParseManifestObjects(out _);
            int u1fBox = 0, u1fCap = 0, u1fMesh = 0, u1fSphere = 0;
            foreach (string nm in objs.Keys)
            {
                var go = GameObject.Find(nm);
                foreach (var c in go.GetComponentsInChildren<Collider>(true))
                {
                    if (c is BoxCollider) u1fBox++;
                    else if (c is CapsuleCollider) u1fCap++;
                    else if (c is MeshCollider) u1fMesh++;
                    else if (c is SphereCollider) u1fSphere++;
                }
            }
            sb.AppendLine($"  U1f imported colliders: BoxCollider={u1fBox}, CapsuleCollider={u1fCap}, MeshCollider={u1fMesh}, SphereCollider={u1fSphere}");
            Assert.AreEqual(0, u1fMesh, "U1f imported objects must have ZERO MeshColliders!");
            Assert.AreEqual(89, u1fCap, "Expected 89 tree trunk CapsuleColliders");

            var playerGo = GameObject.Find("TSF_PlayerRig");
            var cc = playerGo.GetComponent<CharacterController>();
            DisableManualWalker(playerGo);

            // Blocked checks: Tree trunk, Large rock, Fence, Generator, FuelTank, Shed, Tower leg (+ Foundation pad)
            var blockChecks = new (string label, string objName, Vector3 start, Vector3 target, string[] disableOtherNames, float startLiftY)[]
            {
                ("TreeTrunk",     "TSF_Inst_Tree_Pine_001", new Vector3(33.50f, 0.50f, -0.10f), new Vector3(36.25f, 0.50f, -0.10f), null, 1.5f),
                ("LargeRock",     "TSF_Inst_Rock_Large_005",new Vector3(34.10f, 1.20f, -35.95f),new Vector3(36.43f, 1.20f, -35.95f), null, 2.0f),
                ("FenceSegment",  "TSF_Inst_Fence_Front_L2",new Vector3(7.40f,  0.00f, 6.20f),  new Vector3(7.40f,  0.00f, 8.10f),  null, 1.0f),
                ("Generator",     "TSF_Prop_Generator",     new Vector3(-12.40f,0.10f, 5.50f),  new Vector3(-14.41f,0.10f, 5.50f),  null, 1.0f),
                ("FuelTank",      "TSF_Prop_FuelTank_Main", new Vector3(-17.00f,0.10f, 3.30f),  new Vector3(-17.00f,0.10f, 5.50f),  null, 1.0f),
                ("StorageShed",   "TSF_StorageShed_Structure",new Vector3(11.80f,0.10f,-3.00f), new Vector3(15.35f, 0.10f,-3.00f),  null, 1.0f),
                ("TowerLeg_WS",   "TSF_Tower_Structure",    new Vector3(-14.10f,0.75f,-10.90f),new Vector3(-14.10f,0.75f,-12.89f),new[]{"TSF_Tower_Foundation"}, 1.5f),
            };

            foreach (var c in blockChecks)
            {
                var disabled = new List<Collider>();
                if (c.disableOtherNames != null)
                {
                    foreach (string oname in c.disableOtherNames)
                    {
                        var ogo = GameObject.Find(oname);
                        foreach (var col in ogo.GetComponentsInChildren<Collider>(true))
                        {
                            if (col.enabled) { col.enabled = false; disabled.Add(col); }
                        }
                    }
                }

                // Sample terrain height cleanly underneath start
                float sy = SampleGroundY(c.start.x, c.start.z, c.start.y + c.startLiftY);
                TeleportCC(cc, new Vector3(c.start.x, sy + 0.10f, c.start.z));
                yield return SettleFrames(cc, 20);
                bool reached = false; Vector3 fp = Vector3.zero; float dist = 0f; string hit = "None";
                yield return WalkToTarget(cc, c.target, 3.5f, 0.25f, 180, (ok, p, d, f, h) => { reached = ok; fp = p; dist = d; hit = h; });

                foreach (var col in disabled) col.enabled = true;

                sb.AppendLine($"  BLOCK {c.label,-14} ({c.objName}): blocked={!reached} stoppedAt={VecStr(fp)} distLeft={dist:F4}m hit={hit}");
                Assert.IsFalse(reached, $"Expected blocking by {c.label} ({c.objName}), but CharacterController reached target!");
                bool matchedHit = hit.StartsWith(c.objName + "@") || (c.objName == "TSF_Tower_Structure" && hit.StartsWith("TSF_Tower_Leg_"));
                Assert.IsTrue(matchedHit, $"Expected collision with {c.objName}, got {hit}");
            }

            // Verify TSF_Tower_Foundation footing pad blocks cleanly too
            {
                float sy = SampleGroundY(-13.50f, -13.00f, 2.0f);
                TeleportCC(cc, new Vector3(-13.50f, sy + 0.10f, -15.00f));
                yield return SettleFrames(cc, 20);
                bool reached = false; Vector3 fp = Vector3.zero; float dist = 0f; string hit = "None";
                yield return WalkToTarget(cc, new Vector3(-14.00f, sy, -13.00f), 3.5f, 0.25f, 180, (ok, p, d, f, h) => { reached = ok; fp = p; dist = d; hit = h; });
                sb.AppendLine($"  BLOCK TowerFoundation: blocked={!reached} stoppedAt={VecStr(fp)} hit={hit}");
                Assert.IsFalse(reached, "Tower foundation pad failed to block");
                Assert.IsTrue(hit.Contains("TSF_Tower_Foundation_Pad_"), $"Expected Tower Foundation Pad hit, got {hit}");
            }

            // Pass-through checks: Bush, Path, Small Rock (<=0.6m)
            var passChecks = new (string label, Vector3 start, Vector3 target)[]
            {
                ("Bush_001",      new Vector3(-35.90f, 0.90f, 19.70f), new Vector3(-33.20f, 0.90f, 19.70f)),
                ("Path_Entrance", new Vector3(  2.10f, 0.20f, 10.20f), new Vector3(  0.90f, 0.20f,  4.60f)),
                ("SmallRock_002", new Vector3( -3.60f, 0.20f,-25.52f), new Vector3( -1.80f, 0.20f,-25.52f)),
            };
            foreach (var p in passChecks)
            {
                float sy = SampleGroundY(p.start.x, p.start.z, p.start.y + 3.0f);
                TeleportCC(cc, new Vector3(p.start.x, sy + 0.10f, p.start.z));
                yield return SettleFrames(cc, 20);
                bool reached = false; Vector3 fp = Vector3.zero; float dist = 0f; string hit = "None";
                yield return WalkToTarget(cc, p.target, 3.5f, 0.20f, 240, (ok, pos, d, f, h) => { reached = ok; fp = pos; dist = d; hit = h; });
                sb.AppendLine($"  PASS  {p.label,-14}: passed={reached} endPos={VecStr(fp)} hit={hit}");
                Assert.IsTrue(reached && cc.isGrounded, $"Failed passing cleanly through {p.label}: hit={hit}");
            }

            WriteReport("U1f_Test03_Colliders", sb.ToString());
        }

        // =====================================================================
        // TEST 6(d): World Routes (Entrance->RoomA, Escape->Gate, Generator, Shed)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1f_Test04_World_Routes()
        {
            yield return LoadWorldScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1f TEST04 (6d): OUTDOOR-TO-INTERIOR & COMPOUND ROUTES ===");

            // Open Main Door cleanly so Route 1 walks straight through into Room A
            var mainDoorPivot = GameObject.Find("TSF_Door_Main_Pivot");
            Assert.IsNotNull(mainDoorPivot, "Missing TSF_Door_Main_Pivot");
            var mainDoor = mainDoorPivot.GetComponent<TSF_Door>();
            if (mainDoor != null)
            {
                if (!mainDoor.SetOpen(true, instant: true))
                    mainDoor.HingePivot.localEulerAngles = new Vector3(0f, mainDoor.OpenAngle, 0f);
            }
            Physics.SyncTransforms();

            var playerGo = GameObject.Find("TSF_PlayerRig");
            var cc = playerGo.GetComponent<CharacterController>();
            DisableManualWalker(playerGo);

            // Check clear opening width between Escape Gate posts / open leaf
            var gateGo = GameObject.Find("TSF_Fence_EscapeGate");
            var postLeaf = GameObject.Find("TSF_EscapeGate_PostLeafSide").GetComponent<BoxCollider>();
            var postOpp = GameObject.Find("TSF_EscapeGate_PostOpposite").GetComponent<BoxCollider>();
            var leafOpen = GameObject.Find("TSF_EscapeGate_LeafOpen").GetComponent<BoxCollider>();
            float gateCenterDist = Vector3.Distance(
                new Vector3(postLeaf.bounds.center.x, 0f, postLeaf.bounds.center.z),
                new Vector3(postOpp.bounds.center.x, 0f, postOpp.bounds.center.z)
            );
            float clearOpening = gateCenterDist - 0.33f; // subtract half post widths (0.165+0.165)
            float leafClearToOpp = Vector3.Distance(
                new Vector3(leafOpen.bounds.center.x, 0f, leafOpen.bounds.center.z),
                new Vector3(postOpp.bounds.center.x, 0f, postOpp.bounds.center.z)
            );
            sb.AppendLine($"  Escape Gate: postToPostClear={clearOpening:F3}m, openLeafToOppPostDist={leafClearToOpp:F3}m");

            var routes = new Dictionary<string, (string label, Vector3 pos)[]>
            {
                ["Route1_Entrance_to_RoomA"] = new[]
                {
                    ("EntranceStart",  new Vector3( 5.30f, 0.50f, 48.80f)),
                    ("EntranceMid1",   new Vector3( 1.03f, 0.00f, 35.01f)),
                    ("EntranceMid2",   new Vector3( 0.14f, 0.00f, 20.61f)),
                    ("EntranceYard",   new Vector3( 2.12f, 0.01f, 10.23f)),
                    ("EntranceStairs", new Vector3( 0.00f, 0.00f,  1.80f)),
                    ("Porch",          new Vector3( 0.00f, 0.49f, -1.60f)),
                    ("MainDoor",       new Vector3( 0.00f, 0.49f, -2.68f)),
                    ("RoomA_Center",   new Vector3( 0.00f, 0.49f, -4.42f)),
                },
                ["Route2_Porch_Escape_Gate"] = new[]
                {
                    ("Porch",          new Vector3( 0.00f, 0.49f, -1.60f)),
                    ("YardFront",      new Vector3( 0.00f, 0.00f,  1.80f)),
                    ("YardEastSE",     new Vector3( 7.50f, 0.00f,  1.80f)),
                    ("YardEastNE",     new Vector3( 7.50f, 0.00f,-11.50f)),
                    ("EscapeStart",    new Vector3( 5.98f, 0.00f,-12.65f)),
                    ("EscapeMid",      new Vector3( 4.14f, 0.00f,-16.22f)),
                    ("EscapeGate",     new Vector3( 5.10f, 0.00f,-18.80f)),
                    ("PastGate",       new Vector3( 4.99f, 0.00f,-25.00f)),
                },
                ["Route3_Yard_to_Generator"] = new[]
                {
                    ("YardFront",      new Vector3(  0.00f, 0.00f, 1.80f)),
                    ("WestYard",       new Vector3(-12.20f, 0.00f, 1.80f)),
                    ("GenApproach",    new Vector3(-13.10f, 0.10f, 4.30f)),
                    ("GeneratorFront", new Vector3(-13.10f, 0.10f, 5.50f)),
                },
                ["Route4_Yard_to_Shed"] = new[]
                {
                    ("YardFront",      new Vector3( 0.00f, 0.00f,  1.80f)),
                    ("EastYard",       new Vector3( 7.50f, 0.00f,  1.80f)),
                    ("ShedFront",      new Vector3(12.20f, 0.10f, -3.00f)),
                },
            };

            foreach (var kv in routes)
            {
                float sy = SampleGroundY(kv.Value[0].pos.x, kv.Value[0].pos.z, kv.Value[0].pos.y + 3.0f);
                TeleportCC(cc, new Vector3(kv.Value[0].pos.x, sy + 0.10f, kv.Value[0].pos.z));
                yield return SettleFrames(cc, 20);
                Assert.IsTrue(cc.isGrounded, $"{kv.Key} failed to ground at start");

                float minWidth = float.MaxValue;
                string minDesc = "";
                Vector3 prev = cc.transform.position;

                for (int i = 1; i < kv.Value.Length; i++)
                {
                    Vector3 next = kv.Value[i].pos;
                    bool ok = false; Vector3 fp = Vector3.zero; float err = 0f; int frames = 0; string hit = "None";
                    yield return WalkToTarget(cc, next, 4.5f, 0.20f, 450, (s, p, d, f, h) => { ok = s; fp = p; err = d; frames = f; hit = h; });
                    Assert.IsTrue(ok && cc.isGrounded, $"{kv.Key} leg {kv.Value[i - 1].label}->{kv.Value[i].label} failed: pos={VecStr(fp)} hit={hit}");

                    // Measure real lateral clearance width along leg at chest height
                    Vector3 seg = new Vector3(fp.x - prev.x, 0f, fp.z - prev.z);
                    float segLen = seg.magnitude;
                    if (segLen > 0.1f)
                    {
                        Vector3 fwd = seg / segLen;
                        Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
                        int steps = Mathf.Max(2, Mathf.CeilToInt(segLen / 0.25f));
                        for (int s = 0; s <= steps; s++)
                        {
                            float t = (float)s / steps;
                            Vector3 pt = Vector3.Lerp(prev, fp, t);
                            float gy = SampleGroundY(pt.x, pt.z, pt.y + 2.0f);
                            Vector3 origin = new Vector3(pt.x, gy + 1.10f, pt.z);
                            (float dR, string nR) = RaycastIgnoringSelf(origin, right, cc, 20f);
                            (float dL, string nL) = RaycastIgnoringSelf(origin, -right, cc, 20f);
                            float w = dR + dL;
                            if (w < minWidth)
                            {
                                minWidth = w;
                                minDesc = $"{kv.Value[i - 1].label}->{kv.Value[i].label} @ {VecStr(pt)} [{nL}:{dL:F3}m + {nR}:{dR:F3}m]";
                            }
                        }
                    }
                    prev = fp;
                }

                if (kv.Key == "Route3_Yard_to_Generator")
                {
                    var genCol = GameObject.Find("TSF_Prop_Generator").GetComponent<Collider>();
                    float distGen = Vector3.Distance(cc.transform.position, genCol.ClosestPoint(cc.transform.position));
                    sb.AppendLine($"  Generator standoff at route end: {distGen:F3}m");
                    Assert.Less(distGen, 1.2f);
                }
                else if (kv.Key == "Route4_Yard_to_Shed")
                {
                    var shedCol = GameObject.Find("TSF_StorageShed_Structure").GetComponent<Collider>();
                    float distShed = Vector3.Distance(cc.transform.position, shedCol.ClosestPoint(cc.transform.position));
                    sb.AppendLine($"  Shed standoff at route end: {distShed:F3}m");
                    Assert.Less(distShed, 1.2f);
                }

                sb.AppendLine($"  {kv.Key,-28}: PASS | narrowestRealWidth={minWidth:F4}m ({minDesc})");
                Assert.Greater(minWidth, 0.70f, $"{kv.Key} narrower than 0.70m capsule diameter");
            }

            WriteReport("U1f_Test04_World_Routes", sb.ToString());
        }

        // =====================================================================
        // TEST 6(e): Fall-Through Settlement on 20 Random Terrain + 10 Path Points
        // =====================================================================
        [UnityTest]
        public IEnumerator U1f_Test05_Terrain_And_Path_Settlement()
        {
            yield return LoadWorldScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1f TEST05 (6e): SETTLEMENT ON 20 TERRAIN + 10 PATH POINTS (NO FALL-THROUGH) ===");

            var playerGo = GameObject.Find("TSF_PlayerRig");
            var cc = playerGo.GetComponent<CharacterController>();
            DisableManualWalker(playerGo);

            var rng = new System.Random(123);
            var terrainPoints = new List<(float x, float z, float rayY)>();
            int attempts = 0;
            while (terrainPoints.Count < 20 && attempts < 2000)
            {
                attempts++;
                float rx = (float)(rng.NextDouble() * 80.0 - 40.0);
                float rz = (float)(rng.NextDouble() * 80.0 - 40.0);
                if (Physics.Raycast(new Vector3(rx, 40f, rz), Vector3.down, out RaycastHit hit, 80f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider.gameObject.name.StartsWith("TSF_Terrain") && hit.normal.y > 0.7f)
                    {
                        terrainPoints.Add((rx, rz, hit.point.y));
                    }
                }
            }
            Assert.AreEqual(20, terrainPoints.Count, "Failed to find 20 exposed terrain points");

            float worstTerrainErr = 0f;
            for (int i = 0; i < terrainPoints.Count; i++)
            {
                var p = terrainPoints[i];
                TeleportCC(cc, new Vector3(p.x, p.rayY + 0.30f, p.z));
                yield return SettleFrames(cc, 30);
                float err = Mathf.Abs(cc.transform.position.y - p.rayY);
                worstTerrainErr = Mathf.Max(worstTerrainErr, err);
                sb.AppendLine($"  Terrain[{i + 1:D2}] ({p.x:F2}, {p.z:F2}): rayY={p.rayY:F4}m | settledY={cc.transform.position.y:F4}m | err={err:F4}m | grounded={cc.isGrounded}");
                Assert.IsTrue(cc.isGrounded && err < 0.20f, $"Fell through or hung on Terrain[{i + 1}]");
            }

            // 10 path points along Entrance (5) & Escape (5)
            var pathPts = new (string label, float x, float z)[]
            {
                ("PathEnt_1", 5.30f, 48.80f),
                ("PathEnt_2", 3.10f, 41.50f),
                ("PathEnt_3", 1.03f, 35.01f),
                ("PathEnt_4", 0.14f, 20.61f),
                ("PathEnt_5", 2.12f, 10.23f),
                ("PathEsc_1", 5.98f,-12.65f),
                ("PathEsc_2", 4.14f,-16.22f),
                ("PathEsc_3", 5.20f,-19.20f),
                ("PathEsc_4", 4.99f,-25.00f),
                ("PathEsc_5", 9.66f,-34.74f),
            };
            float worstPathErr = 0f;
            foreach (var pp in pathPts)
            {
                float gy = SampleGroundY(pp.x, pp.z, 20f);
                TeleportCC(cc, new Vector3(pp.x, gy + 0.30f, pp.z));
                yield return SettleFrames(cc, 30);
                float err = Mathf.Abs(cc.transform.position.y - gy);
                worstPathErr = Mathf.Max(worstPathErr, err);
                sb.AppendLine($"  {pp.label,-10} ({pp.x:F2}, {pp.z:F2}): groundY={gy:F4}m | settledY={cc.transform.position.y:F4}m | err={err:F4}m | grounded={cc.isGrounded}");
                Assert.IsTrue(cc.isGrounded && err < 0.20f, $"Fell through or hung on {pp.label}");
            }
            sb.AppendLine($"  Max settle delta: terrain={worstTerrainErr:F4}m, paths={worstPathErr:F4}m");
            WriteReport("U1f_Test05_Settlement", sb.ToString());
        }

        // =====================================================================
        // TEST 6(g): Full World Statistics (Read-Only)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1f_Test06_World_Statistics()
        {
            yield return LoadWorldScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1f TEST06 (6g): FULL WORLD STATISTICS (READ-ONLY) ===");

            var allRenderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include);
            var uniqueMeshes = new HashSet<Mesh>();
            var seenCombined = new HashSet<Mesh>();
            long totalTris = 0;
            long nonCombinedTris = 0;
            int nonCombinedRenderers = 0;
            int combinedRenderers = 0;
            int missingMatSlots = 0;
            foreach (var mr in allRenderers)
            {
                var mf = mr.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    Mesh smMesh = mf.sharedMesh;
                    uniqueMeshes.Add(smMesh);
                    long meshTris = 0;
                    for (int sm = 0; sm < smMesh.subMeshCount; sm++)
                    {
                        meshTris += (long)(smMesh.GetIndexCount(sm) / 3);
                    }
                    if (smMesh.name.StartsWith("Combined Mesh"))
                    {
                        combinedRenderers++;
                        if (seenCombined.Add(smMesh)) totalTris += meshTris;
                    }
                    else
                    {
                        nonCombinedRenderers++;
                        nonCombinedTris += meshTris;
                        totalTris += meshTris;
                    }
                }
                foreach (var m in mr.sharedMaterials)
                {
                    if (m == null) missingMatSlots++;
                }
            }

            var allCols = UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Include);
            int nBox = 0, nCap = 0, nMesh = 0, nSph = 0, nChar = 0, nOther = 0;
            foreach (var c in allCols)
            {
                if (c is BoxCollider) nBox++;
                else if (c is CapsuleCollider) nCap++;
                else if (c is MeshCollider) nMesh++;
                else if (c is SphereCollider) nSph++;
                else if (c is CharacterController) nChar++;
                else nOther++;
            }
            var allLights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include);

            sb.AppendLine($"  Total MeshRenderers : {allRenderers.Length} (direct={nonCombinedRenderers}, staticBatchedU1_to_U1e={combinedRenderers})");
            sb.AppendLine($"  Unique Meshes       : {uniqueMeshes.Count} (direct={uniqueMeshes.Count - seenCombined.Count}, combinedBatches={seenCombined.Count})");
            sb.AppendLine($"  Total Triangles     : {totalTris} (directInstanced={nonCombinedTris}, combinedBatchOnce={totalTris - nonCombinedTris})");
            sb.AppendLine($"  Missing Mat Slots   : {missingMatSlots}");
            sb.AppendLine($"  Colliders Total     : {allCols.Length} (Box={nBox}, Capsule={nCap}, Mesh={nMesh}, Sphere={nSph}, CharCtrl={nChar}, Other={nOther})");
            sb.AppendLine($"  Lights Count        : {allLights.Length}");

            Assert.AreEqual(0, missingMatSlots, "Found missing material slots!");
            WriteReport("U1f_Test06_World_Statistics", sb.ToString());
        }

        // =====================================================================
        // TEST 6(h): Materials Integrity & No Unassigned Renderers
        // =====================================================================
        [UnityTest]
        public IEnumerator U1f_Test07_Materials_And_Setup_Integrity()
        {
            yield return LoadWorldScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1f TEST07 (6h): MATERIALS (17) & RENDERER INTEGRITY ===");

#if UNITY_EDITOR
            string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { MaterialsFolder });
            sb.AppendLine($"  Assets/Art/Materials count: {matGuids.Length}");
            string[] expectedKnown17 =
            {
                "TSF_Mat_Blue_Grey",
                "TSF_Mat_Concrete_Grey",
                "TSF_Mat_Forest_Dark",
                "TSF_Mat_Forest_Light",
                "TSF_Mat_Forest_Mid",
                "TSF_Mat_Glass_Dark",
                "TSF_Mat_Glass_Warm",
                "TSF_Mat_Metal_DarkSteel",
                "TSF_Mat_Metal_Rusted",
                "TSF_Mat_Paper_Aged",
                "TSF_Mat_Soil_Dirt",
                "TSF_Mat_Warm_Light",
                "TSF_Mat_Warm_Light_Emissive",
                "TSF_Mat_Warning_Red",
                "TSF_Mat_Warning_Red_Emissive",
                "TSF_Mat_Wood_Dark",
                "TSF_Mat_Wood_Weathered",
            };
            var actualMatNames = matGuids.Select(g => Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g))).ToHashSet();
            foreach (string matName in expectedKnown17)
            {
                Assert.IsTrue(actualMatNames.Contains(matName), $"Missing known material {matName}");
            }
            var fl = AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/TSF_Mat_Forest_Light.mat");
            Assert.IsNotNull(fl, "Missing TSF_Mat_Forest_Light.mat");
            Color bc = fl.GetColor("_BaseColor");
            sb.AppendLine($"  TSF_Mat_Forest_Light _BaseColor=({bc.r:F6}, {bc.g:F6}, {bc.b:F6}), _Smoothness={fl.GetFloat("_Smoothness"):F3}, _Metallic={fl.GetFloat("_Metallic"):F3}");
            Assert.AreEqual(0.15f, fl.GetFloat("_Smoothness"), 0.005f);
            Assert.AreEqual(0.0f, fl.GetFloat("_Metallic"), 0.001f);
#endif
            var objs = ParseManifestObjects(out _);
            int verifiedRenderers = 0;
            foreach (var kv in objs)
            {
                var mr = GameObject.Find(kv.Key).GetComponent<MeshRenderer>();
                Assert.Greater(mr.sharedMaterials.Length, 0, $"Empty material slots on {kv.Key}");
                Assert.LessOrEqual(mr.sharedMaterials.Length, kv.Value.materials.Length, $"Too many slots on {kv.Key}");
                for (int i = 0; i < mr.sharedMaterials.Length; i++)
                {
                    Assert.IsNotNull(mr.sharedMaterials[i], $"Null material at {kv.Key}[{i}]");
                    Assert.IsTrue(kv.Value.materials.Contains(mr.sharedMaterials[i].name), $"Unexpected material {mr.sharedMaterials[i].name} on {kv.Key}[{i}]");
                }
                verifiedRenderers++;
            }
            sb.AppendLine($"  Verified all {verifiedRenderers}/290 U1f MeshRenderers against manifest materials cleanly.");
            WriteReport("U1f_Test07_Materials_Integrity", sb.ToString());
        }

        // Helpers
        private static float SampleGroundY(float x, float z, float startY)
        {
            foreach (var h in Physics.RaycastAll(new Vector3(x, Mathf.Max(20f, startY), z), Vector3.down, 80f, ~0, QueryTriggerInteraction.Ignore).OrderBy(r => r.distance))
            {
                if (h.collider is TerrainCollider || h.collider.gameObject.name.StartsWith("TSF_Terrain") || h.collider.gameObject.name.Contains("Stairs") || h.collider.gameObject.name.Contains("Porch") || h.collider.gameObject.name.Contains("Floor"))
                    return h.point.y;
            }
            if (Physics.Raycast(new Vector3(x, Mathf.Max(20f, startY), z), Vector3.down, out RaycastHit fb, 80f, ~0, QueryTriggerInteraction.Ignore))
                return fb.point.y;
            return 0f;
        }

        private static (float dist, string hitName) RaycastIgnoringSelf(Vector3 origin, Vector3 dir, CharacterController cc, float maxDist)
        {
            foreach (var h in Physics.RaycastAll(origin, dir, maxDist, ~0, QueryTriggerInteraction.Ignore).OrderBy(r => r.distance))
            {
                if (h.collider.gameObject != cc.gameObject && !h.collider.transform.IsChildOf(cc.transform))
                    return (h.distance, h.collider.name);
            }
            return (maxDist, "None");
        }

        private static float MaxAbsDiff(Vector3 a, Vector3 b) => Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y), Mathf.Abs(a.z - b.z));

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
                vy = cc.isGrounded ? -6.0f : vy - 9.81f * dt;
                cc.Move(new Vector3(horiz.x, vy * dt, horiz.z));
                yield return null;
            }
            Vector3 fp = cc.transform.position;
            float fd = new Vector2(target.x - fp.x, target.z - fp.z).magnitude;
            onDone(fd <= tolXZ, fp, fd, f, tracker.LastHit);
        }

        private static Dictionary<string, ManifestObj> ParseManifestObjects(out Dictionary<string, GroupMeta> groups)
        {
            string json = File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(), ManifestRelativePath), Encoding.UTF8);
            groups = new Dictionary<string, GroupMeta>();
            int gIdx = json.IndexOf("\"groups\"", StringComparison.Ordinal);
            int oIdx = json.IndexOf("\"objects\"", StringComparison.Ordinal);
            string gSub = json.Substring(gIdx, oIdx - gIdx);
            foreach (string gnm in new[] { "TSF_Forest", "TSF_Paths", "TSF_Tower", "TSF_Infrastructure" })
            {
                int k = gSub.IndexOf($"\"{gnm}\"", StringComparison.Ordinal);
                int bminIdx = gSub.IndexOf("\"bounds_min\"", k, StringComparison.Ordinal);
                int bmaxIdx = gSub.IndexOf("\"bounds_max\"", k, StringComparison.Ordinal);
                groups[gnm] = new GroupMeta
                {
                    name = gnm,
                    bmin = ParseFloatArray(gSub, bminIdx),
                    bmax = ParseFloatArray(gSub, bmaxIdx),
                };
            }

            var objs = new Dictionary<string, ManifestObj>();
            string oSub = json.Substring(oIdx);
            int pos = 0;
            while (true)
            {
                int grpIdx = oSub.IndexOf("\"group\"", pos, StringComparison.Ordinal);
                if (grpIdx < 0) break;
                int brace = oSub.LastIndexOf('{', grpIdx);
                int colon = oSub.LastIndexOf(':', brace);
                int q2 = oSub.LastIndexOf('"', colon);
                int q1 = oSub.LastIndexOf('"', q2 - 1);
                string nm = oSub.Substring(q1 + 1, q2 - q1 - 1);

                int gq1 = oSub.IndexOf('"', grpIdx + 7);
                int gq2 = oSub.IndexOf('"', gq1 + 1);
                string grp = oSub.Substring(gq1 + 1, gq2 - gq1 - 1);

                int matIdx = oSub.IndexOf("\"materials\"", grpIdx, StringComparison.Ordinal);
                int bminIdx = oSub.IndexOf("\"blender_bbox_min\"", matIdx, StringComparison.Ordinal);
                int bmaxIdx = oSub.IndexOf("\"blender_bbox_max\"", bminIdx, StringComparison.Ordinal);
                int endBrace = oSub.IndexOf('}', bmaxIdx);

                objs[nm] = new ManifestObj
                {
                    name = nm,
                    group = grp,
                    materials = ParseStringArray(oSub, matIdx),
                    bmin = ParseFloatArray(oSub, bminIdx),
                    bmax = ParseFloatArray(oSub, bmaxIdx),
                };
                pos = endBrace + 1;
            }
            return objs;
        }

        private static float[] ParseFloatArray(string s, int keyIdx)
        {
            int a = s.IndexOf('[', keyIdx);
            int b = s.IndexOf(']', a);
            string[] parts = s.Substring(a + 1, b - a - 1).Split(',');
            return parts.Select(p => float.Parse(p.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        }

        private static string[] ParseStringArray(string s, int keyIdx)
        {
            int a = s.IndexOf('[', keyIdx);
            int b = s.IndexOf(']', a);
            string inner = s.Substring(a + 1, b - a - 1);
            var list = new List<string>();
            int q = 0;
            while (true)
            {
                int s1 = inner.IndexOf('"', q);
                if (s1 < 0) break;
                int s2 = inner.IndexOf('"', s1 + 1);
                if (s2 < 0) break;
                list.Add(inner.Substring(s1 + 1, s2 - s1 - 1));
                q = s2 + 1;
            }
            return list.ToArray();
        }
    }
}
