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
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U1e.PlayMode
{
    public class TSF_U1e_PlayModeTests
    {
        private const string ScenePath = "Assets/Scenes/TSF_U1e_RoomDTest.unity";
        private const string ManifestRelativePath = "BlenderProject/exports/tsf_u1e_manifest.json";
        private const string MarkersRelativePath = "BlenderProject/exports/tsf_roomd_markers.json";
        private const string MaterialsFolder = "Assets/Art/Materials";
        private const string ReportDir = "/tmp/tsf_u1e_reports";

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
            public float[] blender_local_x_axis_world;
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

        private static IEnumerator LoadRoomDScene()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene("TSF_U1e_RoomDTest", LoadSceneMode.Single);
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

        private static void SetDoorD2OpenOnly()
        {
            foreach (var door in UnityEngine.Object.FindObjectsByType<TSF_Door>())
            {
                bool isD2 = door.name.Contains("_D2_") || door.name.StartsWith("D2");
                if (isD2)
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
        // TEST 5(a): Scale, Bounds & Materials of ALL 24 Room D Objects
        // =====================================================================
        [UnityTest]
        public IEnumerator U1e_Test01_Scale_And_Bounds()
        {
            yield return LoadRoomDScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1e TEST01: SCALE, BOUNDS & MATERIALS (24 ROOM D OBJECTS) ===");
            Manifest manifest = LoadManifest();
            MarkersFile markers = LoadMarkers();
            Assert.AreEqual(24, manifest.objects.Length, "Expected 24 objects in tsf_u1e_manifest.json");

#if UNITY_EDITOR
            string[] matFiles = AssetDatabase.FindAssets("t:Material", new[] { MaterialsFolder });
            sb.AppendLine($"Materials count in {MaterialsFolder}: {matFiles.Length}");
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
            var actualMatNames = matFiles.Select(g => Path.GetFileNameWithoutExtension(AssetDatabase.GUIDToAssetPath(g))).ToHashSet();
            foreach (string matName in expectedKnown17)
            {
                Assert.IsTrue(actualMatNames.Contains(matName), $"Missing known material {matName}");
            }
            string hashesPath = Path.Combine(Directory.GetCurrentDirectory(), "Assets/Tests/Data/tsf_material_hashes.json");
            Assert.IsTrue(File.Exists(hashesPath), "Missing Assets/Tests/Data/tsf_material_hashes.json");
            var hashFile = JsonUtility.FromJson<MaterialHashFile>(File.ReadAllText(hashesPath, Encoding.UTF8));
            Assert.IsNotNull(hashFile?.materials, "Failed deserializing tsf_material_hashes.json");
            using (var sha256 = System.Security.Cryptography.SHA256.Create())
            {
                int checkedPrior = 0;
                foreach (var rec in hashFile.materials)
                {
                    if (!rec.is_prior_16) continue;
                    string curMatPath = Path.Combine(Directory.GetCurrentDirectory(), MaterialsFolder, rec.name + ".mat");
                    byte[] hashBytes = sha256.ComputeHash(File.ReadAllBytes(curMatPath));
                    string actualHex = BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
                    Assert.AreEqual(rec.mat_sha256, actualHex, $"Material {rec.name}.mat SHA-256 differs from committed baseline");
                    checkedPrior++;
                }
                Assert.AreEqual(16, checkedPrior, "Expected 16 prior material baseline hashes");
            }
#endif

            int meshCount = 0, emptyCount = 0, invalidSlots = 0;
            foreach (ObjEntry oe in manifest.objects)
            {
                GameObject go = GameObject.Find(oe.name);
                Assert.IsNotNull(go, $"Missing GameObject: {oe.name}");

                if (!string.IsNullOrEmpty(oe.parent))
                {
                    Assert.IsNotNull(go.transform.parent, $"Missing parent on {oe.name}");
                    Assert.AreEqual(oe.parent, go.transform.parent.name, $"Parent mismatch on {oe.name}");
                }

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
                    sb.AppendLine($"  {oe.name,-34} | size={VecStr(vertB.size)} exp={VecStr(expB.size)} | sizeErr={sizeErr*1000f:F3}mm ctrErr={ctrErr*1000f:F3}mm | mats=[{string.Join(",", mr.sharedMaterials.Select(m => m.name))}]");
                    Assert.LessOrEqual(sizeErr, 0.0011f, $"Bounds size error >1mm on {oe.name}: {sizeErr*1000f:F3}mm");
                    Assert.LessOrEqual(ctrErr, 0.0011f, $"Bounds center error >1mm on {oe.name}: {ctrErr*1000f:F3}mm");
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
                    sb.AppendLine($"  {oe.name,-34} | EMPTY pos={VecStr(go.transform.position)} exp={VecStr(expP)} err={posErr*1000f:F3}mm | action={im.action} noise={im.noiseLevel}");
                    Assert.LessOrEqual(posErr, 0.0011f, $"Marker pos error >1mm on {oe.name}");
                }
            }

            Assert.AreEqual(21, meshCount);
            Assert.AreEqual(3, emptyCount);
            Assert.AreEqual(0, invalidSlots, "Found slots without valid TSF_Mat_* material");
            WriteReport("U1e_Test01_Scale_And_Bounds", sb.ToString());
        }

        // =====================================================================
        // TEST 5(b): Collisions (11 Solid Block; 4 No-Solid Pass) & Panel Front
        // =====================================================================
        [UnityTest]
        public IEnumerator U1e_Test02_Collisions_Solid_And_PassThrough()
        {
            yield return LoadRoomDScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1e TEST02: SOLID PROP BLOCKING & NO-COLLIDER PASS-THROUGH ===");
            SetDoorD2OpenOnly();

            var playerGo = GameObject.Find("TSF_PlayerRig");
            var cc = playerGo.GetComponent<CharacterController>();
            DisableManualWalker(playerGo);

            // Solid props (11 items): verify non-trigger solid collider AND CharacterController blocking
            var solidChecks = new (string name, Vector3 start, Vector3 target, string[] tempDisableOthers)[]
            {
                ("TSF_Prop_BreakerPanel",     new Vector3(-4.38f, 0.49f, -5.05f), new Vector3(-4.38f, 0.49f, -5.92f), null),
                ("TSF_Prop_FuseBox",          new Vector3(-4.96f, 0.49f, -5.15f), new Vector3(-4.96f, 0.49f, -5.92f), null),
                ("TSF_Prop_MetalShelf_A",     new Vector3(-3.35f, 0.49f, -5.48f), new Vector3(-2.54f, 0.49f, -5.48f), null),
                ("TSF_Prop_MetalShelf_B",     new Vector3(-3.14f, 0.49f, -4.85f), new Vector3(-3.14f, 0.49f, -5.68f), null),
                ("TSF_Prop_Workbench",        new Vector3(-4.30f, 0.49f, -4.05f), new Vector3(-4.30f, 0.49f, -3.17f), null),
                ("TSF_Prop_Barrel_Fuel",      new Vector3(-5.25f, 0.49f, -3.85f), new Vector3(-5.37f, 0.49f, -3.07f), new[] { "TSF_Prop_Crate_1", "TSF_Prop_Crate_2" }),
                ("TSF_Prop_FireExtinguisher", new Vector3(-4.90f, 0.49f, -3.45f), new Vector3(-4.97f, 0.49f, -2.93f), new[] { "TSF_Prop_Workbench", "TSF_Prop_Barrel_Fuel" }),
                ("TSF_Prop_Crate_1",          new Vector3(-4.50f, 0.49f, -3.95f), new Vector3(-5.35f, 0.49f, -3.95f), new[] { "TSF_Prop_Crate_2" }),
                ("TSF_Prop_Crate_2",          new Vector3(-4.50f, 0.49f, -3.95f), new Vector3(-5.35f, 0.49f, -3.95f), new[] { "TSF_Prop_Crate_1" }),
                ("TSF_Prop_Crate_3",          new Vector3(-4.50f, 0.49f, -4.45f), new Vector3(-5.35f, 0.49f, -4.45f), null),
                ("TSF_Prop_Crate_4",          new Vector3(-4.50f, 0.49f, -4.90f), new Vector3(-5.35f, 0.49f, -4.90f), null),
            };

            foreach (var c in solidChecks)
            {
                GameObject go = GameObject.Find(c.name);
                Assert.IsNotNull(go, $"Missing {c.name}");
                Collider solidCol = go.GetComponents<Collider>().FirstOrDefault(col => !col.isTrigger);
                Assert.IsNotNull(solidCol, $"Missing solid collider on {c.name}");
                if (c.name == "TSF_Prop_Barrel_Fuel")
                    Assert.IsInstanceOf<CapsuleCollider>(solidCol, "Barrel_Fuel should use CapsuleCollider");
                else
                    Assert.IsInstanceOf<BoxCollider>(solidCol);

                var disabledCols = new List<Collider>();
                if (c.tempDisableOthers != null)
                {
                    foreach (string otherName in c.tempDisableOthers)
                    {
                        var otherCol = GameObject.Find(otherName).GetComponents<Collider>().First(col => !col.isTrigger);
                        otherCol.enabled = false;
                        disabledCols.Add(otherCol);
                    }
                }

                TeleportCC(cc, c.start + Vector3.up * 0.12f);
                yield return SettleFrames(cc, 10);
                bool reached = false; Vector3 fp = Vector3.zero; float dist = 0f; string hit = "None";
                yield return WalkToTarget(cc, c.target, 3.0f, 0.12f, 120, (ok, p, d, f, h) => { reached = ok; fp = p; dist = d; hit = h; });

                foreach (var col in disabledCols) col.enabled = true;

                sb.AppendLine($"  SOLID {c.name,-26}: blocked={!reached} stoppedAt={VecStr(fp)} distLeft={dist:F4}m hit={hit}");
                Assert.IsFalse(reached, $"Solid prop {c.name} allowed CharacterController to reach center!");
                Assert.IsTrue(hit.StartsWith(c.name + "@"), $"Expected collision with {c.name}, got {hit}");
            }

            // Can reach BreakerPanel front cleanly (trigger levers don't block CharacterController)
            TeleportCC(cc, new Vector3(-4.38f, 0.49f + 0.12f, -4.95f));
            yield return SettleFrames(cc, 10);
            bool reachedPanelFront = false; Vector3 pfPos = Vector3.zero; float pfDist = 0f; string pfHit = "None";
            yield return WalkToTarget(cc, new Vector3(-4.38f, 0.49f, -5.42f), 3.0f, 0.03f, 90, (ok, p, d, f, h) => { reachedPanelFront = ok; pfPos = p; pfDist = d; pfHit = h; });
            sb.AppendLine($"  Panel front reach (-4.38, -5.42): reached={reachedPanelFront} pos={VecStr(pfPos)} distLeft={pfDist:F4}m hit={pfHit}");
            Assert.IsTrue(reachedPanelFront, $"Blocked reaching BreakerPanel front: pos={pfPos} hit={pfHit}");

            // No-solid-collider items (4 items): PowerConduit, HangingLamp, StatusLamps (0 cols), PowerNote (0 solid cols, 1 trigger)
            foreach (string n in new[] { "TSF_Prop_PowerConduit", "TSF_Prop_HangingLamp", "TSF_Prop_BreakerPanel_StatusLamps" })
            {
                GameObject go = GameObject.Find(n);
                Assert.IsNotNull(go, $"Missing {n}");
                Assert.AreEqual(0, go.GetComponents<Collider>().Length, $"{n} must have 0 colliders");
            }
            var noteGo = GameObject.Find("TSF_Prop_PowerNote");
            Assert.IsNotNull(noteGo);
            Assert.AreEqual(0, noteGo.GetComponents<Collider>().Count(col => !col.isTrigger), "PowerNote must have 0 solid colliders");
            Assert.AreEqual(1, noteGo.GetComponents<Collider>().Count(col => col.isTrigger), "PowerNote must have 1 trigger collider");

            // Walk past/through PowerNote, PowerConduit (underneath/beside), HangingLamp (underneath with Workbench temporarily disabled), and right up to StatusLamps front
            var wbCol = GameObject.Find("TSF_Prop_Workbench").GetComponent<Collider>();
            var passChecks = new (string name, Vector3 start, Vector3 target, bool disableWB)[]
            {
                ("TSF_Prop_PowerNote",              new Vector3(-3.55f, 0.49f, -5.50f), new Vector3(-4.00f, 0.49f, -5.50f), false),
                ("TSF_Prop_PowerConduit",           new Vector3(-4.60f, 0.49f, -5.35f), new Vector3(-4.85f, 0.49f, -5.35f), false),
                ("TSF_Prop_HangingLamp",            new Vector3(-3.80f, 0.49f, -3.45f), new Vector3(-4.75f, 0.49f, -3.45f), true),
                ("TSF_Prop_BreakerPanel_StatusLamps", new Vector3(-4.10f, 0.49f, -5.42f), new Vector3(-4.62f, 0.49f, -5.42f), false),
            };
            foreach (var p in passChecks)
            {
                if (p.disableWB) wbCol.enabled = false;
                TeleportCC(cc, p.start + Vector3.up * 0.12f);
                yield return SettleFrames(cc, 10);
                bool reached = false; Vector3 fp = Vector3.zero; float dist = 0f; string hit = "None";
                yield return WalkToTarget(cc, p.target, 3.0f, 0.08f, 120, (ok, pos, d, f, h) => { reached = ok; fp = pos; dist = d; hit = h; });
                if (p.disableWB) wbCol.enabled = true;
                sb.AppendLine($"  PASS-THROUGH {p.name,-34}: passed={reached} endPos={VecStr(fp)} hit={hit}");
                Assert.IsTrue(reached, $"Failed to pass cleanly past/under {p.name}: hit={hit}");
            }

            WriteReport("U1e_Test02_Collisions", sb.ToString());
        }

        // =====================================================================
        // TEST 5(c): Routes With D2 Open & Narrowest REAL Free Widths
        // =====================================================================
        [UnityTest]
        public IEnumerator U1e_Test03_Routes_D2_Open_And_Free_Widths()
        {
            yield return LoadRoomDScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1e TEST03: ROOM D ROUTES (D2 OPEN, OTHERS DEFAULT CLOSED) & REAL FREE WIDTHS ===");
            SetDoorD2OpenOnly();

            var playerGo = GameObject.Find("TSF_PlayerRig");
            var cc = playerGo.GetComponent<CharacterController>();
            DisableManualWalker(playerGo);

            var routes = new Dictionary<string, (string label, Vector3 pos)[]>
            {
                ["Route1_A_D2_BreakerPanel"] = new[]
                {
                    ("RoomA_Center",    new Vector3( 0.00f, 0.49f, -4.42f)),
                    ("D2_Threshold",    new Vector3(-2.17f, 0.49f, -4.44f)),
                    ("Past_D2_Tip",     new Vector3(-3.55f, 0.49f, -4.44f)),
                    ("PanelFront",      new Vector3(-4.38f, 0.49f, -5.40f)),
                },
                ["Route2_A_D2_FuseBox"] = new[]
                {
                    ("RoomA_Center",    new Vector3( 0.00f, 0.49f, -4.42f)),
                    ("D2_Threshold",    new Vector3(-2.17f, 0.49f, -4.44f)),
                    ("Past_D2_Tip",     new Vector3(-3.55f, 0.49f, -4.44f)),
                    ("FuseBoxFront",    new Vector3(-4.94f, 0.49f, -5.44f)),
                },
                ["Route3_A_D2_PowerNote"] = new[]
                {
                    ("RoomA_Center",    new Vector3( 0.00f, 0.49f, -4.42f)),
                    ("D2_Threshold",    new Vector3(-2.17f, 0.49f, -4.44f)),
                    ("Past_D2_Tip",     new Vector3(-3.55f, 0.49f, -4.44f)),
                    ("PowerNoteFront",  new Vector3(-3.84f, 0.49f, -5.40f)),
                },
                ["Route4_A_D2_Workbench"] = new[]
                {
                    ("RoomA_Center",    new Vector3( 0.00f, 0.49f, -4.42f)),
                    ("D2_Threshold",    new Vector3(-2.17f, 0.49f, -4.44f)),
                    ("Past_D2_Tip",     new Vector3(-3.55f, 0.49f, -4.44f)),
                    ("SouthTurn",       new Vector3(-3.65f, 0.49f, -3.86f)),
                    ("WorkbenchFront",  new Vector3(-4.30f, 0.49f, -3.86f)),
                },
                ["Route5_A_D2_Z1_Pocket"] = new[]
                {
                    ("RoomA_Center",    new Vector3( 0.00f, 0.49f, -4.42f)),
                    ("D2_Threshold",    new Vector3(-2.17f, 0.49f, -4.44f)),
                    ("Past_D2_Tip",     new Vector3(-3.60f, 0.49f, -4.44f)),
                    ("South_Of_D2",     new Vector3(-3.60f, 0.49f, -3.86f)),
                    ("Around_LeafTip",  new Vector3(-3.36f, 0.49f, -3.38f)),
                    ("Z1_Pocket",       new Vector3(-2.74f, 0.49f, -3.30f)),
                },
            };

            foreach (var kv in routes)
            {
                yield return VerifyRouteAndMeasureWidth(cc, kv.Key, kv.Value, sb);
            }

            WriteReport("U1e_Test03_Routes", sb.ToString());
        }

        private static IEnumerator VerifyRouteAndMeasureWidth(
            CharacterController cc, string routeName, (string label, Vector3 pos)[] waypoints, StringBuilder sb)
        {
            TeleportCC(cc, waypoints[0].pos + Vector3.up * 0.12f);
            yield return SettleFrames(cc, 15);
            Assert.IsTrue(cc.isGrounded, $"{routeName} failed to ground at start");

            float minOverallWidth = float.MaxValue;
            string minOverallDesc = "";
            float minInteriorWidth = float.MaxValue;
            string minInteriorDesc = "";

            Vector3 prev = waypoints[0].pos;
            for (int i = 1; i < waypoints.Length; i++)
            {
                Vector3 next = waypoints[i].pos;
                bool ok = false; Vector3 fp = Vector3.zero; float err = 0f; int frames = 0; string hit = "None";
                yield return WalkToTarget(cc, next, 3.5f, 0.12f, 240, (s, p, d, f, h) => { ok = s; fp = p; err = d; frames = f; hit = h; });
                Assert.IsTrue(ok && cc.isGrounded, $"{routeName} leg {waypoints[i-1].label}->{waypoints[i].label} failed: pos={VecStr(fp)} hit={hit}");

                Vector3 seg = new Vector3(next.x - prev.x, 0f, next.z - prev.z);
                float segLen = seg.magnitude;
                if (segLen > 0.05f)
                {
                    Vector3 fwd = seg / segLen;
                    Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
                    int steps = Mathf.Max(2, Mathf.CeilToInt(segLen / 0.10f));
                    for (int s = 0; s <= steps; s++)
                    {
                        Vector3 pt = Vector3.Lerp(prev, next, (float)s / steps);
                        float probeY = pt.y + 0.71f; // chest height 1.20m
                        Vector3 origin = new Vector3(pt.x, probeY, pt.z);
                        float dR = 10f; string nR = "None";
                        foreach (var h in Physics.RaycastAll(origin, right, 10f, ~0, QueryTriggerInteraction.Ignore).OrderBy(r => r.distance))
                        {
                            if (h.collider.gameObject != cc.gameObject && !h.collider.transform.IsChildOf(cc.transform))
                            { dR = h.distance; nR = h.collider.name; break; }
                        }
                        float dL = 10f; string nL = "None";
                        foreach (var h in Physics.RaycastAll(origin, -right, 10f, ~0, QueryTriggerInteraction.Ignore).OrderBy(r => r.distance))
                        {
                            if (h.collider.gameObject != cc.gameObject && !h.collider.transform.IsChildOf(cc.transform))
                            { dL = h.distance; nL = h.collider.name; break; }
                        }
                        float w = dR + dL;
                        if (w < minOverallWidth)
                        {
                            minOverallWidth = w;
                            minOverallDesc = $"{waypoints[i-1].label}->{waypoints[i].label} @ {VecStr(pt)} [{nL}:{dL:F3}m + {nR}:{dR:F3}m]";
                        }
                        if (pt.x <= -3.30f && w < minInteriorWidth)
                        {
                            minInteriorWidth = w;
                            minInteriorDesc = $"{waypoints[i-1].label}->{waypoints[i].label} @ {VecStr(pt)} [{nL}:{dL:F3}m + {nR}:{dR:F3}m]";
                        }
                    }
                }
                prev = next;
            }

            sb.AppendLine($"  {routeName,-26}: PASS | minOverallWidth={minOverallWidth:F4}m ({minOverallDesc}) | pastD2TipWidth={minInteriorWidth:F4}m ({minInteriorDesc})");
            Assert.Greater(minOverallWidth, 0.70f, $"{routeName} narrower than 0.70m capsule diameter");
        }

        // =====================================================================
        // TEST 5(d): Breaker Lever Pivots (+40 & -40 deg around X parallel to P3)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1e_Test04_Lever_Pivots()
        {
            yield return LoadRoomDScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1e TEST04: BREAKER LEVER PIVOTS (+40 / -40 DEG AROUND HORIZONTAL X AXIS) ===");

            var switchBounds = new List<Bounds>();
            for (int i = 1; i <= 6; i++)
            {
                string sName = $"TSF_Prop_BreakerPanel_Switch_{i}";
                GameObject sw = GameObject.Find(sName);
                Assert.IsNotNull(sw, $"Missing {sName}");
                Assert.AreEqual("TSF_Prop_BreakerPanel", sw.transform.parent.name);

                var mr = sw.GetComponent<MeshRenderer>();
                var trig = sw.GetComponent<BoxCollider>();
                Assert.IsNotNull(trig);
                Assert.IsTrue(trig.isTrigger);
                Assert.AreEqual(LayerMask.NameToLayer("Interactable"), sw.layer);
                switchBounds.Add(trig.bounds);

                Vector3 worldAxis = sw.transform.right; // Horizontal axis parallel to P3 wall
                Assert.LessOrEqual(Mathf.Abs(worldAxis.y), 0.001f, $"{sName} axis not horizontal: {worldAxis}");
                Assert.LessOrEqual(Mathf.Abs(worldAxis.z), 0.001f, $"{sName} axis not parallel to P3 wall: {worldAxis}");

                Vector3 p0 = sw.transform.position;
                Vector3 c0 = mr.bounds.center;
                Quaternion r0 = sw.transform.localRotation;

                // +40 degrees
                sw.transform.Rotate(Vector3.right, 40f, Space.Self);
                Physics.SyncTransforms();
                float shiftPosPlusMm = Vector3.Distance(p0, sw.transform.position) * 1000f;
                float shiftCtrPlusMm = Vector3.Distance(c0, mr.bounds.center) * 1000f;

                // Reset and rotate -40 degrees
                sw.transform.localRotation = r0;
                sw.transform.Rotate(Vector3.right, -40f, Space.Self);
                Physics.SyncTransforms();
                float shiftPosMinusMm = Vector3.Distance(p0, sw.transform.position) * 1000f;
                float shiftCtrMinusMm = Vector3.Distance(c0, mr.bounds.center) * 1000f;

                sb.AppendLine($"  {sName}: axisWorld={VecStr(worldAxis)} | trigSize={VecStr(trig.bounds.size)} | +40deg: pivotShift={shiftPosPlusMm:F4}mm arc={shiftCtrPlusMm:F2}mm | -40deg: pivotShift={shiftPosMinusMm:F4}mm arc={shiftCtrMinusMm:F2}mm");
                Assert.LessOrEqual(shiftPosPlusMm, 1.0f);
                Assert.LessOrEqual(shiftPosMinusMm, 1.0f);
                Assert.Greater(shiftCtrPlusMm, 5.0f, $"{sName} lever +40deg didn't swing geometry");
                Assert.Greater(shiftCtrMinusMm, 5.0f, $"{sName} lever -40deg didn't swing geometry");
            }

            // Confirm adjacent switch trigger colliders DO NOT overlap
            float minTriggerGap = float.MaxValue;
            for (int i = 1; i < switchBounds.Count; i++)
            {
                // Switches run along -X in Unity (-4.155 to -4.605)
                float gap = Mathf.Max(0f, switchBounds[i - 1].min.x - switchBounds[i].max.x);
                Assert.IsFalse(switchBounds[i - 1].Intersects(switchBounds[i]), $"Switch trigger {i} & {i + 1} overlap!");
                minTriggerGap = Mathf.Min(minTriggerGap, gap);
            }
            sb.AppendLine($"  Adjacent switch trigger gap (min across 5 pairs): {minTriggerGap*1000f:F2}mm (no overlap)");
            Assert.Greater(minTriggerGap, 0.005f);

            WriteReport("U1e_Test04_Lever_Pivots", sb.ToString());
        }

        // =====================================================================
        // TEST 5(e): Interaction Raycasts (0.6m & 1.0m from Panel, Eye 1.62m)
        // =====================================================================
        [UnityTest]
        public IEnumerator U1e_Test05_Interaction_Raycast_Sanity()
        {
            yield return LoadRoomDScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1e TEST05: INTERACTION RAYCASTS (0.6m & 1.0m STANDOFF, EYE 1.62m ABOVE FLOOR) ===");

            Bounds panelB = GameObject.Find("TSF_Prop_BreakerPanel").GetComponent<MeshRenderer>().bounds;
            float panelFrontZ = panelB.max.z; // South face facing Room D center (+Z in Unity, ~ -5.828)
            float panelCenterX = panelB.center.x; // ~ -4.380
            float floorY = GameObject.Find("TSF_Int_Floor_D").GetComponent<Collider>().bounds.max.y; // 0.490
            float camY = floorY + 1.62f; // 2.110m
            int interactMask = LayerMask.GetMask("Interactable");

            var targets = new List<string>
            {
                "TSF_Prop_BreakerPanel_Switch_1",
                "TSF_Prop_BreakerPanel_Switch_2",
                "TSF_Prop_BreakerPanel_Switch_3",
                "TSF_Prop_BreakerPanel_Switch_4",
                "TSF_Prop_BreakerPanel_Switch_5",
                "TSF_Prop_BreakerPanel_Switch_6",
                "TSF_Prop_FuseBox",
                "TSF_Prop_PowerNote",
            };

            foreach (float standoff in new[] { 0.60f, 1.00f })
            {
                Vector3 camPos = new Vector3(panelCenterX, camY, panelFrontZ + standoff);
                sb.AppendLine($"  -- Standoff {standoff:F2}m (camPos={VecStr(camPos)}, panelFrontZ={panelFrontZ:F4}) --");
                foreach (string tName in targets)
                {
                    GameObject tGo = GameObject.Find(tName);
                    Collider trigCol = tGo.GetComponents<Collider>().First(c => c.isTrigger);
                    Vector3 aimPt = trigCol.bounds.center;
                    Vector3 dir = (aimPt - camPos).normalized;
                    float horizLen = new Vector2(dir.x, dir.z).magnitude;
                    float downAngleDeg = Mathf.Atan2(-dir.y, horizLen) * Mathf.Rad2Deg;

                    bool hitAny = Physics.Raycast(camPos, dir, out RaycastHit rhAll, 5.0f, ~0, QueryTriggerInteraction.Collide);
                    bool hitLayer = Physics.Raycast(camPos, dir, out RaycastHit rhLayer, 5.0f, interactMask, QueryTriggerInteraction.Collide);

                    // Check for any distance tie (<= 1mm) with another collider (solid vs trigger)
                    RaycastHit[] allHits = Physics.RaycastAll(camPos, dir, 5.0f, ~0, QueryTriggerInteraction.Collide).OrderBy(h => h.distance).ToArray();
                    bool occludedOrTied = !hitAny || rhAll.collider.gameObject != tGo;
                    if (allHits.Length >= 2 && Mathf.Abs(allHits[1].distance - allHits[0].distance) < 0.001f && !allHits[1].collider.isTrigger)
                    {
                        occludedOrTied = true;
                    }

                    sb.AppendLine($"    Target={tName,-31} | AllHit={(hitAny ? rhAll.collider.gameObject.name : "MISS")} (trig={(hitAny && rhAll.collider.isTrigger)}) | InteractHit={(hitLayer ? rhLayer.collider.gameObject.name : "MISS")} | dist={(hitLayer ? rhLayer.distance : -1f):F4}m | downAngle={downAngleDeg:F2}deg | occludedOrTied={occludedOrTied}");
                    Assert.IsFalse(occludedOrTied, $"Target {tName} at {standoff}m was occluded or tied!");
                    Assert.IsTrue(hitLayer && rhLayer.collider.gameObject == tGo, $"Interactable layer ray missed {tName}");
                }
            }

            WriteReport("U1e_Test05_Interaction_Raycasts", sb.ToString());
        }

        // =====================================================================
        // TEST 5(f): WIN_FR & WIN_E1 9x5 Window Ray Grids & Max Tops <= 1.351
        // =====================================================================
        [UnityTest]
        public IEnumerator U1e_Test06_Window_Rule_And_Tops()
        {
            yield return LoadRoomDScene();
            var sb = new StringBuilder();
            sb.AppendLine("=== U1e TEST06: WIN_FR / WIN_E1 9x5 GLASS RAY GRIDS & TOP HEIGHTS ===");

            // Verify tops <= 1.351m world for Workbench, Crate_2, and Barrel_Fuel
            foreach (string topName in new[] { "TSF_Prop_Workbench", "TSF_Prop_Crate_2", "TSF_Prop_Barrel_Fuel" })
            {
                MeshFilter mf = GameObject.Find(topName).GetComponent<MeshFilter>();
                Bounds vb = mf.sharedMesh.isReadable ? ComputeWorldVertexBounds(mf) : GameObject.Find(topName).GetComponent<MeshRenderer>().bounds;
                sb.AppendLine($"  {topName,-22}: topY={vb.max.y:F4}m (limit <= 1.3510m)");
                Assert.LessOrEqual(vb.max.y, 1.351f, $"{topName} topY exceeded 1.351m!");
            }

            // From middle of Room D at eye height (4.00, 1.62+0.49=2.11, -4.36) -> (-4.00, 2.11, -4.36)
            Vector3 midEye = new Vector3(-4.00f, 2.11f, -4.36f);

            // WIN_FR glass span in Unity: X[-4.40, -2.60], Y[1.39, 2.57], Z=-2.74
            int frUnblocked = 0;
            int frBlocked = 0;
            for (int ix = 0; ix < 9; ix++)
            {
                float gx = Mathf.Lerp(-4.40f, -2.60f, ix / 8f);
                for (int iy = 0; iy < 5; iy++)
                {
                    float gy = Mathf.Lerp(1.39f, 2.57f, iy / 4f);
                    Vector3 pt = new Vector3(gx, gy, -2.74f);
                    Vector3 dir = (pt - midEye).normalized;
                    float dist = Vector3.Distance(midEye, pt);
                    bool hit = Physics.Raycast(midEye, dir, out RaycastHit rh, dist - 0.02f, ~0, QueryTriggerInteraction.Ignore);
                    if (hit && rh.collider.transform.root.name.Contains("TSF_RoomD_Props"))
                    {
                        frBlocked++;
                        sb.AppendLine($"  WIN_FR ray({ix},{iy}) BLOCKED by {rh.collider.name} at {VecStr(rh.point)}");
                    }
                    else
                    {
                        frUnblocked++;
                    }
                }
            }
            sb.AppendLine($"  WIN_FR 9x5 glass grid: unblocked={frUnblocked}/45 ({100f * frUnblocked / 45f:F1}%), RoomD_blocked={frBlocked}");

            // WIN_E1 glass span in Unity: X=-5.76, Y[1.39, 2.57], Z[-5.80, -4.00]
            int e1Unblocked = 0;
            int e1Blocked = 0;
            for (int iz = 0; iz < 9; iz++)
            {
                float gz = Mathf.Lerp(-5.80f, -4.00f, iz / 8f);
                for (int iy = 0; iy < 5; iy++)
                {
                    float gy = Mathf.Lerp(1.39f, 2.57f, iy / 4f);
                    Vector3 pt = new Vector3(-5.76f, gy, gz);
                    Vector3 dir = (pt - midEye).normalized;
                    float dist = Vector3.Distance(midEye, pt);
                    bool hit = Physics.Raycast(midEye, dir, out RaycastHit rh, dist - 0.02f, ~0, QueryTriggerInteraction.Ignore);
                    if (hit && rh.collider.transform.root.name.Contains("TSF_RoomD_Props"))
                    {
                        e1Blocked++;
                        sb.AppendLine($"  WIN_E1 ray({iz},{iy}) BLOCKED by {rh.collider.name} at {VecStr(rh.point)}");
                    }
                    else
                    {
                        e1Unblocked++;
                    }
                }
            }
            sb.AppendLine($"  WIN_E1 9x5 glass grid: unblocked={e1Unblocked}/45 ({100f * e1Unblocked / 45f:F1}%), RoomD_blocked={e1Blocked}");

            Assert.AreEqual(0, frBlocked, "Room D props blocked WIN_FR glass rays!");
            Assert.AreEqual(0, e1Blocked, "Room D props blocked WIN_E1 glass rays!");
            WriteReport("U1e_Test06_Window_Rule_And_Tops", sb.ToString());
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

        [Serializable]
        private class MaterialHashRecord
        {
            public string name;
            public string mat_sha256;
            public string meta_sha256;
            public bool is_prior_16;
        }

        [Serializable]
        private class MaterialHashFile
        {
            public MaterialHashRecord[] materials;
        }
    }
}
