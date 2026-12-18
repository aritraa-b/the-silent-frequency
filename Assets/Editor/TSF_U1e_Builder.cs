using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TSF.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TSF.Editor
{
    /// <summary>
    /// Unity U1e setup & scene builder: imports TSF_RoomD_Props.fbx, assigns ONLY
    /// existing URP materials (creating zero new materials), builds TSF_U1e_RoomDTest.unity
    /// from TSF_U1d_RoomBTest.unity without altering existing scenes/assets, wires
    /// solid colliders, Interactable triggers, and TSF_InteractMarker components.
    /// </summary>
    public static class TSF_U1e_Builder
    {
        private const string FbxPath = "Assets/Art/Models/TSF_RoomD_Props.fbx";
        private const string ManifestRelativePath = "BlenderProject/exports/tsf_u1e_manifest.json";
        private const string MarkersRelativePath = "BlenderProject/exports/tsf_roomd_markers.json";
        private const string SourceScenePath = "Assets/Scenes/TSF_U1d_RoomBTest.unity";
        private const string TargetScenePath = "Assets/Scenes/TSF_U1e_RoomDTest.unity";
        private const string MaterialsFolder = "Assets/Art/Materials";
        private const string ReportPath = "/tmp/tsf_u1e_editor_report.txt";
        private const string InteractableLayerName = "Interactable";

        private static readonly HashSet<string> SolidTargets = new HashSet<string>
        {
            "TSF_Prop_BreakerPanel",
            "TSF_Prop_FuseBox",
            "TSF_Prop_MetalShelf_A",
            "TSF_Prop_MetalShelf_B",
            "TSF_Prop_Workbench",
            "TSF_Prop_Barrel_Fuel",
            "TSF_Prop_FireExtinguisher",
            "TSF_Prop_Crate_1",
            "TSF_Prop_Crate_2",
            "TSF_Prop_Crate_3",
            "TSF_Prop_Crate_4",
        };

        private static readonly HashSet<string> NoColliderTargets = new HashSet<string>
        {
            "TSF_Prop_PowerConduit",
            "TSF_Prop_PowerNote",
            "TSF_Prop_HangingLamp",
            "TSF_Prop_BreakerPanel_StatusLamps",
        };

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

        [MenuItem("TSF/U1e/Build Room D Test Scene")]
        public static void RunSetupAndBuildScene()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U1e EDITOR SETUP ===");

            string projectRoot = Directory.GetCurrentDirectory();
            Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(projectRoot, ManifestRelativePath), Encoding.UTF8));
            MarkersFile markersFile = JsonUtility.FromJson<MarkersFile>(File.ReadAllText(Path.Combine(projectRoot, MarkersRelativePath), Encoding.UTF8));
            if (manifest == null || manifest.objects == null || markersFile == null || markersFile.markers == null)
            {
                throw new InvalidOperationException("Failed to deserialize tsf_u1e_manifest.json or tsf_roomd_markers.json");
            }

            // 1. Verify existing Interactable layer (must exist from U1d)
            int interactableLayer = LayerMask.NameToLayer(InteractableLayerName);
            if (interactableLayer < 0)
            {
                throw new InvalidOperationException("Expected existing layer 'Interactable' in TagManager.asset");
            }
            sb.AppendLine($"Interactable layer index: {interactableLayer}");

            // 2. Verify existing Unity material count = 16 (create ZERO new materials)
            string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { MaterialsFolder });
            sb.AppendLine($"Existing materials in {MaterialsFolder} BEFORE import: {matGuids.Length}");
            if (matGuids.Length != 16)
            {
                throw new InvalidOperationException($"Expected 16 existing materials in {MaterialsFolder}, found {matGuids.Length}");
            }

            // 3. Configure FBX ModelImporter
            AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
            if (importer == null)
            {
                throw new InvalidOperationException("ModelImporter missing for " + FbxPath);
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
            sb.AppendLine($"Imported {FbxPath} (globalScale={importer.globalScale}, useFileScale={importer.useFileScale}, materialImportMode={importer.materialImportMode})");

            // 4. Load EXISTING materials by exact name (never create or alter any material)
            var matCache = new Dictionary<string, Material>();
            foreach (ObjEntry oe in manifest.objects)
            {
                if (oe.materials == null) continue;
                foreach (string mn in oe.materials)
                {
                    if (string.IsNullOrEmpty(mn) || matCache.ContainsKey(mn)) continue;
                    string matPath = $"{MaterialsFolder}/{mn}.mat";
                    Material existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (existing == null)
                    {
                        throw new FileNotFoundException("Required existing material not found (create NO new materials): " + matPath);
                    }
                    matCache[mn] = existing;
                    sb.AppendLine($"Assigned EXISTING material: {matPath}");
                }
            }

            // 5. Open TSF_U1d_RoomBTest.unity and save as NEW TSF_U1e_RoomDTest.unity
            if (!File.Exists(SourceScenePath))
            {
                throw new FileNotFoundException("Source scene missing: " + SourceScenePath);
            }
            Scene scene = EditorSceneManager.OpenScene(SourceScenePath, OpenSceneMode.Single);

            GameObject propsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (propsPrefab == null)
            {
                throw new InvalidOperationException("Failed to load FBX prefab: " + FbxPath);
            }
            GameObject propsInst = (GameObject)PrefabUtility.InstantiatePrefab(propsPrefab, scene);
            propsInst.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            propsInst.transform.localScale = Vector3.one;

            var objMeta = manifest.objects.ToDictionary(o => o.name, o => o);
            var markerMeta = markersFile.markers.ToDictionary(m => m.name, m => m);
            var missingMats = new List<string>();

            foreach (Transform t in propsInst.GetComponentsInChildren<Transform>(true))
            {
                if (t == propsInst.transform) continue;
                GameObject go = t.gameObject;

                foreach (Collider c in go.GetComponents<Collider>())
                {
                    UnityEngine.Object.DestroyImmediate(c);
                }

                var mr = go.GetComponent<MeshRenderer>();
                var mf = go.GetComponent<MeshFilter>();
                if (mr != null && mf != null && mf.sharedMesh != null)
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
                        missingMats.Add(go.name + " (missing manifest materials)");
                    }

                    bool isLever = go.name.StartsWith("TSF_Prop_BreakerPanel_Switch_");
                    bool hasTrigger = isLever || go.name == "TSF_Prop_FuseBox" || go.name == "TSF_Prop_PowerNote";
                    bool isDynamicOrTrigger = hasTrigger || go.name == "TSF_Prop_BreakerPanel_StatusLamps";
                    GameObjectUtility.SetStaticEditorFlags(
                        go,
                        isDynamicOrTrigger
                            ? (StaticEditorFlags)0
                            : StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic
                    );

                    // Solid colliders
                    if (SolidTargets.Contains(go.name))
                    {
                        if (go.name == "TSF_Prop_Barrel_Fuel")
                        {
                            var cap = go.AddComponent<CapsuleCollider>();
                            cap.isTrigger = false;
                            Vector3 lu = go.transform.InverseTransformDirection(Vector3.up);
                            cap.direction = Mathf.Abs(lu.z) > 0.8f ? 2 : (Mathf.Abs(lu.y) > 0.8f ? 1 : 0);
                            Bounds mb = mf.sharedMesh.bounds;
                            cap.center = mb.center;
                            float[] dims = { mb.size.x, mb.size.y, mb.size.z };
                            float rMax = 0f;
                            for (int a = 0; a < 3; a++) if (a != cap.direction) rMax = Mathf.Max(rMax, dims[a] * 0.5f);
                            cap.radius = rMax;
                            cap.height = dims[cap.direction];
                            Physics.SyncTransforms();
                            sb.AppendLine($"Collider SOLID CapsuleCollider on {go.name}: dir={cap.direction} worldSize={VecStr(cap.bounds.size)}");
                        }
                        else
                        {
                            var bc = go.AddComponent<BoxCollider>();
                            bc.isTrigger = false;
                            sb.AppendLine($"Collider SOLID BoxCollider on {go.name}: center={VecStr(bc.center)} size={VecStr(bc.size)}");
                        }
                    }

                    // Trigger colliders (FuseBox has both solid BoxCollider + larger trigger BoxCollider; PowerNote has trigger only)
                    if (isLever)
                    {
                        var trig = go.AddComponent<BoxCollider>();
                        trig.isTrigger = true;
                        trig.center = mf.sharedMesh.bounds.center;
                        Vector3 ls = go.transform.InverseTransformVector(new Vector3(0.08f, 0.12f, 0.10f));
                        trig.size = new Vector3(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z));
                        go.layer = interactableLayer;
                        Physics.SyncTransforms();
                        sb.AppendLine($"Collider TRIGGER BoxCollider on {go.name} (layer={LayerMask.LayerToName(go.layer)}): worldSize={VecStr(trig.bounds.size)} worldCenter={VecStr(trig.bounds.center)}");
                    }
                    else if (go.name == "TSF_Prop_FuseBox")
                    {
                        var trig = go.AddComponent<BoxCollider>();
                        trig.isTrigger = true;
                        Bounds mb = mf.sharedMesh.bounds;
                        trig.center = mb.center;
                        Vector3 pad = go.transform.InverseTransformVector(new Vector3(0.04f, 0.04f, 0.06f));
                        trig.size = mb.size + new Vector3(Mathf.Abs(pad.x), Mathf.Abs(pad.y), Mathf.Abs(pad.z));
                        go.layer = interactableLayer;
                        Physics.SyncTransforms();
                        sb.AppendLine($"Collider TRIGGER BoxCollider on {go.name} (layer={LayerMask.LayerToName(go.layer)}): worldSize={VecStr(trig.bounds.size)}");
                    }
                    else if (go.name == "TSF_Prop_PowerNote")
                    {
                        // Spec: NO solid collider on PowerNote, plus Trigger BoxCollider on Interactable layer slightly larger than mesh
                        var trig = go.AddComponent<BoxCollider>();
                        trig.isTrigger = true;
                        Bounds mb = mf.sharedMesh.bounds;
                        trig.center = mb.center;
                        Vector3 pad = go.transform.InverseTransformVector(new Vector3(0.04f, 0.04f, 0.06f));
                        trig.size = mb.size + new Vector3(Mathf.Abs(pad.x), Mathf.Abs(pad.y), Mathf.Abs(pad.z));
                        go.layer = interactableLayer;
                        Physics.SyncTransforms();
                        sb.AppendLine($"Collider TRIGGER-ONLY BoxCollider on {go.name} (layer={LayerMask.LayerToName(go.layer)}): worldSize={VecStr(trig.bounds.size)}");
                    }
                    else if (NoColliderTargets.Contains(go.name))
                    {
                        sb.AppendLine($"Collider NONE on {go.name}");
                    }
                }
                else if (go.name.StartsWith("TSF_Int_Interact_"))
                {
                    if (!markerMeta.TryGetValue(go.name, out MarkerEntry me))
                    {
                        throw new InvalidOperationException("Missing marker metadata for " + go.name);
                    }
                    var comp = go.GetComponent<TSF_InteractMarker>();
                    if (comp == null) comp = go.AddComponent<TSF_InteractMarker>();
                    comp.action = me.action;
                    comp.requiredState = me.required_state;
                    comp.noiseLevel = me.noise_level;
                    comp.promptText = me.prompt_text;
                    sb.AppendLine($"Marker attached: {go.name} pos={VecStr(go.transform.position)} action={comp.action} req={comp.requiredState} noise={comp.noiseLevel} prompt=\"{comp.promptText}\"");
                }
            }

            if (missingMats.Count > 0)
            {
                throw new InvalidOperationException("Slots without material: " + string.Join(", ", missingMats));
            }

            // Confirm total material count in Assets/Art/Materials is still 16
            string[] postMatGuids = AssetDatabase.FindAssets("t:Material", new[] { MaterialsFolder });
            if (postMatGuids.Length != 16)
            {
                throw new InvalidOperationException($"Material count changed after setup: {postMatGuids.Length}");
            }

            for (int i = 1; i <= 6; i++)
            {
                GameObject sw = GameObject.Find($"TSF_Prop_BreakerPanel_Switch_{i}");
                sb.AppendLine($"Pivot check {sw.name}: parent={sw.transform.parent.name} pos={VecStr(sw.transform.position)} right={VecStr(sw.transform.right)} up={VecStr(sw.transform.up)} forward={VecStr(sw.transform.forward)}");
            }

            bool saved = EditorSceneManager.SaveScene(scene, TargetScenePath);
            if (!saved)
            {
                throw new InvalidOperationException("Failed to save " + TargetScenePath);
            }
            AssetDatabase.SaveAssets();

            sb.AppendLine($"Saved Scene: {TargetScenePath}");
            sb.AppendLine($"Materials total in {MaterialsFolder}: {postMatGuids.Length}");
            sb.AppendLine($"Slots without material: {missingMats.Count}");
            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }

        private static string VecStr(Vector3 v) => $"({v.x:F4}, {v.y:F4}, {v.z:F4})";
    }
}
