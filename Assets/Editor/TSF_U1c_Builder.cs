using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TSF.Doors;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TSF.Editor
{
    /// <summary>
    /// Unity U1c scene & asset setup: imports TSF_Int_Doors.fbx and TSF_Int_WindowTrim.fbx,
    /// assigns existing URP materials, builds TSF_U1c_DoorTest.unity from TSF_U1_ImportTest.unity
    /// without modifying existing scenes/materials, wires hinge pivots + TSF_Door + BoxColliders.
    /// </summary>
    public static class TSF_U1c_Builder
    {
        private const string ManifestRelativePath = "BlenderProject/exports/tsf_u1c_manifest.json";
        private const string SourceScenePath = "Assets/Scenes/TSF_U1_ImportTest.unity";
        private const string TargetScenePath = "Assets/Scenes/TSF_U1c_DoorTest.unity";
        private const string MaterialsFolder = "Assets/Art/Materials";
        private const string ReportPath = "/tmp/tsf_u1c_editor_report.txt";

        private static readonly string[] NewFbxFiles =
        {
            "Assets/Art/Models/TSF_Int_Doors.fbx",
            "Assets/Art/Models/TSF_Int_WindowTrim.fbx",
        };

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

        [MenuItem("TSF/U1c/Build Door Test Scene")]
        public static void RunSetupAndBuildScene()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U1c EDITOR SETUP ===");

            string projectRoot = Directory.GetCurrentDirectory();
            string manifestPath = Path.Combine(projectRoot, ManifestRelativePath);
            Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath, Encoding.UTF8));
            if (manifest == null || manifest.objects == null || manifest.door_pivots == null)
            {
                throw new InvalidOperationException("Failed to deserialize tsf_u1c_manifest.json");
            }

            // 1. Configure FBX ModelImporters (scale 1, no embedded mats, no lights/cams)
            foreach (string fbxPath in NewFbxFiles)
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
                sb.AppendLine($"Imported {fbxPath}");
            }

            // 2. Load EXISTING Unity materials (create NO new materials)
            var matCache = new Dictionary<string, Material>();
            foreach (string mName in new[] { "TSF_Mat_Wood_Weathered", "TSF_Mat_Wood_Dark", "TSF_Mat_Metal_Rusted" })
            {
                string p = $"{MaterialsFolder}/{mName}.mat";
                Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null)
                {
                    throw new FileNotFoundException("Existing material not found: " + p);
                }
                matCache[mName] = m;
            }

            // 3. Copy TSF_U1_ImportTest.unity -> TSF_U1c_DoorTest.unity (leave ImportTest untouched)
            if (!File.Exists(SourceScenePath))
            {
                throw new FileNotFoundException("Source scene missing: " + SourceScenePath);
            }
            Scene scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);

            // Instantiate TSF_Int_Doors and TSF_Int_WindowTrim at origin
            GameObject doorsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NewFbxFiles[0]);
            GameObject trimPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NewFbxFiles[1]);
            GameObject doorsInst = (GameObject)PrefabUtility.InstantiatePrefab(doorsPrefab, scene);
            GameObject trimInst = (GameObject)PrefabUtility.InstantiatePrefab(trimPrefab, scene);
            doorsInst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            doorsInst.transform.localScale = Vector3.one;
            trimInst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            trimInst.transform.localScale = Vector3.one;

            // Unpack TSF_Int_Doors and TSF_Station_Exterior scene instances ONLY so leaves can be reparented under hinge pivots
            PrefabUtility.UnpackPrefabInstance(doorsInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            GameObject stationExt = GameObject.Find("TSF_Station_Exterior");
            if (stationExt != null && PrefabUtility.IsPartOfPrefabInstance(stationExt))
            {
                PrefabUtility.UnpackPrefabInstance(stationExt, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            // 4. Assign existing materials & static flags, NO colliders on frames/handles/window casings
            var objMeta = manifest.objects.ToDictionary(o => o.name, o => o);
            var missingMats = new List<string>();

            foreach (GameObject root in new[] { doorsInst, trimInst })
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t == root.transform) continue;
                    GameObject go = t.gameObject;

                    foreach (Collider c in go.GetComponents<Collider>())
                    {
                        UnityEngine.Object.DestroyImmediate(c);
                    }

                    var mr = go.GetComponent<MeshRenderer>();
                    if (mr != null)
                    {
                        if (objMeta.TryGetValue(go.name, out ObjEntry entry) && entry.materials != null && entry.materials.Length > 0)
                        {
                            int slots = mr.sharedMaterials.Length;
                            var mats = new Material[slots];
                            for (int i = 0; i < slots; i++)
                            {
                                string mn = i < entry.materials.Length ? entry.materials[i] : entry.materials[0];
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
                            missingMats.Add(go.name + " (missing manifest/materials)");
                        }

                        bool isDynamicDoorPart = go.name.Contains("_Leaf") || go.name.Contains("_Handle");
                        GameObjectUtility.SetStaticEditorFlags(
                            go,
                            isDynamicDoorPart
                                ? (StaticEditorFlags)0
                                : StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic
                        );
                    }
                }
            }

            if (missingMats.Count > 0)
            {
                throw new InvalidOperationException("Unassigned materials: " + string.Join(", ", missingMats));
            }

            // 5. Build hinge pivot GameObjects, reparent leaves, add BoxColliders & TSF_Door component
            var pivotsRoot = new GameObject("TSF_Door_Pivots");
            foreach (PivotEntry pe in manifest.door_pivots)
            {
                GameObject leafGo = GameObject.Find(pe.leaf_name);
                if (leafGo == null)
                {
                    throw new InvalidOperationException("Leaf GameObject not found: " + pe.leaf_name);
                }

                // Blender (x, y, z) -> Unity (-x, z, -y)
                Vector3 hingeWorld = new Vector3(-pe.blender_hinge[0], pe.blender_hinge[2], -pe.blender_hinge[1]);
                string pivotName = pe.leaf_name == "TSF_Station_Door_Main"
                    ? "TSF_Door_Main_Pivot"
                    : pe.leaf_name.Replace("TSF_Prop_Door_Interior_", "TSF_Door_").Replace("_Leaf", "_Pivot");

                var pivotGo = new GameObject(pivotName);
                pivotGo.transform.SetParent(pivotsRoot.transform, true);
                pivotGo.transform.position = hingeWorld;
                pivotGo.transform.rotation = Quaternion.identity;
                pivotGo.transform.localScale = Vector3.one;

                // Reparent leaf (and its handle child) cleanly under pivot
                leafGo.transform.SetParent(pivotGo.transform, true);

                // Ensure non-static & exact BoxCollider on every leaf (NOT on handles/frames/casings)
                GameObjectUtility.SetStaticEditorFlags(leafGo, (StaticEditorFlags)0);
                foreach (Collider existingCol in leafGo.GetComponents<Collider>())
                {
                    UnityEngine.Object.DestroyImmediate(existingCol);
                }
                var bc = leafGo.AddComponent<BoxCollider>();
                if (pe.leaf_name == "TSF_Station_Door_Main")
                {
                    // Size BoxCollider to the 1.28 x 2.22 x 0.08 door wood slab (leaf local origin is already at slab Z center (-0.64, 2.58, 0.45) in Blender)
                    bc.center = new Vector3(-0.64f, 1.11f, 0.00f);
                    bc.size = new Vector3(1.28f, 2.22f, 0.08f);
                }

                var doorComp = pivotGo.AddComponent<TSF_Door>();
                doorComp.Configure(pivotGo.transform, 0f, pe.unity_open_angle, pe.is_locked, 180f);

                sb.AppendLine($"Door {pe.leaf_name}: pivot={pivotName} worldPos={VecStr(hingeWorld)} openAngle={pe.unity_open_angle:F1}deg locked={pe.is_locked} boxCenter={VecStr(bc.center)} boxSize={VecStr(bc.size)}");
            }

            // 6. Save TSF_U1c_DoorTest.unity (never overwriting TSF_U1_ImportTest.unity)
            bool saved = EditorSceneManager.SaveScene(scene, TargetScenePath);
            if (!saved)
            {
                throw new InvalidOperationException("Failed to save " + TargetScenePath);
            }
            AssetDatabase.SaveAssets();

            sb.AppendLine($"Saved Scene: {TargetScenePath}");
            sb.AppendLine($"Missing material count: {missingMats.Count}");
            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }

        private static string VecStr(Vector3 v) => $"({v.x:F4}, {v.y:F4}, {v.z:F4})";
    }
}
