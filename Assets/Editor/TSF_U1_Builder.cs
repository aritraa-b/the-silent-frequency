using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TSF.Test;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TSF.Editor
{
    /// <summary>
    /// Unity U1 setup & static inspection runner: configures FBX ModelImporters,
    /// creates URP/Lit materials from Blender manifest, instantiates models with
    /// deliberate colliders, builds TSF_U1_ImportTest.unity, and audits bounds.
    /// </summary>
    public static class TSF_U1_Builder
    {
        private const string ManifestRelativePath = "BlenderProject/exports/tsf_u1_manifest.json";
        private const string ModelsFolder = "Assets/Art/Models";
        private const string MaterialsFolder = "Assets/Art/Materials";
        private const string ScenePath = "Assets/Scenes/TSF_U1_ImportTest.unity";
        private const string ReportPath = "/tmp/tsf_u1_editor_report.txt";

        private static readonly string[] FbxFiles =
        {
            "Assets/Art/Models/TSF_Station_Exterior.fbx",
            "Assets/Art/Models/TSF_Int_Shell.fbx",
            "Assets/Art/Models/TSF_Terrain.fbx",
        };

        private static readonly HashSet<string> ExteriorMeshColliderTargets = new HashSet<string>
        {
            "TSF_Station_Walls",
            "TSF_Station_Foundation",
            "TSF_Station_Porch",
            "TSF_Station_Stairs",
            "TSF_Terrain_Base",
        };

        private static readonly HashSet<string> NoColliderTargets = new HashSet<string>
        {
            "TSF_Station_Roof",
            "TSF_Station_DoorFrame_Main",
            "TSF_Station_Door_Main",
            "TSF_Station_Window_A",
            "TSF_Station_Window_Broken",
            "TSF_Station_Window_East_1",
            "TSF_Station_Window_East_2",
            "TSF_Station_Window_Front_R",
            "TSF_Station_Window_Rear",
        };

        [Serializable]
        private class MaterialEntry
        {
            public string name;
            public float[] base_color_linear;
            public float[] base_color_srgb;
            public float[] emission_color_linear;
            public float[] emission_color_srgb;
            public float emission_strength;
            public float metallic;
            public float roughness;
            public float smoothness;
            public bool is_glass;
        }

        [Serializable]
        private class ObjectEntry
        {
            public string name;
            public string type;
            public string[] collections;
            public string[] materials;
            public int tris;
            public float[] blender_location;
            public float[] blender_bbox_min;
            public float[] blender_bbox_max;
            public float[] blender_size;
        }

        [Serializable]
        private class Manifest
        {
            public MaterialEntry[] materials_list;
            public ObjectEntry[] objects_list;
        }

        [MenuItem("TSF/U1/Run Setup and Scene Build")]
        public static void RunSetupAndBuildScene()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U1 EDITOR SETUP & BOUNDS AUDIT ===");

            string projectRoot = Directory.GetCurrentDirectory();
            string manifestPath = Path.Combine(projectRoot, ManifestRelativePath);
            if (!File.Exists(manifestPath))
            {
                throw new FileNotFoundException("Manifest not found: " + manifestPath);
            }

            Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(manifestPath, Encoding.UTF8));
            if (manifest == null || manifest.materials_list == null || manifest.objects_list == null)
            {
                throw new InvalidOperationException("Failed to deserialize tsf_u1_manifest.json");
            }

            // 1. Configure ModelImporters (1 unit = 1m, no embedded materials, no lights/cams)
            foreach (string fbxPath in FbxFiles)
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
                sb.AppendLine($"Imported {fbxPath} (fileScale={importer.fileScale}, globalScale={importer.globalScale}, materialImportMode={importer.materialImportMode})");
            }

            // 2. Create URP/Lit materials in Assets/Art/Materials/
            if (!AssetDatabase.IsValidFolder(MaterialsFolder))
            {
                AssetDatabase.CreateFolder("Assets/Art", "Materials");
            }

            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                throw new InvalidOperationException("Shader 'Universal Render Pipeline/Lit' not found!");
            }

            var matDict = new Dictionary<string, Material>();
            foreach (MaterialEntry m in manifest.materials_list)
            {
                string matAssetPath = $"{MaterialsFolder}/{m.name}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matAssetPath);
                if (mat == null)
                {
                    mat = new Material(urpLit);
                    AssetDatabase.CreateAsset(mat, matAssetPath);
                }
                else
                {
                    mat.shader = urpLit;
                }

                Color baseSrgb = new Color(
                    m.base_color_srgb[0],
                    m.base_color_srgb[1],
                    m.base_color_srgb[2],
                    1.0f
                );
                mat.SetColor("_BaseColor", baseSrgb);
                mat.SetFloat("_Metallic", m.metallic);
                mat.SetFloat("_Smoothness", m.smoothness);

                if (m.emission_strength > 0.0001f)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    // URP _EmissionColor takes HDR linear color values
                    Color hdrEmission = new Color(
                        m.emission_color_linear[0] * m.emission_strength,
                        m.emission_color_linear[1] * m.emission_strength,
                        m.emission_color_linear[2] * m.emission_strength,
                        1.0f
                    );
                    mat.SetColor("_EmissionColor", hdrEmission);
                }
                else
                {
                    mat.DisableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", Color.black);
                }

                EditorUtility.SetDirty(mat);
                matDict[m.name] = mat;
                sb.AppendLine($"Material {m.name}: sRGB=({baseSrgb.r:F3},{baseSrgb.g:F3},{baseSrgb.b:F3}) smooth={m.smoothness:F2} met={m.metallic:F2} emit={m.emission_strength:F2}");
            }
            AssetDatabase.SaveAssets();

            // 3. Create new scene TSF_U1_ImportTest.unity (leave SampleScene untouched)
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

            // Configure clean test lighting
            Camera defaultCam = Camera.main;
            if (defaultCam != null)
            {
                UnityEngine.Object.DestroyImmediate(defaultCam.gameObject);
            }

            Light dirLight = UnityEngine.Object.FindAnyObjectByType<Light>();
            if (dirLight != null)
            {
                dirLight.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
                dirLight.intensity = 1.15f;
                dirLight.color = new Color(0.92f, 0.94f, 1.0f);
            }
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.28f, 0.30f, 0.34f);

            var objManifest = manifest.objects_list.ToDictionary(x => x.name, x => x);

            // 4. Instantiate FBXs at world origin
            var instances = new List<GameObject>();
            foreach (string fbxPath in FbxFiles)
            {
                GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (asset == null)
                {
                    throw new InvalidOperationException("Failed to load FBX prefab: " + fbxPath);
                }
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, scene);
                inst.transform.position = Vector3.zero;
                inst.transform.rotation = Quaternion.identity;
                inst.transform.localScale = Vector3.one;
                instances.Add(inst);
            }

            // 5. Assign materials, static flags, and colliders
            var missingMatObjects = new List<string>();
            var colliderLog = new List<string>();
            var boundsReport = new List<string>();

            foreach (GameObject root in instances)
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    GameObject go = t.gameObject;
                    string objName = go.name;
                    string lookupName = objName == "TSF_Terrain" ? "TSF_Terrain_Base" : objName;

                    MeshRenderer mr = go.GetComponent<MeshRenderer>();
                    MeshFilter mf = go.GetComponent<MeshFilter>();
                    if (t == root.transform && mr == null)
                    {
                        continue;
                    }

                    // Remove any default colliders just in case
                    foreach (Collider existing in go.GetComponents<Collider>())
                    {
                        UnityEngine.Object.DestroyImmediate(existing);
                    }

                    if (mr != null && mf != null && mf.sharedMesh != null)
                    {
                        if (objManifest.TryGetValue(lookupName, out ObjectEntry meta))
                        {
                            int slotCount = mr.sharedMaterials.Length;
                            if (meta.materials == null || meta.materials.Length == 0)
                            {
                                missingMatObjects.Add($"{objName} (no materials in manifest)");
                            }
                            else
                            {
                                var assigned = new Material[slotCount];
                                for (int i = 0; i < slotCount; i++)
                                {
                                    string mName = i < meta.materials.Length ? meta.materials[i] : meta.materials[0];
                                    if (!string.IsNullOrEmpty(mName) && matDict.TryGetValue(mName, out Material mat))
                                    {
                                        assigned[i] = mat;
                                    }
                                    else
                                    {
                                        missingMatObjects.Add($"{objName}[slot {i}]->{mName}");
                                    }
                                }
                                mr.sharedMaterials = assigned;
                            }

                            if (slotCount != meta.materials.Length)
                            {
                                sb.AppendLine($"NOTE slotCount mismatch on {objName}: Unity slots={slotCount}, manifest={meta.materials.Length}");
                            }
                        }
                        else
                        {
                            missingMatObjects.Add($"{objName} (not in manifest)");
                        }

                        // Colliders & static flags
                        bool isDoorLeaf = lookupName == "TSF_Station_Door_Main";
                        GameObjectUtility.SetStaticEditorFlags(
                            go,
                            isDoorLeaf ? (StaticEditorFlags)0 : StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic
                        );

                        if (lookupName.StartsWith("TSF_Int_"))
                        {
                            var bc = go.AddComponent<BoxCollider>();
                            colliderLog.Add($"BoxCollider: {objName} center={bc.center} size={bc.size} worldBounds={mr.bounds}");
                        }
                        else if (ExteriorMeshColliderTargets.Contains(lookupName))
                        {
                            var mc = go.AddComponent<MeshCollider>();
                            mc.sharedMesh = mf.sharedMesh;
                            mc.convex = false;
                            colliderLog.Add($"MeshCollider(non-convex): {objName} tris={mf.sharedMesh.triangles.Length / 3} worldBounds={mr.bounds}");
                        }
                        else if (NoColliderTargets.Contains(lookupName))
                        {
                            colliderLog.Add($"NoCollider: {objName} (static={!isDoorLeaf})");
                        }
                        else
                        {
                            colliderLog.Add($"UNEXPECTED mesh object (NoCollider): {objName}");
                        }

                        // Bounds comparison against Blender
                        if (objManifest.TryGetValue(lookupName, out ObjectEntry objMeta))
                        {
                            Vector3 uSize = mr.bounds.size;
                            Vector3 uMin = mr.bounds.min;
                            Vector3 uMax = mr.bounds.max;
                            // Blender size is (X, Y_depth, Z_height). Unity Y-up size should match (X, Z_height, Y_depth).
                            float bX = objMeta.blender_size[0];
                            float bY = objMeta.blender_size[1];
                            float bZ = objMeta.blender_size[2];
                            float dx = Mathf.Abs(uSize.x - bX);
                            float dy = Mathf.Abs(uSize.y - bZ);
                            float dz = Mathf.Abs(uSize.z - bY);
                            if (lookupName == "TSF_Station_Walls" || lookupName == "TSF_Terrain_Base" || lookupName.StartsWith("TSF_Int_Floor_") || lookupName.StartsWith("TSF_Int_Ceiling_") || lookupName == "TSF_Station_Door_Main" || lookupName == "TSF_Station_DoorFrame_Main" || lookupName == "TSF_Station_Porch" || lookupName == "TSF_Station_Stairs")
                            {
                                boundsReport.Add(
                                    $"BOUNDS {objName}: Unity min={VecStr(uMin)} max={VecStr(uMax)} size={VecStr(uSize)} | Blender size=({bX:F4}, {bY:F4}, {bZ:F4}) | sizeDiff(U_xyz vs B_xzy)=({dx:F5}, {dy:F5}, {dz:F5}) rot={go.transform.eulerAngles}"
                                );
                            }
                        }
                    }
                    else
                    {
                        // Empty (e.g., TSF_Int_DoorMarker_D*)
                        colliderLog.Add($"Empty: {objName} worldPos={VecStr(t.position)}");
                    }
                }
            }

            // Verify zero unassigned/default materials
            foreach (GameObject root in instances)
            {
                foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr.sharedMaterials == null || mr.sharedMaterials.Length == 0 ||
                        mr.sharedMaterials.Any(m => m == null || m.name == "Default-Material" || !m.name.StartsWith("TSF_Mat_")))
                    {
                        missingMatObjects.Add($"RENDERER_CHECK_FAIL: {mr.gameObject.name}");
                    }
                }
            }

            // 6. Create PlayerRig with CharacterController & TSF_TempWalker
            GameObject stairsGo = GameObject.Find("TSF_Station_Stairs");
            GameObject doorFrameGo = GameObject.Find("TSF_Station_DoorFrame_Main");
            GameObject porchGo = GameObject.Find("TSF_Station_Porch");

            Vector3 stairsCenter = stairsGo != null ? stairsGo.GetComponent<MeshRenderer>().bounds.center : Vector3.zero;
            Vector3 doorCenter = doorFrameGo != null ? doorFrameGo.GetComponent<MeshRenderer>().bounds.center : new Vector3(0f, 0f, 2.62f);
            Vector3 inwardDir = new Vector3(doorCenter.x - stairsCenter.x, 0f, doorCenter.z - stairsCenter.z).normalized;
            if (inwardDir.sqrMagnitude < 0.01f) inwardDir = Vector3.forward;

            // Spawn just outside stairs on flat entrance pad facing doorway
            Vector3 spawnPos = new Vector3(doorCenter.x, 0.02f, stairsCenter.z) - inwardDir * 1.5f;
            Physics.SyncTransforms();
            if (Physics.Raycast(spawnPos + Vector3.up * 5f, Vector3.down, out RaycastHit groundHit, 20f))
            {
                spawnPos.y = groundHit.point.y + 0.01f;
            }

            var playerRig = new GameObject("TSF_PlayerRig");
            playerRig.transform.position = spawnPos;
            playerRig.transform.rotation = Quaternion.LookRotation(inwardDir, Vector3.up);

            var cc = playerRig.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.stepOffset = 0.3f;
            cc.slopeLimit = 45f;
            cc.skinWidth = 0.08f;
            cc.center = new Vector3(0f, 0.9f, 0f);

            playerRig.AddComponent<TSF_TempWalker>();

            var camGo = new GameObject("PlayerCamera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(playerRig.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.62f, 0f);
            camGo.transform.localRotation = Quaternion.identity;
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 200f;
            camGo.AddComponent<AudioListener>();

            // 7. Save scene
            if (!Directory.Exists("Assets/Scenes"))
            {
                Directory.CreateDirectory("Assets/Scenes");
            }
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, ScenePath);
            if (!saved)
            {
                throw new InvalidOperationException("Failed to save scene " + ScenePath);
            }
            AssetDatabase.SaveAssets();

            sb.AppendLine($"Saved Scene: {ScenePath} (spawnPos={VecStr(spawnPos)}, inwardDir={VecStr(inwardDir)})");
            sb.AppendLine($"Materials unassigned/invalid count: {missingMatObjects.Count}");
            foreach (string mm in missingMatObjects) sb.AppendLine("  MISSING_MAT: " + mm);

            sb.AppendLine("--- BOUNDS COMPARISON ---");
            foreach (string b in boundsReport) sb.AppendLine("  " + b);

            sb.AppendLine("--- COLLIDER SUMMARY ---");
            foreach (string c in colliderLog) sb.AppendLine("  " + c);

            string report = sb.ToString();
            File.WriteAllText(ReportPath, report, Encoding.UTF8);
            Debug.Log(report);
        }

        private static string VecStr(Vector3 v)
        {
            return $"({v.x:F4}, {v.y:F4}, {v.z:F4})";
        }
    }
}
