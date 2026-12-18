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
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace TSF.Tests.U1f.PlayMode
{
    public class TSF_U1f_MeshWindingTests
    {
        private const string ScenePath = "Assets/Scenes/TSF_U1f_WorldTest.unity";
        private const string ReportPath = "/tmp/tsf_u1f_reports/U1f_Test08_Mesh_Winding_FromMeshData.txt";

        // =====================================================================
        // JOB 2 TEST: Direct Mesh Data Signed Volume & Open-Mesh Upward Normal
        // Plus exact reproduction of minNormalY = 0.0417 in Bushes_Grass
        // =====================================================================
        [UnityTest]
        public IEnumerator U1f_Test08_Mesh_Winding_FromMeshData()
        {
#if UNITY_EDITOR
            EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene("TSF_U1f_WorldTest", LoadSceneMode.Single);
#endif
            yield return null;
            yield return null;

            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            var sb = new StringBuilder();
            sb.AppendLine("=== U1f TEST08: DIRECT MESH DATA WINDING AUDIT (ALL UNIQUE IMPORTED MESHES) ===");

            // 1. Collect all unique imported Mesh assets across Assets/Art/Models/*.fbx and capture their FBX import transform
            var meshToSampleGo = new Dictionary<Mesh, GameObject>();
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
            {
                if (mf.sharedMesh != null && !mf.sharedMesh.name.StartsWith("Combined Mesh") && !meshToSampleGo.ContainsKey(mf.sharedMesh))
                    meshToSampleGo[mf.sharedMesh] = mf.gameObject;
            }

            var meshToFbxTransform = new Dictionary<Mesh, Transform>();
            var orderedMeshes = new List<(string sourceFbx, Mesh mesh)>();
            var seenMeshes = new HashSet<Mesh>();

#if UNITY_EDITOR
            string[] fbxPaths = Directory.GetFiles("Assets/Art/Models", "*.fbx").OrderBy(p => p).ToArray();
            foreach (string fbxPath in fbxPaths)
            {
                string fbxName = Path.GetFileName(fbxPath);
                var fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (fbxPrefab != null)
                {
                    foreach (var mf in fbxPrefab.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (mf.sharedMesh != null && !meshToFbxTransform.ContainsKey(mf.sharedMesh))
                            meshToFbxTransform[mf.sharedMesh] = mf.transform;
                    }
                }
                var assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
                foreach (var obj in assets)
                {
                    if (obj is Mesh m && !seenMeshes.Contains(m))
                    {
                        seenMeshes.Add(m);
                        orderedMeshes.Add((fbxName, m));
                    }
                }
            }
#endif
            foreach (var kv in meshToSampleGo)
            {
                if (!seenMeshes.Contains(kv.Key))
                {
                    seenMeshes.Add(kv.Key);
                    orderedMeshes.Add(("SCENE_ONLY", kv.Key));
                }
            }

            sb.AppendLine($"Total unique imported meshes inspected: {orderedMeshes.Count}");

            int closedCount = 0, closedNegative = 0;
            int openCount = 0, openNegativeMeanY = 0;
            var closedLines = new List<string>();
            var openLines = new List<string>();
            var suspiciousList = new List<string>();

            foreach (var item in orderedMeshes.OrderBy(x => x.sourceFbx).ThenBy(x => x.mesh.name))
            {
                Mesh mesh = item.mesh;
                string fbx = item.sourceFbx;
                Vector3[] verts = mesh.vertices;
                int[] tris = mesh.triangles;
                int triCount = tris.Length / 3;

                // Determine manifold closedness using position-welded vertex IDs
                var posToWeldId = new Dictionary<(long, long, long), int>();
                int[] weldMap = new int[verts.Length];
                for (int i = 0; i < verts.Length; i++)
                {
                    var key = (
                        (long)Mathf.Round(verts[i].x * 10000f),
                        (long)Mathf.Round(verts[i].y * 10000f),
                        (long)Mathf.Round(verts[i].z * 10000f)
                    );
                    if (!posToWeldId.TryGetValue(key, out int wid))
                    {
                        wid = posToWeldId.Count;
                        posToWeldId[key] = wid;
                    }
                    weldMap[i] = wid;
                }

                var edgeCounts = new Dictionary<(int, int), int>();
                double signedVol = 0.0;
                double areaSum = 0.0;
                Vector3 weightedLocalNormal = Vector3.zero;

                for (int t = 0; t < tris.Length; t += 3)
                {
                    int i0 = tris[t];
                    int i1 = tris[t + 1];
                    int i2 = tris[t + 2];
                    Vector3 v0 = verts[i0];
                    Vector3 v1 = verts[i1];
                    Vector3 v2 = verts[i2];

                    // Left-handed clockwise signed tetrahedron volume: dot(v0, cross(v1, v2)) / 6
                    signedVol += Vector3.Dot(v0, Vector3.Cross(v1, v2)) / 6.0;

                    Vector3 fn = Vector3.Cross(v1 - v0, v2 - v0);
                    float a = fn.magnitude * 0.5f;
                    areaSum += a;
                    weightedLocalNormal += fn * 0.5f;

                    int w0 = weldMap[i0];
                    int w1 = weldMap[i1];
                    int w2 = weldMap[i2];
                    AddEdge(edgeCounts, w0, w1);
                    AddEdge(edgeCounts, w1, w2);
                    AddEdge(edgeCounts, w2, w0);
                }

                int boundaryEdges = edgeCounts.Values.Count(c => c == 1);
                int nonManifoldEdges = edgeCounts.Values.Count(c => c > 2);
                bool isClosed = boundaryEdges == 0 && triCount >= 4;

                // Determine world-space upward normal using FBX prefab import hierarchy (immune to PlayMode static batching)
                Vector3 worldUpDir;
                if (meshToFbxTransform.TryGetValue(mesh, out Transform fbxT))
                    worldUpDir = fbxT.TransformDirection(weightedLocalNormal);
                else if (meshToSampleGo.TryGetValue(mesh, out GameObject sampleGo))
                    worldUpDir = sampleGo.transform.TransformDirection(weightedLocalNormal);
                else
                    worldUpDir = weightedLocalNormal;
                float meanUpY = areaSum > 1e-8 ? worldUpDir.y / (float)areaSum : 0f;

                if (isClosed)
                {
                    closedCount++;
                    string flag = signedVol <= 0.0 ? "NEGATIVE_INVERTED" : "OK";
                    if (signedVol <= 0.0)
                    {
                        closedNegative++;
                        suspiciousList.Add($"CLOSED NEGATIVE: {fbx}::{mesh.name} vol={signedVol:F6}");
                    }
                    closedLines.Add($"  [CLOSED {flag}] {fbx,-26} | {mesh.name,-38} | tris={triCount,4} | signedVol={signedVol,11:F5} m^3 | nonManifold={nonManifoldEdges}");
                }
                else
                {
                    openCount++;
                    bool isGroundOrPath = mesh.name.Contains("Terrain") || mesh.name.Contains("Path") || mesh.name.Contains("Floor");
                    bool negSuspect = isGroundOrPath && meanUpY <= 0.0f;
                    if (negSuspect)
                    {
                        openNegativeMeanY++;
                        suspiciousList.Add($"OPEN NEGATIVE GROUND: {fbx}::{mesh.name} meanUpY={meanUpY:F4}");
                    }
                    openLines.Add($"  [OPEN]          {fbx,-26} | {mesh.name,-38} | tris={triCount,4} | boundaryEdges={boundaryEdges,3} | meanWorldNormalY={meanUpY,8:F4} | signedVol={signedVol:F5}");
                }
            }

            sb.AppendLine($"Summary: closed={closedCount} (negative={closedNegative}), open={openCount} (ground/path negative={openNegativeMeanY})");
            sb.AppendLine("--- CLOSED MESHES ---");
            foreach (var l in closedLines) sb.AppendLine(l);
            sb.AppendLine("--- OPEN MESHES ---");
            foreach (var l in openLines) sb.AppendLine(l);

            // 2. Locate exact object and triangle face producing minNormalY = 0.0417 in U1f_Test02's Bushes_Grass bucket
            sb.AppendLine("\n--- DIAGNOSTIC: REPRODUCING minNormalY = 0.0417 IN Bushes_Grass ---");
            var bushGrassGos = new List<GameObject>();
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
            {
                string nm = mf.gameObject.name;
                if (nm.StartsWith("TSF_Bush_") || nm.StartsWith("TSF_Inst_Bush_") || nm.StartsWith("TSF_Grass_") || nm.StartsWith("TSF_Inst_Grass_"))
                    bushGrassGos.Add(mf.gameObject);
            }
            int tempLayer = 31;
            float bestMinY = float.MaxValue;
            string bestDesc = "None";
            foreach (var go in bushGrassGos)
            {
                var mf = go.GetComponent<MeshFilter>();
                var scratch = new GameObject("_TempMinNormalProbe");
                scratch.layer = tempLayer;
                scratch.transform.SetPositionAndRotation(go.transform.position, go.transform.rotation);
                scratch.transform.localScale = go.transform.lossyScale;
                var mc = scratch.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                Physics.SyncTransforms();

                Bounds b = mc.bounds;
                for (int ix = 0; ix < 4; ix++)
                {
                    float rx = Mathf.Lerp(b.min.x + b.size.x * 0.05f, b.max.x - b.size.x * 0.05f, ix / 3f);
                    for (int iz = 0; iz < 4; iz++)
                    {
                        float rz = Mathf.Lerp(b.min.z + b.size.z * 0.05f, b.max.z - b.size.z * 0.05f, iz / 3f);
                        if (Physics.Raycast(new Vector3(rx, b.max.y + 1.0f, rz), Vector3.down, out RaycastHit hit, b.size.y + 3.0f, 1 << tempLayer))
                        {
                            if (hit.normal.y > 0f && hit.normal.y < bestMinY)
                            {
                                bestMinY = hit.normal.y;
                                bestDesc = $"object={go.name}, mesh={mf.sharedMesh.name}, triIndex={hit.triangleIndex}, rayXZ=({rx:F4},{rz:F4}), hitPoint=({hit.point.x:F4},{hit.point.y:F4},{hit.point.z:F4}), normal=({hit.normal.x:F4},{hit.normal.y:F4},{hit.normal.z:F4})";
                            }
                        }
                    }
                }
                UnityEngine.Object.DestroyImmediate(scratch);
            }
            sb.AppendLine($"  All Bushes_Grass scan minNormalY = {bestMinY:F4}: {bestDesc}");
            if (suspiciousList.Count > 0)
            {
                sb.AppendLine("--- SUSPICIOUS / NEGATIVE ---");
                foreach (var s in suspiciousList) sb.AppendLine("  " + s);
            }

            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());

            Assert.AreEqual(0, closedNegative, "Found closed mesh(es) with negative signed volume!");
            Assert.AreEqual(0, openNegativeMeanY, "Found open ground/path mesh(es) with negative mean upward normal!");
        }

        private static void AddEdge(Dictionary<(int, int), int> edges, int a, int b)
        {
            var key = a < b ? (a, b) : (b, a);
            edges[key] = edges.TryGetValue(key, out int cur) ? cur + 1 : 1;
        }
    }
}
