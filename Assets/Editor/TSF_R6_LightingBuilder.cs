using System.Collections.Generic;
using System.IO;
using TSF.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace TSF.Editor
{
    /// <summary>
    /// R6 — realistic lighting. Box-projected reflection probes in every room (A–E) and one over the clearing, baked
    /// with the station's powered lights OFF (the state the player arrives in), so metal, glass, varnish and the console
    /// reflect their own room instead of the sky. Soft shadows for each room's main lamp, the porch light and the gate
    /// lamp (no more light leaking through walls), a warm bulb for rooms C and E (wired into the power grid), and
    /// incandescent colour temperature on the lamps. Window glass gets environment reflections back.
    /// </summary>
    public static class TSF_R6_LightingBuilder
    {
        private const string Dir = "Assets/Lighting/R6";
        private const string RootName = "TSF_R6_Lighting";

        private static readonly string[] ShadowLights =
        {
            "TSF_Light_RoomA_Ceiling", "TSF_Light_RoomB_DeskLamp", "TSF_Light_RoomD_HangingLamp", "TSF_Light_Porch_Warm", "TSF_Light_GateLamp",
        };
        private static readonly string[] Lamps =
        {
            "TSF_Light_RoomA_Ceiling", "TSF_Light_RoomB_DeskLamp", "TSF_Light_RoomD_HangingLamp", "TSF_Light_Porch_Warm", "TSF_Light_GateLamp",
            "TSF_Light_EntranceSign", "TSF_Light_RoomB_Spill_WinE2", "TSF_Light_RoomB_Spill_WinRear", "TSF_Light_RoomD_Spill_WinE1", "TSF_Light_RoomD_Spill_WinFR",
        };

        private static void EnsureDir()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Lighting")) AssetDatabase.CreateFolder("Assets", "Lighting");
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/Lighting", "R6");
        }

        private static void SoftShadows(Light l, float strength = 0.85f)
        {
            l.shadows = LightShadows.Soft;
            l.shadowStrength = strength;
            l.shadowBias = 0.04f; l.shadowNormalBias = 0.3f; l.shadowNearPlane = 0.1f;
            var data = l.GetComponent<UniversalAdditionalLightData>(); if (data == null) data = l.gameObject.AddComponent<UniversalAdditionalLightData>();
            // the public setter throws outside Play mode, so write the serialized field instead
            var so = new SerializedObject(data);
            var tier = so.FindProperty("m_AdditionalLightsShadowResolutionTier");
            if (tier != null) { tier.intValue = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium; so.ApplyModifiedPropertiesWithoutUndo(); }
        }

        private static void Incandescent(Light l, float kelvin)
        {
            // keep the tint the earlier passes chose, add a physically based colour temperature on top
            if (!l.useColorTemperature) l.color = Color.Lerp(l.color, Color.white, 0.55f);   // only the first time (re-runs keep it)
            l.useColorTemperature = true;
            l.colorTemperature = kelvin;
        }

        public static void AddToOpenScene(bool bake = true)
        {
            EnsureDir();
            var old = GameObject.Find(RootName);
            if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject(RootName).transform;

            // rooms from the interior floors
            var floors = new List<(string room, Bounds b)>();
            foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
                if (r.name.StartsWith("TSF_Int_Floor_")) floors.Add((r.name.Substring("TSF_Int_Floor_".Length), r.bounds));

            GraphicsSettings.lightsUseColorTemperature = true;   // otherwise Light.colorTemperature is ignored
            // 1) lights: soft shadows, incandescent temperature, bulbs for rooms without one
            int shadowed = 0, tuned = 0;
            foreach (string n in ShadowLights) { var g = GameObject.Find(n); var l = g != null ? g.GetComponent<Light>() : null; if (l != null) { SoftShadows(l); shadowed++; } }
            // desk lamp: the bulb sits close to the desk top, so tone it down to keep the papers readable (U6a value was 2.4)
            { var dg = GameObject.Find("TSF_Light_RoomB_DeskLamp"); var dl = dg != null ? dg.GetComponent<Light>() : null; if (dl != null) { dl.intensity = TSF_A3_TapesBuilder.DeskLampIntensity; dl.range = TSF_A3_TapesBuilder.DeskLampRange; } }
            foreach (string n in Lamps) { var g = GameObject.Find(n); var l = g != null ? g.GetComponent<Light>() : null; if (l != null) { Incandescent(l, n.Contains("Spill") ? 3000f : 2700f); tuned++; } }

            var newLights = new List<Light>();
            foreach (var (room, b) in floors)
            {
                if (room != "C" && room != "E") continue;
                bool has = false;
                foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
                    if (l.type != LightType.Directional && b.Contains(new Vector3(l.transform.position.x, b.center.y, l.transform.position.z)) && l.name.StartsWith("TSF_Light_Room")) { has = true; break; }
                if (has) continue;
                var go = new GameObject("TSF_Light_Room" + room + "_Bulb");
                go.transform.SetParent(root, false);
                go.transform.position = new Vector3(b.center.x, b.max.y + 2.45f, b.center.z);
                var l2 = go.AddComponent<Light>();
                l2.type = LightType.Point; l2.range = 5.2f; l2.intensity = room == "E" ? 1.1f : 1.3f;
                l2.color = new Color(1f, 0.86f, 0.7f);
                Incandescent(l2, 2600f);
                SoftShadows(l2);
                newLights.Add(l2); shadowed++;
            }
            // wire the new bulbs into the power grid (dark until the breakers are set)
            var grid = Object.FindAnyObjectByType<TSF_PowerGrid>();
            if (grid != null && newLights.Count > 0)
            {
                var so = new SerializedObject(grid);
                var arr = so.FindProperty("poweredLights");
                foreach (var l in newLights)
                {
                    bool already = false;
                    for (int i = 0; i < arr.arraySize; i++) if (arr.GetArrayElementAtIndex(i).objectReferenceValue == l) already = true;
                    if (already) continue;
                    arr.InsertArrayElementAtIndex(arr.arraySize);
                    arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = l;
                }
                // drop references to bulbs from an earlier run (destroyed with the old root)
                for (int i = arr.arraySize - 1; i >= 0; i--) if (arr.GetArrayElementAtIndex(i).objectReferenceValue == null) arr.DeleteArrayElementAtIndex(i);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // 2) reflection probes
            var probes = new List<ReflectionProbe>();
            foreach (var (room, b) in floors)
            {
                var go = new GameObject("TSF_Probe_Room" + room);
                go.transform.SetParent(root, false);
                float h = 3.0f;
                go.transform.position = new Vector3(b.center.x, b.max.y + 1.5f, b.center.z);
                var p = go.AddComponent<ReflectionProbe>();
                p.mode = ReflectionProbeMode.Baked;
                p.boxProjection = true;
                p.size = new Vector3(b.size.x + 0.1f, h, b.size.z + 0.1f);
                p.center = Vector3.zero;
                p.resolution = 128;
                p.importance = 2;
                p.blendDistance = 0.4f;
                p.hdr = true;
                p.intensity = 1f;
                probes.Add(p);
            }
            GameObject station = GameObject.Find("TSF_Station_Exterior");
            {
                var go = new GameObject("TSF_Probe_Clearing");
                go.transform.SetParent(root, false);
                Vector3 c = station != null ? station.transform.position : Vector3.zero;
                go.transform.position = c + new Vector3(0f, 2.2f, 0f);
                var p = go.AddComponent<ReflectionProbe>();
                p.mode = ReflectionProbeMode.Baked;
                p.boxProjection = false;
                p.size = new Vector3(90f, 30f, 90f);
                p.resolution = 128; p.importance = 1; p.blendDistance = 2f; p.hdr = true;
                probes.Add(p);
            }

            // 3) glass reflects its surroundings now that there are probes
            foreach (string m in new[] { "TSF_Real_Glass", "TSF_Real_Glass_Lit", "TSF_Real_Glass_Broken" })
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Real/Surfaces/Materials/" + m + ".mat");
                if (mat == null) continue;
                mat.SetFloat("_EnvironmentReflections", 1f); mat.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                EditorUtility.SetDirty(mat);
            }

            // 4) bake the probes with the powered lights off (the state the player first sees)
            int baked = 0;
            if (bake)
            {
                var off = new List<Light>();
                if (grid != null)
                {
                    var arr = new SerializedObject(grid).FindProperty("poweredLights");
                    for (int i = 0; i < arr.arraySize; i++)
                        if (arr.GetArrayElementAtIndex(i).objectReferenceValue is Light l && l.enabled) { l.enabled = false; off.Add(l); }
                }
                try
                {
                    foreach (var p in probes)
                    {
                        string path = Dir + "/" + p.name + ".exr";
                        if (Lightmapping.BakeReflectionProbe(p, path)) baked++;
                    }
                }
                finally { foreach (var l in off) l.enabled = true; }
                AssetDatabase.Refresh();
                foreach (var p in probes)
                {
                    var tex = AssetDatabase.LoadAssetAtPath<Texture>(Dir + "/" + p.name + ".exr");
                    if (tex != null) p.bakedTexture = tex;
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[TSF R6] Realistic lighting: " + probes.Count + " reflection probes (" + baked + " baked, powered lights off), "
                      + shadowed + " lamps with soft shadows, " + tuned + " lamps at incandescent colour temperature, "
                      + newLights.Count + " new room bulbs wired to the power grid.");
        }

        [MenuItem("TSF/R6/Build Realistic Lighting In Open Scene")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF R6] Stop Play mode first."); return; }
            AddToOpenScene(true);
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
