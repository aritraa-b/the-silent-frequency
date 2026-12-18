using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using TSF.Audio;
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
    public class TSF_U2a_CloseoutTests
    {
        private const string ScenePath = "Assets/Scenes/TSF_U2a_PlayerTest.unity";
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

        private static (TSF_PlayerMotor motor, TSF_CursorLock cursor, TSF_TestPlayerInput input) AttachTestInput()
        {
            var go = GameObject.Find("TSF_Player");
            Assert.IsNotNull(go, "Missing TSF_Player in scene");

            var inputSys = go.GetComponent<TSF_InputSystemPlayerInput>();
            if (inputSys != null) inputSys.enabled = false;

            var testInput = new TSF_TestPlayerInput();
            var motor = go.GetComponent<TSF_PlayerMotor>();
            var look = go.GetComponent<TSF_PlayerLook>();
            var cursor = go.GetComponent<TSF_CursorLock>();

            Assert.IsNotNull(motor);
            Assert.IsNotNull(look);
            Assert.IsNotNull(cursor);

            motor.SetInputProvider(testInput);
            look.SetInputProvider(testInput);
            cursor.SetInputProvider(testInput);
            cursor.SetLocked(true);

            return (motor, cursor, testInput);
        }

        private static void WriteReport(string name, string text)
        {
            File.WriteAllText(Path.Combine(ReportDir, name + ".txt"), text, Encoding.UTF8);
            Debug.Log(text);
        }

        private static string VecStr(Vector3 v) => $"({v.x:F4}, {v.y:F4}, {v.z:F4})";

        // =====================================================================
        // JOB 3: Eye Height & Capsule Bottom Audit in Room A (Report Only)
        // =====================================================================
        [UnityTest]
        public IEnumerator U2a_Test10_RoomA_EyeHeight_Audit()
        {
            yield return LoadPlayerScene();
            var (motor, _, input) = AttachTestInput();
            CharacterController cc = motor.Controller;
            Transform camT = motor.CameraTransform;
            Assert.IsNotNull(cc);
            Assert.IsNotNull(camT);

            GameObject floorAGo = GameObject.Find("TSF_Int_Floor_A");
            Assert.IsNotNull(floorAGo, "TSF_Int_Floor_A not found");
            Collider floorACol = floorAGo.GetComponent<Collider>();
            Assert.IsNotNull(floorACol, "TSF_Int_Floor_A missing Collider");

            Vector3 probePt = new Vector3(0.0f, 1.5f, -4.42f);
            bool hitFloor = floorACol.Raycast(new Ray(probePt, Vector3.down), out RaycastHit floorHit, 3.0f);
            Assert.IsTrue(hitFloor, "Downward ray at Room A center missed TSF_Int_Floor_A");
            float floorTopY = floorHit.point.y;

            motor.ResetVelocityAndPose(new Vector3(0.0f, floorTopY + 0.20f, -4.42f), 0f);
            input.ResetAll();
            for (int i = 0; i < 30; i++) yield return null;

            Assert.IsTrue(motor.IsGrounded, "TSF_Player failed to ground in Room A standing");

            bool standGrounded = motor.IsGrounded;
            bool standCrouching = motor.IsCrouching;
            float standHeight = cc.height;
            float standCenterY = cc.center.y;
            float standRootY = cc.transform.position.y;
            float standGeoBottomY = standRootY + standCenterY - standHeight * 0.5f;
            float standBoundsMinY = cc.bounds.min.y;
            float standCamLocalY = camT.localPosition.y;
            float standCamWorldY = camT.position.y;
            float standEyeAboveFloor = standCamWorldY - floorTopY;

            // Crouch in Room A and settle past transition (0.15s)
            input.CrouchHeld = true;
            for (int i = 0; i < 30; i++) yield return null;

            Assert.IsTrue(motor.IsGrounded, "TSF_Player failed to stay grounded in Room A crouched");

            bool crouchGrounded = motor.IsGrounded;
            bool crouchCrouching = motor.IsCrouching;
            float crouchHeight = cc.height;
            float crouchCenterY = cc.center.y;
            float crouchRootY = cc.transform.position.y;
            float crouchGeoBottomY = crouchRootY + crouchCenterY - crouchHeight * 0.5f;
            float crouchBoundsMinY = cc.bounds.min.y;
            float crouchCamLocalY = camT.localPosition.y;
            float crouchCamWorldY = camT.position.y;
            float crouchEyeAboveFloor = crouchCamWorldY - floorTopY;

            var sb = new StringBuilder();
            sb.AppendLine("=== U2a TEST10: ROOM A EYE HEIGHT & CAPSULE BOTTOM AUDIT (REPORT ONLY) ===");
            sb.AppendLine($"  Floor_A Collider.bounds.max.y = {floorACol.bounds.max.y:F4} m | Raycast Floor Top Y = {floorTopY:F4} m");
            sb.AppendLine($"  CharacterController: skinWidth = {cc.skinWidth:F4} m | radius = {cc.radius:F4} m");
            sb.AppendLine($"  [STANDING] isGrounded={standGrounded} isCrouching={standCrouching} height={standHeight:F4} m centerY={standCenterY:F4} m");
            sb.AppendLine($"    rootTransformY         = {standRootY:F4} m (delta above floor = {standRootY - floorTopY:+0.0000;-0.0000} m)");
            sb.AppendLine($"    capsuleGeoBottomY      = {standGeoBottomY:F4} m (delta above floor = {standGeoBottomY - floorTopY:+0.0000;-0.0000} m)");
            sb.AppendLine($"    cc.bounds.min.y        = {standBoundsMinY:F4} m (delta above floor = {standBoundsMinY - floorTopY:+0.0000;-0.0000} m)");
            sb.AppendLine($"    cameraLocalY           = {standCamLocalY:F4} m | cameraWorldY = {standCamWorldY:F4} m");
            sb.AppendLine($"    eyeHeightAboveFloor    = {standEyeAboveFloor:F4} m vs design 1.6200 m (delta = {standEyeAboveFloor - 1.62f:+0.0000;-0.0000} m)");
            sb.AppendLine($"  [CROUCHED] isGrounded={crouchGrounded} isCrouching={crouchCrouching} height={crouchHeight:F4} m centerY={crouchCenterY:F4} m");
            sb.AppendLine($"    rootTransformY         = {crouchRootY:F4} m (delta above floor = {crouchRootY - floorTopY:+0.0000;-0.0000} m)");
            sb.AppendLine($"    capsuleGeoBottomY      = {crouchGeoBottomY:F4} m (delta above floor = {crouchGeoBottomY - floorTopY:+0.0000;-0.0000} m)");
            sb.AppendLine($"    cc.bounds.min.y        = {crouchBoundsMinY:F4} m (delta above floor = {crouchBoundsMinY - floorTopY:+0.0000;-0.0000} m)");
            sb.AppendLine($"    cameraLocalY           = {crouchCamLocalY:F4} m | cameraWorldY = {crouchCamWorldY:F4} m");
            sb.AppendLine($"    eyeHeightAboveFloor    = {crouchEyeAboveFloor:F4} m vs design 1.0000 m (delta = {crouchEyeAboveFloor - 1.00f:+0.0000;-0.0000} m)");

            WriteReport("U2a_Test10_EyeHeight_Audit", sb.ToString());
        }

        // =====================================================================
        // JOB 5: World Boundary, Edge Walk-Off & Steepest Terrain Slope Within 5m of Paths
        // =====================================================================
        [UnityTest]
        public IEnumerator U2a_Test11_WorldBoundary_And_PathSlopes()
        {
            yield return LoadPlayerScene();
            var (motor, _, input) = AttachTestInput();
            CharacterController cc = motor.Controller;

            GameObject terrainGo = GameObject.Find("TSF_Terrain");
            Assert.IsNotNull(terrainGo, "TSF_Terrain not found");
            MeshFilter terrainMf = terrainGo.GetComponent<MeshFilter>();
            MeshCollider terrainMc = terrainGo.GetComponent<MeshCollider>();
            MeshRenderer terrainMr = terrainGo.GetComponent<MeshRenderer>();
            Assert.IsNotNull(terrainMf);
            Assert.IsNotNull(terrainMc);
            Assert.IsNotNull(terrainMr);

            Bounds tMrB = terrainMr.bounds;
            Bounds tMcB = terrainMc.bounds;

            var sb = new StringBuilder();
            sb.AppendLine("=== U2a TEST11: WORLD BOUNDARY, COLLIDERS, WALK-OFF & PATH SLOPES (READ-ONLY) ===");
            sb.AppendLine($"  TSF_Terrain MeshRenderer.bounds: min={VecStr(tMrB.min)}, max={VecStr(tMrB.max)}, size={VecStr(tMrB.size)}");
            sb.AppendLine($"  TSF_Terrain MeshCollider.bounds: min={VecStr(tMcB.min)}, max={VecStr(tMcB.max)}");

            // 1. Sample 4 outer edge heights (inset 0.05m so ray intersects edge quads)
            float minX = tMcB.min.x, maxX = tMcB.max.x;
            float minZ = tMcB.min.z, maxZ = tMcB.max.z;
            var edgeSpecs = new (string name, bool fixX, float fixedVal, float rangeMin, float rangeMax)[]
            {
                ("NorthEdge (+Z)", false, maxZ - 0.05f, minX + 0.05f, maxX - 0.05f),
                ("SouthEdge (-Z)", false, minZ + 0.05f, minX + 0.05f, maxX - 0.05f),
                ("EastEdge  (+X)", true,  maxX - 0.05f, minZ + 0.05f, maxZ - 0.05f),
                ("WestEdge  (-X)", true,  minX + 0.05f, minZ + 0.05f, maxZ - 0.05f),
            };
            foreach (var es in edgeSpecs)
            {
                float eMinY = float.MaxValue, eMaxY = float.MinValue;
                int hits = 0;
                int nSamples = 100;
                for (int i = 0; i <= nSamples; i++)
                {
                    float t = (float)i / nSamples;
                    float v = Mathf.Lerp(es.rangeMin, es.rangeMax, t);
                    float rx = es.fixX ? es.fixedVal : v;
                    float rz = es.fixX ? v : es.fixedVal;
                    if (terrainMc.Raycast(new Ray(new Vector3(rx, 50f, rz), Vector3.down), out RaycastHit h, 100f))
                    {
                        hits++;
                        if (h.point.y < eMinY) eMinY = h.point.y;
                        if (h.point.y > eMaxY) eMaxY = h.point.y;
                    }
                }
                sb.AppendLine($"  {es.name}: hits={hits}/{nSamples + 1}, edgeY=[{eMinY:F4}, {eMaxY:F4}] m");
            }

            // 2. Check ALL colliders in scene for anything beyond or within 2m of TSF_Terrain perimeter edges
            Collider[] allCols = UnityEngine.Object.FindObjectsByType<Collider>();
            var beyondEdge = new List<string>();
            var nearEdge = new List<string>();
            foreach (var col in allCols)
            {
                if (col == cc || col == terrainMc) continue;
                Bounds cb = col.bounds;
                bool outside = cb.min.x < minX - 0.01f || cb.max.x > maxX + 0.01f || cb.min.z < minZ - 0.01f || cb.max.z > maxZ + 0.01f;
                bool nearPerimeter = cb.min.x <= minX + 2.0f || cb.max.x >= maxX - 2.0f || cb.min.z <= minZ + 2.0f || cb.max.z >= maxZ - 2.0f;
                if (outside)
                    beyondEdge.Add($"{col.gameObject.name}(trig={col.isTrigger}, min={VecStr(cb.min)}, max={VecStr(cb.max)})");
                else if (nearPerimeter)
                    nearEdge.Add($"{col.gameObject.name}(trig={col.isTrigger}, min={VecStr(cb.min)}, max={VecStr(cb.max)})");
            }
            sb.AppendLine($"  Total scene Colliders (incl. CharacterController): {allCols.Length}");
            sb.AppendLine($"  Colliders extending BEYOND TSF_Terrain XZ bounds: {beyondEdge.Count}");
            foreach (var s in beyondEdge) sb.AppendLine($"    [BEYOND] {s}");
            sb.AppendLine($"  Colliders within 2.0m INSIDE TSF_Terrain perimeter edges: {nearEdge.Count}");
            foreach (var s in nearEdge) sb.AppendLine($"    [NEAR_EDGE<=2m] {s}");

            // 3. Test walking TSF_Player off +Z North Edge near Entrance path (X = 5.30, starting Z = maxZ - 3.0m walking +Z yaw=0)
            float walkX = 5.30f;
            float startZ = maxZ - 3.0f;
            Assert.IsTrue(terrainMc.Raycast(new Ray(new Vector3(walkX, 50f, startZ), Vector3.down), out RaycastHit walkStartHit, 100f),
                "Downward ray at walk-off start missed terrain");
            motor.ResetVelocityAndPose(new Vector3(walkX, walkStartHit.point.y + 0.25f, startZ), 0f);
            input.ResetAll();
            for (int i = 0; i < 20; i++) yield return null;
            Vector3 settledStart = motor.transform.position;
            sb.AppendLine($"  Walk-off start: pos={VecStr(settledStart)} | terrainY={walkStartHit.point.y:F4} m | isGrounded={motor.IsGrounded}");

            input.Move = Vector2.up; // +Z (yaw=0)
            int crossedFrame = -1;
            Vector3 crossedPos = Vector3.zero;
            bool crossedGrounded = true;
            for (int f = 1; f <= 200; f++)
            {
                yield return null;
                if (crossedFrame < 0 && motor.transform.position.z > maxZ)
                {
                    crossedFrame = f;
                    crossedPos = motor.transform.position;
                    crossedGrounded = motor.IsGrounded;
                }
            }
            Vector3 endPos = motor.transform.position;
            sb.AppendLine($"  Walk-off crossing Z>{maxZ:F2} at frame={crossedFrame}: pos={VecStr(crossedPos)} | isGrounded={crossedGrounded}");
            sb.AppendLine($"  Walk-off end (frame 200): pos={VecStr(endPos)} | fallDeltaY={endPos.y - settledStart.y:+0.0000;-0.0000} m | isGrounded={motor.IsGrounded}");

            // 4. Steepest TSF_Terrain slope within 5.0m XZ of any path (TSF_Path_Entrance, TSF_Path_Escape, TSF_Path_Gravel_*)
            var pathObjs = new List<GameObject>();
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>())
            {
                if (mf.gameObject.name.StartsWith("TSF_Path") || mf.gameObject.name.StartsWith("TSF_Inst_Path_Gravel"))
                    pathObjs.Add(mf.gameObject);
            }
            sb.AppendLine($"  Path mesh objects found: {pathObjs.Count} ({string.Join(", ", pathObjs.ConvertAll(g => g.name))})");

            // Precompute path XZ triangle data for Main paths (TSF_Path_Entrance, TSF_Path_Escape) AND all TSF_Path*/Gravel
            var meshLookup = BuildReadableMeshLookup();
            var mainPathTris = ExtractWorldTrianglesXZ(pathObjs.FindAll(g => g.name == "TSF_Path_Entrance" || g.name == "TSF_Path_Escape"), meshLookup);
            var allPathTris = ExtractWorldTrianglesXZ(pathObjs, meshLookup);
            Assert.Greater(mainPathTris.Count, 0, "Expected readable path triangles for TSF_Path_Entrance/Escape");

            Mesh tMesh = ResolveReadableMesh(terrainGo, meshLookup);
            Assert.IsNotNull(tMesh, "Could not resolve readable mesh for TSF_Terrain");
            Vector3[] tVerts = tMesh.vertices;
            int[] tTris = tMesh.triangles;
            Transform tTf = terrainGo.transform;

            float steepestMainDeg = -1f;
            string steepestMainDesc = "None";
            float steepestAllDeg = -1f;
            string steepestAllDesc = "None";
            int mainTriCount = 0;
            int allTriCount = 0;

            for (int ti = 0; ti < tTris.Length; ti += 3)
            {
                Vector3 a = tTf.TransformPoint(tVerts[tTris[ti]]);
                Vector3 b = tTf.TransformPoint(tVerts[tTris[ti + 1]]);
                Vector3 c = tTf.TransformPoint(tVerts[tTris[ti + 2]]);
                Vector3 faceN = Vector3.Cross(b - a, c - a);
                if (faceN.sqrMagnitude < 1e-10f) continue;
                faceN.Normalize();
                if (faceN.y < 0f) faceN = -faceN;
                float slopeDeg = Vector3.Angle(faceN, Vector3.up);
                Vector3 centroid = (a + b + c) / 3f;

                // Evaluate min XZ distance from triangle vertices & centroid to path meshes
                float dMain = MinXZDistToPathSet(centroid, a, b, c, mainPathTris, out string mainPathName);
                if (dMain <= 5.0f)
                {
                    mainTriCount++;
                    if (slopeDeg > steepestMainDeg)
                    {
                        steepestMainDeg = slopeDeg;
                        steepestMainDesc = $"tri#{ti / 3} slope={slopeDeg:F4}deg at centroid={VecStr(centroid)} normal={VecStr(faceN)} xzDist={dMain:F4}m to {mainPathName}";
                    }
                }

                float dAll = MinXZDistToPathSet(centroid, a, b, c, allPathTris, out string allPathName);
                if (dAll <= 5.0f)
                {
                    allTriCount++;
                    if (slopeDeg > steepestAllDeg)
                    {
                        steepestAllDeg = slopeDeg;
                        steepestAllDesc = $"tri#{ti / 3} slope={slopeDeg:F4}deg at centroid={VecStr(centroid)} normal={VecStr(faceN)} xzDist={dAll:F4}m to {allPathName}";
                    }
                }
            }

            sb.AppendLine($"  Steepest terrain triangle within 5.0m of Entrance/Escape paths (evaluated {mainTriCount} tris): {steepestMainDesc}");
            sb.AppendLine($"  Steepest terrain triangle within 5.0m of ALL Path+Gravel objects (evaluated {allTriCount} tris): {steepestAllDesc}");

            Assert.Greater(mainTriCount, 0, "Expected terrain triangles within 5m of paths");
            WriteReport("U2a_Test11_WorldBoundary_Audit", sb.ToString());
        }

        private struct PathTriXZ
        {
            public string Owner;
            public Vector2 A, B, C;
            public float MinX, MaxX, MinZ, MaxZ;
        }

        private static Dictionary<string, Mesh> BuildReadableMeshLookup()
        {
            var dict = new Dictionary<string, Mesh>();
#if UNITY_EDITOR
            foreach (string fbxPath in Directory.GetFiles("Assets/Art/Models", "*.fbx"))
            {
                var root = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (root == null) continue;
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh != null && mf.sharedMesh.isReadable)
                    {
                        if (!dict.ContainsKey(mf.gameObject.name))
                            dict[mf.gameObject.name] = mf.sharedMesh;
                        if (!dict.ContainsKey(mf.sharedMesh.name))
                            dict[mf.sharedMesh.name] = mf.sharedMesh;
                    }
                }
            }
