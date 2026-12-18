using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TSF.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TSF.Editor
{
    /// <summary>
    /// Unity U1d setup & scene builder: imports TSF_RoomB_Props.fbx, creates missing
    /// URP/Lit materials (including TSF_Mat_Paper_Aged and TSF_Mat_Metal_DarkSteel with
    /// linear->sRGB conversion), creates Interactable layer, builds TSF_U1d_RoomBTest.unity
    /// from TSF_U1c_DoorTest.unity without altering existing assets/scenes, wires colliders & markers.
    /// </summary>
    public static class TSF_U1d_Builder
    {
        private const string FbxPath = "Assets/Art/Models/TSF_RoomB_Props.fbx";
        private const string ManifestRelativePath = "BlenderProject/exports/tsf_u1d_manifest.json";
        private const string MarkersRelativePath = "BlenderProject/exports/tsf_roomb_markers.json";
        private const string SourceScenePath = "Assets/Scenes/TSF_U1c_DoorTest.unity";
        private const string TargetScenePath = "Assets/Scenes/TSF_U1d_RoomBTest.unity";
        private const string MaterialsFolder = "Assets/Art/Materials";
        private const string ReportPath = "/tmp/tsf_u1d_editor_report.txt";
        private const string InteractableLayerName = "Interactable";

        private static readonly HashSet<string> SolidBoxTargets = new HashSet<string>
        {
            "TSF_Prop_RadioConsole",
            "TSF_Prop_ReceiverRack_A",
            "TSF_Prop_ReceiverRack_B",
            "TSF_Prop_OperatorDesk",
            "TSF_Prop_FilingCabinet",
            "TSF_Prop_LowShelf",
            "TSF_Prop_Chair_Overturned",
            "TSF_Prop_CableConduit",
        };

        private static readonly HashSet<string> NoColliderTargets = new HashSet<string>
        {
            "TSF_Prop_OperatorChair",
            "TSF_Prop_DeskLamp",
            "TSF_Prop_ReelToReel",
            "TSF_Prop_WallMap",
            "TSF_Prop_ClueNote",
            "TSF_Prop_OverheadCables",
            "TSF_Prop_RadioConsole_MeterLamps",
        };

        [Serializable]
        private class MatEntry
        {
            public string name;
            public float[] base_color_linear;
            public float[] base_color_srgb;
            public float[] emission_color_linear;
            public float emission_strength;
            public float metallic;
            public float roughness;
            public float smoothness;
        }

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
            public MatEntry[] materials;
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

        [MenuItem("TSF/U1d/Build Room B Test Scene")]
        public static void RunSetupAndBuildScene()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TSF U1d EDITOR SETUP ===");

            string projectRoot = Directory.GetCurrentDirectory();
            Manifest manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(projectRoot, ManifestRelativePath), Encoding.UTF8));
            MarkersFile markersFile = JsonUtility.FromJson<MarkersFile>(File.ReadAllText(Path.Combine(projectRoot, MarkersRelativePath), Encoding.UTF8));
            if (manifest == null || manifest.objects == null || manifest.materials == null || markersFile == null || markersFile.markers == null)
            {
                throw new InvalidOperationException("Failed to deserialize tsf_u1d_manifest.json or tsf_roomb_markers.json");
            }

            // 1. Ensure Interactable layer exists in TagManager.asset
            int interactableLayer = EnsureLayer(InteractableLayerName);
            sb.AppendLine($"Interactable layer index: {interactableLayer}");

            // 2. Configure FBX ModelImporter (scale 1, no embedded materials, no lights/cams)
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

            // 3. Load existing Unity materials (DO NOT alter existing assets), create ONLY missing ones needed by Room B
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
            {
                throw new InvalidOperationException("Shader 'Universal Render Pipeline/Lit' not found");
            }

            var matManifestDict = manifest.materials.ToDictionary(m => m.name, m => m);
            var matCache = new Dictionary<string, Material>();
            var neededMatNames = new HashSet<string>();
            foreach (ObjEntry oe in manifest.objects)
            {
                if (oe.materials == null) continue;
                foreach (string mn in oe.materials)
                {
                    if (!string.IsNullOrEmpty(mn)) neededMatNames.Add(mn);
                }
            }

            foreach (string mName in neededMatNames.OrderBy(n => n))
            {
                string matPath = $"{MaterialsFolder}/{mName}.mat";
                Material existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (existing != null)
                {
                    matCache[mName] = existing;
                    sb.AppendLine($"Reused EXISTING material: {matPath} (_BaseColor={ColorStr(existing.GetColor("_BaseColor"))}, metallic={existing.GetFloat("_Metallic"):F2}, smoothness={existing.GetFloat("_Smoothness"):F2})");
                    continue;
                }

                if (!matManifestDict.TryGetValue(mName, out MatEntry me))
                {
                    throw new InvalidOperationException("Material missing from manifest: " + mName);
                }

                Material newMat = new Material(urpLit);
                Color srgbBase = new Color(me.base_color_srgb[0], me.base_color_srgb[1], me.base_color_srgb[2], 1.0f);
                newMat.SetColor("_BaseColor", srgbBase);
                newMat.SetFloat("_Metallic", me.metallic);
                newMat.SetFloat("_Smoothness", me.smoothness);

                if (me.emission_strength > 0.0001f)
                {
                    newMat.EnableKeyword("_EMISSION");
                    newMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    Color hdrEmit = new Color(
                        me.emission_color_linear[0] * me.emission_strength,
                        me.emission_color_linear[1] * me.emission_strength,
                        me.emission_color_linear[2] * me.emission_strength,
                        1.0f
                    );
                    newMat.SetColor("_EmissionColor", hdrEmit);
                    sb.AppendLine($"Created NEW emissive material: {matPath} sRGB={ColorStr(srgbBase)} metallic={me.metallic:F2} smoothness={me.smoothness:F2} HDR_Emission={ColorStr(hdrEmit)}");
                }
                else
                {
                    newMat.DisableKeyword("_EMISSION");
                    newMat.SetColor("_EmissionColor", Color.black);
                    sb.AppendLine($"Created NEW material: {matPath} (from linear ({me.base_color_linear[0]:F4},{me.base_color_linear[1]:F4},{me.base_color_linear[2]:F4})) -> sRGB={ColorStr(srgbBase)} metallic={me.metallic:F2} smoothness={me.smoothness:F2}");
                }

                AssetDatabase.CreateAsset(newMat, matPath);
                matCache[mName] = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            }
            AssetDatabase.SaveAssets();

            // 4. Open TSF_U1c_DoorTest.unity and copy into NEW scene TSF_U1d_RoomBTest.unity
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

            // Assign materials, static flags, colliders, layers, and TSF_InteractMarker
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
                        missingMats.Add(go.name + " (missing manifest materials)");
                    }

                    bool isInteractTrigger = IsTriggerInteractable(go.name);
                    bool isDynamicOrTrigger = isInteractTrigger || go.name == "TSF_Prop_RadioConsole_MeterLamps";
                    GameObjectUtility.SetStaticEditorFlags(
                        go,
                        isDynamicOrTrigger
                            ? (StaticEditorFlags)0
                            : StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic
                    );

                    if (SolidBoxTargets.Contains(go.name))
                    {
                        if (go.name == "TSF_Prop_RadioConsole")
                        {
                            // Split console solid collision into lower desk/pedestal (full depth to -0.40 front lip)
                            // and upper rear bay (behind x=-0.18) so sloped front dials/buttons/switch triggers are never occluded by solid box.
                            var bcLower = go.AddComponent<BoxCollider>();
                            bcLower.isTrigger = false;
                            bcLower.center = new Vector3(0.0f, 0.0f, 0.20f);
                            bcLower.size = new Vector3(0.80f, 2.00f, 0.40f);

                            var bcUpperRear = go.AddComponent<BoxCollider>();
                            bcUpperRear.isTrigger = false;
                            bcUpperRear.center = new Vector3(-0.11f, 0.0f, 0.545f);
                            bcUpperRear.size = new Vector3(0.58f, 1.96f, 0.29f);
                            sb.AppendLine($"Collider SOLID 2x BoxCollider on {go.name}: lower=({VecStr(bcLower.center)},{VecStr(bcLower.size)}), upperRear=({VecStr(bcUpperRear.center)},{VecStr(bcUpperRear.size)})");
                        }
                        else
                        {
                            var bc = go.AddComponent<BoxCollider>();
                            bc.isTrigger = false;
                            sb.AppendLine($"Collider SOLID BoxCollider on {go.name}: center={VecStr(bc.center)} size={VecStr(bc.size)}");
                        }
                    }
                    else if (isInteractTrigger)
                    {
                        var bc = go.AddComponent<BoxCollider>();
                        bc.isTrigger = true;
                        go.layer = interactableLayer;
                        sb.AppendLine($"Collider TRIGGER BoxCollider on {go.name} (layer={LayerMask.LayerToName(go.layer)}): center={VecStr(bc.center)} size={VecStr(bc.size)}");
                    }
                    else if (NoColliderTargets.Contains(go.name))
                    {
                        sb.AppendLine($"Collider NONE on {go.name}");
                    }
                    else
                    {
                        throw new InvalidOperationException("Unclassified Room B mesh object: " + go.name);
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

            // Log dial & switch axes in imported Unity scene
            foreach (string cn in new[]
            {
                "TSF_Prop_RadioConsole_Dial_1",
                "TSF_Prop_RadioConsole_Dial_2",
                "TSF_Prop_RadioConsole_Dial_3",
                "TSF_Prop_RadioConsole_PowerSwitch"
            })
            {
                GameObject cgo = GameObject.Find(cn);
                sb.AppendLine($"Pivot check {cn}: parent={cgo.transform.parent.name} pos={VecStr(cgo.transform.position)} localEuler={VecStr(cgo.transform.localEulerAngles)} localForward={VecStr(cgo.transform.forward)} localUp={VecStr(cgo.transform.up)} localRight={VecStr(cgo.transform.right)}");
            }

            bool saved = EditorSceneManager.SaveScene(scene, TargetScenePath);
            if (!saved)
            {
                throw new InvalidOperationException("Failed to save " + TargetScenePath);
            }
            AssetDatabase.SaveAssets();

            sb.AppendLine($"Saved Scene: {TargetScenePath}");
            sb.AppendLine($"Slots without material: {missingMats.Count}");
            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
            Debug.Log(sb.ToString());
        }

        private static bool IsTriggerInteractable(string name)
        {
            return name.StartsWith("TSF_Prop_RadioConsole_Dial_")
                || name.StartsWith("TSF_Prop_RadioConsole_Button_")
                || name == "TSF_Prop_RadioConsole_PowerSwitch";
        }

        private static int EnsureLayer(string layerName)
        {
            int idx = LayerMask.NameToLayer(layerName);
            if (idx >= 0) return idx;

            var tagAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            var so = new SerializedObject(tagAssets[0]);
            SerializedProperty layersProp = so.FindProperty("layers");
            for (int i = 6; i < layersProp.arraySize; i++)
            {
                SerializedProperty sp = layersProp.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(sp.stringValue))
                {
                    sp.stringValue = layerName;
                    so.ApplyModifiedProperties();
                    return i;
                }
            }
            throw new InvalidOperationException("No free layer slot in TagManager.asset for " + layerName);
        }

        private static string VecStr(Vector3 v) => $"({v.x:F4}, {v.y:F4}, {v.z:F4})";
        private static string ColorStr(Color c) => $"({c.r:F6}, {c.g:F6}, {c.b:F6}, {c.a:F2})";
    }
}
