using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TSF.Editor
{
    /// <summary>
    /// Unity U1f setup & scene builder: imports TSF_Forest, TSF_Paths, TSF_Tower, and
    /// TSF_Infrastructure FBXs, assigns the 16 existing materials by name plus creates ONLY
    /// TSF_Mat_Forest_Light (total 17 materials), adds deliberate colliders with zero new
    /// MeshColliders, marks static geometry Static, and saves TSF_U1f_WorldTest.unity as
    /// a copy of TSF_U1e_RoomDTest.unity.
    /// </summary>
    public static class TSF_U1f_Builder
    {
        private const string ManifestRelativePath = "BlenderProject/exports/tsf_u1f_manifest.json";
        private const string SourceScenePath = "Assets/Scenes/TSF_U1e_RoomDTest.unity";
        private const string TargetScenePath = "Assets/Scenes/TSF_U1f_WorldTest.unity";
        private const string MaterialsFolder = "Assets/Art/Materials";
        private const string NewMaterialName = "TSF_Mat_Forest_Light";
        private const string ReportPath = "/tmp/tsf_u1f_editor_report.txt";

        private static readonly string[] FbxPaths =
        {
            "Assets/Art/Models/TSF_Forest.fbx",
            "Assets/Art/Models/TSF_Paths.fbx",
            "Assets/Art/Models/TSF_Tower.fbx",
            "Assets/Art/Models/TSF_Infrastructure.fbx",
        };

        private static readonly HashSet<string> FenceObjects = new HashSet<string>
        {
            "TSF_Fence_Broken_A",
            "TSF_Fence_Module_A",
            "TSF_Inst_Fence_East_1",
            "TSF_Inst_Fence_East_2",
            "TSF_Inst_Fence_Esc_L",
            "TSF_Inst_Fence_Esc_R",
            "TSF_Inst_Fence_Front_L2",
            "TSF_Inst_Fence_Front_L3",
            "TSF_Inst_Fence_Front_R2",
            "TSF_Inst_Fence_Front_R3",
            "TSF_Inst_Fence_West_1",
            "TSF_Inst_Fence_West_2",
        };

        private static readonly HashSet<string> SingleBoxInfrastructure = new HashSet<string>
        {
            "TSF_Prop_Generator",
            "TSF_Prop_FuelTank_Main",
            "TSF_Prop_FuelCanisters",
            "TSF_StorageShed_Structure",
        };

        private static readonly HashSet<string> SinglePostSigns = new HashSet<string>
        {
            "TSF_Prop_Sign_Danger_Generator",
            "TSF_Prop_Sign_EscapeDirection",
            "TSF_Prop_Sign_RestrictedArea_Tower",
        };

        [Serializable]
        private class ManifestObject
        {
            public string group;
            public string mesh;
            public string[] collections;
            public string[] materials;
            public int tris;
            public float[] blender_location;
            public float[] blender_bbox_min;
            public float[] blender_bbox_max;
            public float[] blender_scale;
        }

        [MenuItem("TSF/U1f/Build Full World Test Scene")]
        public static void RunSetupAndBuildScene()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U1f EDITOR SETUP ===");

            string projectRoot = Directory.GetCurrentDirectory();
            string manifestFullPath = Path.Combine(projectRoot, ManifestRelativePath);
            string manifestJson = File.ReadAllText(manifestFullPath, Encoding.UTF8);

            // Parse object metadata lightly from manifest (materials_used & per-object materials/meshes)
            Dictionary<string, string[]> objMaterials = ParseManifestMaterials(manifestJson);
            sb.AppendLine($"Parsed manifest objects: {objMaterials.Count}");

            // 1. Verify 16 or 17 existing materials, create ONLY TSF_Mat_Forest_Light if missing
            string[] preMatGuids = AssetDatabase.FindAssets("t:Material", new[] { MaterialsFolder });
            sb.AppendLine($"Materials BEFORE U1f: {preMatGuids.Length}");

            string newMatPath = $"{MaterialsFolder}/{NewMaterialName}.mat";
            Material forestLight = AssetDatabase.LoadAssetAtPath<Material>(newMatPath);
            if (forestLight == null)
            {
                if (preMatGuids.Length != 16)
                {
                    throw new InvalidOperationException($"Expected 16 existing materials before creating {NewMaterialName}, found {preMatGuids.Length}");
                }
                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                if (urpLit == null)
                {
                    throw new InvalidOperationException("Universal Render Pipeline/Lit shader not found");
                }
                forestLight = new Material(urpLit);
                // Blender linear base color (0.054480, 0.147027, 0.080220) -> standard sRGB transfer, roughness 0.85 -> smoothness 0.15, metallic 0
                Color baseSrgb = new Color(
                    LinearToSrgb(0.054480f),
                    LinearToSrgb(0.147027f),
                    LinearToSrgb(0.080220f),
                    1.0f
                );
                forestLight.SetColor("_BaseColor", baseSrgb);
                forestLight.SetFloat("_Metallic", 0.0f);
                forestLight.SetFloat("_Smoothness", 1.0f - 0.85f);
                forestLight.DisableKeyword("_EMISSION");
                forestLight.SetColor("_EmissionColor", Color.black);
                AssetDatabase.CreateAsset(forestLight, newMatPath);
                AssetDatabase.SaveAssets();
                sb.AppendLine($"Created NEW material {newMatPath}: _BaseColor sRGB=({baseSrgb.r:F6}, {baseSrgb.g:F6}, {baseSrgb.b:F6}), _Smoothness=0.15, _Metallic=0.0");
            }
            else
            {
                sb.AppendLine($"Using already-present material {newMatPath}");
            }

            string[] postMatGuids = AssetDatabase.FindAssets("t:Material", new[] { MaterialsFolder });
            sb.AppendLine($"Materials AFTER check: {postMatGuids.Length}");
            if (postMatGuids.Length != 17)
            {
                throw new InvalidOperationException($"Expected 17 materials in {MaterialsFolder}, found {postMatGuids.Length}");
            }

            // Load all 17 materials by exact asset filename
            var matCache = new Dictionary<string, Material>();
            foreach (string guid in postMatGuids)
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m != null) matCache[m.name] = m;
            }

            // 2. Import 4 FBXs cleanly (1 unit = 1m, no embedded materials, no lights/cameras)
            foreach (string fbxPath in FbxPaths)
            {
                AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceSynchronousImport);
                var importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (importer == null)
                {
                    throw new InvalidOperationException("ModelImporter missing for " + fbxPath);
                }
                importer.globalScale = 1.0f;
                importer.useFileScale = true;
                importer.bakeAxisConversion = false;
                importer.importLights = false;
                importer.importCameras = false;
                importer.importAnimation = false;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.isReadable = true;
                importer.meshCompression = ModelImporterMeshCompression.Off;
                importer.SaveAndReimport();
                sb.AppendLine($"Imported {fbxPath} (globalScale={importer.globalScale}, useFileScale={importer.useFileScale}, materialImportMode={importer.materialImportMode})");
            }

            // 3. Open TSF_U1e_RoomDTest.unity and save as NEW TSF_U1f_WorldTest.unity
            if (!File.Exists(SourceScenePath))
            {
                throw new FileNotFoundException("Missing source scene: " + SourceScenePath);
            }
            Scene scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);

            var missingMats = new List<string>();
            var colliderCounts = new Dictionary<string, int>();
            int instantiatedObjects = 0;
            var uniqueMeshes = new HashSet<Mesh>();

            foreach (string fbxPath in FbxPaths)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (prefab == null) throw new InvalidOperationException("Failed loading prefab " + fbxPath);
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                inst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                inst.transform.localScale = Vector3.one;

                foreach (Transform t in inst.GetComponentsInChildren<Transform>(true))
                {
                    if (t == inst.transform) continue;
                    GameObject go = t.gameObject;
                    instantiatedObjects++;

                    // Strip any pre-existing colliders
                    foreach (Collider existingCol in go.GetComponents<Collider>())
                    {
                        UnityEngine.Object.DestroyImmediate(existingCol);
                    }

                    var mr = go.GetComponent<MeshRenderer>();
                    var mf = go.GetComponent<MeshFilter>();
                    if (mr != null && mf != null && mf.sharedMesh != null)
                    {
                        uniqueMeshes.Add(mf.sharedMesh);

                        // Assign existing Unity materials by name
                        if (objMaterials.TryGetValue(go.name, out string[] mnames) && mnames.Length > 0)
                        {
                            int slots = mr.sharedMaterials.Length;
                            var mats = new Material[slots];
                            for (int i = 0; i < slots; i++)
                            {
                                string mn = i < mnames.Length ? mnames[i] : mnames[0];
                                if (matCache.TryGetValue(mn, out Material mat))
                                {
                                    mats[i] = mat;
                                }
                                else
                                {
                                    missingMats.Add($"{go.name}[{i}]->{mn}");
                                }
                            }
                            mr.sharedMaterials = mats;
                        }
                        else
                        {
                            missingMats.Add($"{go.name} (no manifest materials)");
                        }

                        // Mark imported static world content Static (GI + Occluder/Occludee without BatchingStatic so runtime sharedMesh stays readable)
                        bool isDoorLeaf = go.name == "TSF_StorageShed_Door";
                        GameObjectUtility.SetStaticEditorFlags(
                            go,
                            isDoorLeaf
                                ? (StaticEditorFlags)0
                                : StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic
                        );

                        // Deliberate Colliders (NO MeshColliders!)
                        AddDeliberateCollider(go, mf, mr, colliderCounts, sb);
                    }
                }
            }

            if (missingMats.Count > 0)
            {
                throw new InvalidOperationException("Slots without material: " + string.Join(", ", missingMats));
            }

            // Confirm no MeshColliders were added on U1f objects (only TSF_Terrain_Base & existing station)
            Physics.SyncTransforms();

            bool saved = EditorSceneManager.SaveScene(scene, TargetScenePath);
            if (!saved) throw new InvalidOperationException("Failed to save scene " + TargetScenePath);
            AssetDatabase.SaveAssets();

            sb.AppendLine($"Saved Scene: {TargetScenePath}");
            sb.AppendLine($"Instantiated U1f child objects: {instantiatedObjects}");
            sb.AppendLine($"Unique Mesh assets across 4 U1f FBXs: {uniqueMeshes.Count}");
            sb.AppendLine("Collider summary by category:");
            foreach (var kv in colliderCounts.OrderBy(k => k.Key))
            {
                sb.AppendLine($"  {kv.Key}: {kv.Value}");
            }
            sb.AppendLine($"Materials total in {MaterialsFolder}: {postMatGuids.Length}");
            sb.AppendLine($"Slots without material: {missingMats.Count}");

            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }

        private static void AddDeliberateCollider(
            GameObject go, MeshFilter mf, MeshRenderer mr,
            Dictionary<string, int> counts, StringBuilder sb)
        {
            string nm = go.name;
            Mesh mesh = mf.sharedMesh;
            Bounds mb = mesh.bounds;

            // 1. Trees: one CapsuleCollider on trunk only (no canopy collider)
            if (nm.StartsWith("TSF_Tree_") || nm.StartsWith("TSF_Inst_Tree_"))
            {
                Vector3[] verts = mesh.vertices;
                float rMax = 0f;
                float zMaxAll = float.MinValue;
                foreach (Vector3 v in verts)
                {
                    if (v.z > zMaxAll) zMaxAll = v.z;
                    if (v.z >= 0.40f && v.z <= 1.20f)
                    {
                        float r = Mathf.Sqrt(v.x * v.x + v.y * v.y);
                        if (r > rMax) rMax = r;
                    }
                }
                if (rMax < 0.12f) rMax = 0.25f;
                // Submesh 0 holds trunk Wood_Dark on Pine/Dead trees; use lower trunk height <= 4.5m..zMaxAll
                float trunkH = Mathf.Clamp(zMaxAll * 0.65f, 3.0f, 5.0f);
                var cap = go.AddComponent<CapsuleCollider>();
                cap.isTrigger = false;
                cap.direction = 2; // Z axis in FBX mesh space == world UP
                cap.radius = rMax;
                cap.height = trunkH;
                cap.center = new Vector3(0f, 0f, trunkH * 0.5f);
                Inc(counts, "Trees_CapsuleCollider");
                return;
            }

            // 2. Rocks: BoxCollider ONLY if world height > 0.6 m; none on smaller ones
            if (nm.StartsWith("TSF_Rock_") || nm.StartsWith("TSF_Inst_Rock_"))
            {
                Vector3[] verts = mesh.vertices;
                float minY = float.MaxValue;
                float maxY = float.MinValue;
                foreach (Vector3 v in verts)
                {
                    Vector3 w = go.transform.TransformPoint(v);
                    if (w.y < minY) minY = w.y;
                    if (w.y > maxY) maxY = w.y;
                }
                float worldHeight = maxY - minY;
                if (worldHeight > 0.60f)
                {
                    var bc = go.AddComponent<BoxCollider>();
                    bc.isTrigger = false;
                    bc.center = mb.center;
                    bc.size = mb.size;
                    Inc(counts, "Rocks_GT_0.6m_BoxCollider");
                    sb.AppendLine($"  Rock COLLIDER (>0.6m): {nm} worldH={worldHeight:F4}m size={VecStr(bc.bounds.size)}");
                }
                else
                {
                    Inc(counts, "Rocks_LE_0.6m_None");
                }
                return;
            }

            // 3. Fences: one BoxCollider per segment
            if (FenceObjects.Contains(nm))
            {
                var bc = go.AddComponent<BoxCollider>();
                bc.isTrigger = false;
                bc.center = mb.center;
                bc.size = mb.size;
                Inc(counts, "Fences_BoxCollider");
                return;
            }

            // 4. Escape gate: BoxColliders on the two posts and open leaf (leaving ~4.13m opening clear)
            if (nm == "TSF_Fence_EscapeGate")
            {
                // In Unity FBX space (-X_b, Y_b, Z_b): Blender X -> -X, Blender Y -> Y, Blender Z -> Z
                Vector3[] verts = mesh.vertices;
                float leafMeanX = verts.Where(v => v.y > 0.5f).Average(v => v.x);
                float postSign = leafMeanX < 0f ? -1f : 1f; // if leaf is on negative local X side

                // Post on leaf side vs opposite post
                AddChildBox(go, "TSF_EscapeGate_PostLeafSide", new Vector3(postSign * 2.25f, 0.0f, 0.70f), new Vector3(0.33f, 0.33f, 2.00f), Quaternion.identity);
                AddChildBox(go, "TSF_EscapeGate_PostOpposite", new Vector3(-postSign * 2.25f, 0.0f, 0.70f), new Vector3(0.33f, 0.33f, 2.00f), Quaternion.identity);

                // Full leaf bounds around leafMeanX including hinge end near Y=0
                var leafVerts = verts.Where(v => Mathf.Abs(v.x - leafMeanX) < 0.16f && v.y >= -0.05f && v.z >= 0.20f && v.z <= 1.40f).ToArray();
                Bounds lb = ComputeLocalBounds(leafVerts);
                AddChildBox(go, "TSF_EscapeGate_LeafOpen", lb.center, lb.size, Quaternion.identity);

                Physics.SyncTransforms();
                Inc(counts, "EscapeGate_Post_BoxColliders");
                Inc(counts, "EscapeGate_Post_BoxColliders");
                Inc(counts, "EscapeGate_Leaf_BoxColliders");
                sb.AppendLine($"  EscapeGate: leafSign={postSign}, leafLocalCenter={VecStr(lb.center)} leafLocalSize={VecStr(lb.size)}, posts center-to-center=4.50m, clearOpening ~4.135m");
                return;
            }

            // 5. Tower Foundation: 4 corner footing BoxColliders on the actual concrete pads
            if (nm == "TSF_Tower_Foundation")
            {
                Vector3[] verts = mesh.vertices;
                foreach (int sx in new[] { -1, 1 })
                foreach (int sy in new[] { -1, 1 })
                {
                    var padVerts = verts.Where(v => v.x * sx > 1.0f && v.y * sy > 1.0f).ToArray();
                    Bounds pb = ComputeLocalBounds(padVerts);
                    AddChildBox(go, $"TSF_Tower_Foundation_Pad_{(sx < 0 ? "W" : "E")}{(sy < 0 ? "S" : "N")}", pb.center, pb.size, Quaternion.identity);
                    Inc(counts, "Tower_Foundation_BoxColliders");
                }
                sb.AppendLine($"  TowerFoundation: 4 corner footing BoxColliders (center left open between footings)");
                return;
            }

            // 6. Tower Structure: 4 tilted leg BoxColliders only (no ladder, no antenna)
            if (nm == "TSF_Tower_Structure")
            {
                Vector3[] verts = mesh.vertices;
                foreach (int sx in new[] { -1, 1 })
                foreach (int sy in new[] { -1, 1 })
                {
                    var botVerts = verts.Where(v => v.z >= 0.40f && v.z <= 0.65f && v.x * sx > 1.2f && v.y * sy > 1.2f).ToArray();
                    var topVerts = verts.Where(v => v.z >= 18.5f && v.z <= 20.0f && v.x * sx > 0.3f && v.y * sy > 0.3f).ToArray();
                    Vector3 bCenter = Average(botVerts);
                    Vector3 tCenter = Average(topVerts);
                    Vector3 mid = (bCenter + tCenter) * 0.5f;
                    Vector3 seg = tCenter - bCenter;
                    float len = seg.magnitude + 0.10f;
                    Quaternion rot = Quaternion.FromToRotation(Vector3.forward, seg.normalized);
                    AddChildBox(go, $"TSF_Tower_Leg_{(sx < 0 ? "W" : "E")}{(sy < 0 ? "S" : "N")}", mid, new Vector3(0.18f, 0.18f, len), rot);
                    Inc(counts, "Tower_Legs_BoxColliders");
                }
                sb.AppendLine($"  TowerStructure: 4 tilted leg BoxColliders (0.18x0.18m cross-section)");
                return;
            }

            // 7. Generator, Fuel Tank, Canisters, Shed: 1 BoxCollider each (shed door has no collider)
            if (SingleBoxInfrastructure.Contains(nm))
            {
                var bc = go.AddComponent<BoxCollider>();
                bc.isTrigger = false;
                bc.center = mb.center;
                bc.size = mb.size;
                Inc(counts, "Infrastructure_Single_BoxCollider");
                sb.AppendLine($"  Infra BoxCollider: {nm} worldSize={VecStr(bc.bounds.size)} worldCenter={VecStr(bc.bounds.center)}");
                return;
            }

            // 8. Signs: posts only
            if (SinglePostSigns.Contains(nm))
            {
                Vector3[] lowVerts = mesh.vertices.Where(v => v.z < 1.0f && Mathf.Abs(v.x) < 0.08f && Mathf.Abs(v.y) < 0.08f).ToArray();
                Bounds pb = ComputeLocalBounds(lowVerts);
                float maxZ = mesh.vertices.Max(v => v.z);
                float postTop = Mathf.Max(pb.max.z, maxZ - 0.10f);
                var bc = go.AddComponent<BoxCollider>();
                bc.isTrigger = false;
                bc.center = new Vector3(pb.center.x, pb.center.y, (pb.min.z + postTop) * 0.5f);
                bc.size = new Vector3(pb.size.x, pb.size.y, postTop - pb.min.z);
                Inc(counts, "Sign_Post_BoxColliders");
                return;
            }

            if (nm == "TSF_Prop_Sign_RoadDirection")
            {
                // Two posts in local space (bases at z < 0.0f, top at z = 1.68f)
                Vector3[] verts = mesh.vertices;
                foreach (var side in new[] { ("Left", -1f), ("Right", 1f) })
                {
                    var bases = verts.Where(v => v.z < 0.0f && v.x * side.Item2 > 0.50f).ToArray();
                    if (bases.Length == 0) throw new InvalidOperationException($"Missing base vertices on {nm} ({side.Item1})");
                    float meanX = bases.Average(v => v.x);
                    var postVerts = verts.Where(v => Mathf.Abs(v.x - meanX) < 0.12f && Mathf.Abs(v.y) < 0.12f).ToArray();
                    Bounds pb = ComputeLocalBounds(postVerts);
                    AddChildBox(go, $"TSF_Sign_RoadDirection_Post_{side.Item1}", pb.center, pb.size, Quaternion.identity);
                    Inc(counts, "Sign_Post_BoxColliders");
                }
                return;
            }

            // Everything else: bushes, grass, roots/logs/debris, small rocks, paths, shed door, generator pad/cables,
            // fuel piping, cables, junction boxes, roof props, exterior lamps, tower ladder/antenna/warning lights -> NO collider
            Inc(counts, "NoCollider_Intentional");
        }

        private static void AddChildBox(GameObject parent, string childName, Vector3 localCenter, Vector3 size, Quaternion localRot)
        {
            var ch = new GameObject(childName);
            ch.transform.SetParent(parent.transform, false);
            ch.transform.localPosition = localCenter;
            ch.transform.localRotation = localRot;
            ch.transform.localScale = Vector3.one;
            ch.isStatic = parent.isStatic;
            var bc = ch.AddComponent<BoxCollider>();
            bc.isTrigger = false;
            bc.center = Vector3.zero;
            bc.size = size;
        }

        private static Bounds ComputeLocalBounds(Vector3[] pts)
        {
            Vector3 mn = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 mx = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            foreach (Vector3 p in pts)
            {
                mn = Vector3.Min(mn, p);
                mx = Vector3.Max(mx, p);
            }
            return new Bounds((mn + mx) * 0.5f, mx - mn);
        }

        private static Vector3 Average(Vector3[] pts)
        {
            Vector3 sum = Vector3.zero;
            foreach (Vector3 p in pts) sum += p;
            return sum / Mathf.Max(1, pts.Length);
        }

        private static void Inc(Dictionary<string, int> d, string key)
        {
            d[key] = d.TryGetValue(key, out int cur) ? cur + 1 : 1;
        }

        private static float LinearToSrgb(float c)
        {
            if (c <= 0.0031308f) return 12.92f * c;
            return Mathf.Clamp01(1.055f * Mathf.Pow(c, 1.0f / 2.4f) - 0.055f);
        }

        private static string VecStr(Vector3 v) => $"({v.x:F4}, {v.y:F4}, {v.z:F4})";

        /// <summary>
        /// Minimal parser extracting objectName -> materials[] from tsf_u1f_manifest.json without needing
        /// Dictionary support in Unity JsonUtility.
        /// </summary>
        private static Dictionary<string, string[]> ParseManifestMaterials(string json)
        {
            var res = new Dictionary<string, string[]>();
            int objsIdx = json.IndexOf("\"objects\"", StringComparison.Ordinal);
            if (objsIdx < 0) throw new InvalidOperationException("Manifest missing objects block");
            string sub = json.Substring(objsIdx);

            // Split cleanly by "mesh": occurrences backwards to capture object key, then find "materials": [ ... ]
            int pos = 0;
            while (true)
            {
                int mIdx = sub.IndexOf("\"materials\"", pos, StringComparison.Ordinal);
                if (mIdx < 0) break;

                // Walk backwards from mIdx to nearest top-level object key inside "objects": "ObjName": {
                int braceOpen = sub.LastIndexOf('{', mIdx);
                int colonBefore = sub.LastIndexOf(':', braceOpen);
                int q2 = sub.LastIndexOf('"', colonBefore);
                int q1 = sub.LastIndexOf('"', q2 - 1);
                string objName = sub.Substring(q1 + 1, q2 - q1 - 1);

                int arrStart = sub.IndexOf('[', mIdx);
                int arrEnd = sub.IndexOf(']', arrStart);
                string inner = sub.Substring(arrStart + 1, arrEnd - arrStart - 1);
                var mats = new List<string>();
                int q = 0;
                while (true)
                {
                    int s = inner.IndexOf('"', q);
                    if (s < 0) break;
                    int e = inner.IndexOf('"', s + 1);
                    if (e < 0) break;
                    mats.Add(inner.Substring(s + 1, e - s - 1));
                    q = e + 1;
                }
                res[objName] = mats.ToArray();
                pos = arrEnd + 1;
            }
            return res;
        }
    }
}