#endif
            return dict;
        }

        private static Mesh ResolveReadableMesh(GameObject go, Dictionary<string, Mesh> lookup)
        {
            var mc = go.GetComponent<MeshCollider>();
            if (mc != null && mc.sharedMesh != null && !mc.sharedMesh.name.StartsWith("Combined Mesh") && mc.sharedMesh.isReadable)
                return mc.sharedMesh;
            var mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && !mf.sharedMesh.name.StartsWith("Combined Mesh") && mf.sharedMesh.isReadable)
                return mf.sharedMesh;
            if (lookup.TryGetValue(go.name, out Mesh m))
                return m;
            return null;
        }

        private static List<PathTriXZ> ExtractWorldTrianglesXZ(List<GameObject> gos, Dictionary<string, Mesh> lookup)
        {
            var list = new List<PathTriXZ>();
            foreach (var go in gos)
            {
                Mesh mesh = ResolveReadableMesh(go, lookup);
                if (mesh == null) continue;
                Vector3[] v = mesh.vertices;
                int[] tris = mesh.triangles;
                Transform tf = go.transform;
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 w0 = tf.TransformPoint(v[tris[i]]);
                    Vector3 w1 = tf.TransformPoint(v[tris[i + 1]]);
                    Vector3 w2 = tf.TransformPoint(v[tris[i + 2]]);
                    Vector2 a = new Vector2(w0.x, w0.z);
                    Vector2 b = new Vector2(w1.x, w1.z);
                    Vector2 c = new Vector2(w2.x, w2.z);
                    list.Add(new PathTriXZ
                    {
                        Owner = go.name,
                        A = a, B = b, C = c,
                        MinX = Mathf.Min(a.x, Mathf.Min(b.x, c.x)),
                        MaxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x)),
                        MinZ = Mathf.Min(a.y, Mathf.Min(b.y, c.y)),
                        MaxZ = Mathf.Max(a.y, Mathf.Max(b.y, c.y)),
                    });
                }
            }
            return list;
        }

        private static float MinXZDistToPathSet(Vector3 centroid, Vector3 va, Vector3 vb, Vector3 vc, List<PathTriXZ> tris, out string nearestOwner)
        {
            float best = float.MaxValue;
            nearestOwner = "None";
            Vector2 pC = new Vector2(centroid.x, centroid.z);
            Vector2 pA = new Vector2(va.x, va.z);
            Vector2 pB = new Vector2(vb.x, vb.z);
            Vector2 pD = new Vector2(vc.x, vc.z);
            float triMinX = Mathf.Min(pA.x, Mathf.Min(pB.x, pD.x));
            float triMaxX = Mathf.Max(pA.x, Mathf.Max(pB.x, pD.x));
            float triMinZ = Mathf.Min(pA.y, Mathf.Min(pB.y, pD.y));
            float triMaxZ = Mathf.Max(pA.y, Mathf.Max(pB.y, pD.y));

            for (int i = 0; i < tris.Count; i++)
            {
                var pt = tris[i];
                if (pt.MaxX + 5.1f < triMinX || pt.MinX - 5.1f > triMaxX || pt.MaxZ + 5.1f < triMinZ || pt.MinZ - 5.1f > triMaxZ)
                    continue;
                float d = Mathf.Min(
                    PointToTriXZ(pC, pt.A, pt.B, pt.C),
                    Mathf.Min(PointToTriXZ(pA, pt.A, pt.B, pt.C),
                              Mathf.Min(PointToTriXZ(pB, pt.A, pt.B, pt.C), PointToTriXZ(pD, pt.A, pt.B, pt.C))));
                if (d < best)
                {
                    best = d;
                    nearestOwner = pt.Owner;
                    if (best <= 0.0001f) return 0f;
                }
            }
            return best;
        }

        private static float PointToTriXZ(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            if (PointInTri(p, a, b, c)) return 0f;
            return Mathf.Sqrt(Mathf.Min(
                PointSegSqrDist(p, a, b),
                Mathf.Min(PointSegSqrDist(p, b, c), PointSegSqrDist(p, c, a))));
        }

        private static bool PointInTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = CrossSign(p, a, b);
            float d2 = CrossSign(p, b, c);
            float d3 = CrossSign(p, c, a);
            bool hasNeg = d1 < 0f || d2 < 0f || d3 < 0f;
            bool hasPos = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(hasNeg && hasPos);
        }

        private static float CrossSign(Vector2 p1, Vector2 p2, Vector2 p3)
            => (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);

        private static float PointSegSqrDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float l2 = ab.sqrMagnitude;
            if (l2 < 1e-12f) return (p - a).sqrMagnitude;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2);
            Vector2 proj = a + t * ab;
            return (p - proj).sqrMagnitude;
        }
    }
}
