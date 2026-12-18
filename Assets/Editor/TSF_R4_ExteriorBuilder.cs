using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace TSF.Editor
{
    /// <summary>
    /// R4 — realistic station exterior. The cabin, porch, fences, shed, signs, lamps, generator, tower and truck keep their
    /// geometry (doors, colliders, triggers and routes unchanged) but their flat-colour materials become scanned Poly Haven
    /// surfaces: weathered plank siding, dark planks, slate roof, concrete, worn steel, rust and yellow-painted metal.
    /// Each part gets a copy of its mesh with box-projected, world-scale UVs (one texture repeat per real-world texture
    /// size) and tangents for the normal maps. The original 16 materials are never edited (U1e checks them).
    /// </summary>
    public static class TSF_R4_ExteriorBuilder
    {
        private const string Dir = "Assets/Art/Real/Surfaces/";
        private static readonly string[] Roots = { "TSF_Station_Exterior", "TSF_Door_Main_Pivot", "TSF_Env_Station", "TSF_Env_Props", "TSF_Infrastructure", "TSF_Tower", "TSF_Env_Truck" };
        private static readonly string[] CabinRoots = { "TSF_Station_Exterior", "TSF_Door_Main_Pivot", "TSF_Env_Station" };

        [System.Serializable] private class SurfaceInfo { public float size = 2f; }
        private static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();
        private static readonly Dictionary<string, float> Sizes = new Dictionary<string, float>();

        // ------------------------------------------------------------------ materials

        private static Texture2D Tex(string path, bool srgb, bool normal)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) { AssetDatabase.ImportAsset(path); ti = AssetImporter.GetAtPath(path) as TextureImporter; }
            if (ti == null) return null;
            bool ch = false;
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != type) { ti.textureType = type; ch = true; }
            if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; ch = true; }
            if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; ch = true; }
            if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; ch = true; }
            if (ti.anisoLevel != 4) { ti.anisoLevel = 4; ch = true; }
            if (ch) ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static float SizeOf(string json, string name)
        {
            int i = json.IndexOf("\"" + name + "\"");
            if (i < 0) return 2f;
            int s = json.IndexOf("\"size\"", i);
            if (s < 0) return 2f;
            int c = json.IndexOf(':', s) + 1, e = c;
            while (e < json.Length && "0123456789.-eE ".IndexOf(json[e]) >= 0) e++;
            return float.TryParse(json.Substring(c, e - c).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : 2f;
        }

        private static void BuildMaterials()
        {
            Mats.Clear(); Sizes.Clear();
            string json = File.ReadAllText(Directory.GetCurrentDirectory() + "/" + Dir + "surfaces.json");
            if (!AssetDatabase.IsValidFolder(Dir + "Materials")) AssetDatabase.CreateFolder(Dir.TrimEnd('/'), "Materials");
            if (!AssetDatabase.IsValidFolder(Dir + "Meshes")) AssetDatabase.CreateFolder(Dir.TrimEnd('/'), "Meshes");
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            foreach (string s in new[] { "Siding", "WoodDark", "RoofSlate", "Concrete", "Steel", "Rust", "YellowPaint", "Floor", "Plaster", "Ceiling", "BluePaint" })
            {
                if (!File.Exists(Directory.GetCurrentDirectory() + "/" + Dir + s + "_Base.png")) continue;
                string mp = Dir + "Materials/TSF_Surf_" + s + ".mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                if (m == null) { m = new Material(lit); AssetDatabase.CreateAsset(m, mp); }
                m.shader = lit;
                m.SetTexture("_BaseMap", Tex(Dir + s + "_Base.png", true, false));
                m.SetColor("_BaseColor", Color.white);
                var n = Tex(Dir + s + "_Normal.png", false, true);
                if (n != null) { m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
                m.SetTexture("_MetallicGlossMap", Tex(Dir + s + "_Mask.png", false, false));
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_Metallic", 1f); m.SetFloat("_Smoothness", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
                Mats[s] = m; Sizes[s] = SizeOf(json, s);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>Which surface replaces a flat-colour material on this object (null = keep).</summary>
        private static string SurfaceFor(string mat, string root, string obj)
        {
            if (string.IsNullOrEmpty(mat)) return null;
            if (mat.StartsWith("TSF_Surf_")) return mat.Substring(9);
            int sp = mat.IndexOf(' '); if (sp > 0) mat = mat.Substring(0, sp);   // "(Instance)" suffixes
            bool cabin = System.Array.IndexOf(CabinRoots, root) >= 0;
            switch (mat)
            {
                case "TSF_Mat_Wood_Weathered": return "Siding";
                case "TSF_Mat_Wood_Dark": return "WoodDark";
                case "TSF_Mat_Concrete_Grey": return "Concrete";
                case "TSF_Mat_Metal_DarkSteel": return "Steel";
                case "TSF_Mat_Metal_Rusted": return "Rust";
                case "TSF_Mat_Blue_Grey": return cabin ? "RoofSlate" : "Steel";
                case "TSF_Mat_Warm_Light": return obj.Contains("Generator") ? "YellowPaint" : null;
                default: return null;   // glass, lamps, warning lights, paper...
            }
        }

        // ------------------------------------------------------------------ meshes

        /// <summary>Unwelded copy of the mesh with world-scale box-projected UVs for the mapped submeshes.</summary>
        private static Mesh Retexture(Mesh src, Transform t, string[] surfaces, string assetName)
        {
            Matrix4x4 l2w = t.localToWorldMatrix;
            Matrix4x4 n2w = l2w.inverse.transpose;
            Vector3[] v = src.vertices; Vector3[] nm = src.normals; Vector2[] uv = src.uv;
            bool hasN = nm != null && nm.Length == v.Length, hasUV = uv != null && uv.Length == v.Length;
            var ov = new List<Vector3>(); var on = new List<Vector3>(); var ouv = new List<Vector2>();
            var subs = new List<int[]>();
            for (int s = 0; s < src.subMeshCount; s++)
            {
                int[] tri = src.GetTriangles(s);
                var nt = new int[tri.Length];
                string surf = s < surfaces.Length ? surfaces[s] : null;
                float size = surf != null && Sizes.TryGetValue(surf, out float sz) ? Mathf.Max(0.1f, sz) : 1f;
                for (int i = 0; i < tri.Length; i += 3)
                {
                    Vector3 a = v[tri[i]], b = v[tri[i + 1]], c = v[tri[i + 2]];
                    Vector3 wa = l2w.MultiplyPoint3x4(a), wb = l2w.MultiplyPoint3x4(b), wc = l2w.MultiplyPoint3x4(c);
                    Vector3 fn = Vector3.Cross(wb - wa, wc - wa);
                    float ax = Mathf.Abs(fn.x), ay = Mathf.Abs(fn.y), az = Mathf.Abs(fn.z);
                    for (int k = 0; k < 3; k++)
                    {
                        int idx = tri[i + k];
                        Vector3 w = k == 0 ? wa : k == 1 ? wb : wc;
                        Vector2 u;
                        if (surf == null) u = hasUV ? uv[idx] : Vector2.zero;
                        else if (ay >= ax && ay >= az) u = new Vector2(w.x, w.z) / size;                 // floors, decks, flat roofs
                        else if (ax >= az) u = new Vector2(fn.x > 0 ? -w.z : w.z, w.y) / size;         // walls facing ±X
                        else u = new Vector2(fn.z > 0 ? w.x : -w.x, w.y) / size;                       // walls facing ±Z
                        nt[i + k] = ov.Count;
                        ov.Add(v[idx]);
                        on.Add(hasN ? nm[idx] : Vector3.up);
                        ouv.Add(u);
                    }
                }
                subs.Add(nt);
            }
            string path = Dir + "Meshes/" + assetName + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh();
            mesh.Clear();
            mesh.name = assetName;
            mesh.indexFormat = ov.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(ov); mesh.SetNormals(on); mesh.SetUVs(0, ouv);
            mesh.subMeshCount = subs.Count;
            for (int s = 0; s < subs.Count; s++) mesh.SetTriangles(subs[s], s, false);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            if (isNew) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
            return mesh;
        }


        // ------------------------------------------------------------------ detailed props (truck, generator, drums)

        private const string PropsModel = "Assets/Art/Real/station_props/station_props.fbx";

        /// <summary>A plain copy of one part of the props model (mesh + materials, no prefab link).</summary>
        private static GameObject Part(GameObject model, string child, string name, Transform parent)
        {
            Transform src = null;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) if (t.name == child) { src = t; break; }
            if (src == null || src.GetComponent<MeshFilter>() == null) { Debug.LogWarning("[TSF R4] " + child + " missing in " + PropsModel); return null; }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var vis = new GameObject(child);
            vis.transform.SetParent(go.transform, false);
            Matrix4x4 m = src.localToWorldMatrix;
            vis.transform.localPosition = (Vector3)m.GetColumn(3) - src.position;
            vis.transform.localRotation = m.rotation;
            vis.transform.localScale = m.lossyScale;
            vis.AddComponent<MeshFilter>().sharedMesh = src.GetComponent<MeshFilter>().sharedMesh;
            var r = vis.AddComponent<MeshRenderer>();
            r.sharedMaterials = src.GetComponent<MeshRenderer>().sharedMaterials;
            r.lightProbeUsage = LightProbeUsage.BlendProbes;
            GameObjectUtility.SetStaticEditorFlags(vis, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
            return go;
        }

        private static void HideRenderers(GameObject go)
        {
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
                if (!r.name.StartsWith("TSF_Real_")) r.enabled = false;
        }

        private static Bounds MeshBounds(MeshRenderer r)
        {
            var mf = r.GetComponent<MeshFilter>();
            Bounds lb = mf.sharedMesh.bounds; Matrix4x4 m = r.transform.localToWorldMatrix;
            var wb = new Bounds(m.MultiplyPoint3x4(lb.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                wb.Encapsulate(m.MultiplyPoint3x4(lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return wb;
        }

        public static void AddDetailedProps()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(PropsModel);
            if (model == null) { Debug.LogWarning("[TSF R4] " + PropsModel + " not imported yet (TSF > Real > Reimport All Real Assets)."); return; }
            int n = 0;

            // the player's pickup: same spot and heading as the old truck (its colliders and escape zone stay)
            GameObject truck = GameObject.Find("TSF_Env_Truck");
            if (truck != null)
            {
                var old = truck.transform.Find("TSF_Real_Pickup"); if (old != null) Object.DestroyImmediate(old.gameObject);
                HideRenderers(truck);
                var p = Part(model, "Pickup", "TSF_Real_Pickup", truck.transform);
                if (p != null) { p.transform.localPosition = Vector3.zero; p.transform.localRotation = Quaternion.identity; n++; }
            }

            // the generator: centred on the old one, same heading, on the ground
            GameObject props = GameObject.Find("TSF_Env_Props");
            Transform genOld = props != null ? props.transform.Find("TSF_Env_Generator") : null;
            if (genOld == null) { var g = GameObject.Find("TSF_Env_Generator"); if (g != null) genOld = g.transform; }
            if (genOld != null && genOld.GetComponent<MeshRenderer>() != null)
            {
                var prev = GameObject.Find("TSF_Real_Generator"); if (prev != null) Object.DestroyImmediate(prev);
                Bounds b = MeshBounds(genOld.GetComponent<MeshRenderer>());
                genOld.GetComponent<MeshRenderer>().enabled = false;
                var g = Part(model, "Generator", "TSF_Real_Generator", genOld.parent);
                if (g != null)
                {
                    g.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);
                    float yaw = genOld.parent != null ? genOld.parent.eulerAngles.y : 0f;   // the props root's heading
                    g.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    var bc = g.AddComponent<BoxCollider>();
                    bc.center = new Vector3(0f, 0.95f, 0f); bc.size = new Vector3(1.3f, 1.9f, 2.35f);
                    n++;

                    // two oil drums beside it (dressing; the fuel can for the generator comes with the story pass)
                    var drums = GameObject.Find("TSF_Real_Drums"); if (drums != null) Object.DestroyImmediate(drums);
                    var dr = new GameObject("TSF_Real_Drums").transform;
                    dr.SetParent(genOld.parent, false);
                    Vector3[] offs = { new Vector3(1.25f, 0f, -0.55f), new Vector3(1.3f, 0f, 0.25f) };
                    for (int i = 0; i < offs.Length; i++)
                    {
                        Vector3 w = g.transform.TransformPoint(offs[i]);
                        var t = GameObject.Find("TSF_Terrain_Real");
                        if (t != null) w.y = t.GetComponent<Terrain>().SampleHeight(w) + t.transform.position.y;
                        var d = Part(model, "Barrel", "TSF_Real_Drum_" + i, dr);
                        if (d == null) continue;
                        d.transform.position = w;
                        d.transform.rotation = g.transform.rotation * Quaternion.Euler(0f, 40f + 75f * i, 0f);
                        var cap = d.AddComponent<CapsuleCollider>();
                        cap.radius = 0.31f; cap.height = 0.93f; cap.center = new Vector3(0f, 0.465f, 0f);
                        n++;
                    }
                }
            }
            Debug.Log("[TSF R4] Detailed props placed: " + n + " (pickup, generator, oil drums). " +
                      "Pickup \"Muteki Taiga Pickup Rusty\" by Scigh-on, generator by lifmon (CC BY 4.0); drum Poly Haven CC0.");
        }


        // ------------------------------------------------------------------ rebuilt station exterior (same footprint)

        public const string RealStationModel = "Assets/Art/Models/Environment/TSF_Real_Station.fbx";
        public const string RealStationRoot = "TSF_Real_Station";
        private static readonly string[] OldVisuals =
        {
            "TSF_Station_Porch", "TSF_Station_Stairs", "TSF_Station_DoorFrame_Main", "TSF_Station_Door_Main",
            "TSF_Station_Window_A", "TSF_Station_Window_Front_R", "TSF_Station_Window_Rear", "TSF_Station_Window_East_1",
            "TSF_Station_Window_East_2", "TSF_Station_Window_Broken",
        };
        // wall-mounted props pushed out onto the new siding (Blender-space outward direction of their wall)
        private static readonly (string name, Vector3 blenderOut)[] WallProps =
        {
            ("TSF_Prop_Sign_Warning_Restricted", new Vector3(0, -1, 0)), ("TSF_Prop_ExteriorLamp_Porch", new Vector3(0, -1, 0)),
            ("TSF_Prop_Sign_Warning_Voltage", new Vector3(-1, 0, 0)), ("TSF_Prop_ExteriorCable_Wall", new Vector3(-1, 0, 0)),
            ("TSF_Prop_JunctionBox_A", new Vector3(-1, 0, 0)), ("TSF_Prop_JunctionBox_B", new Vector3(-1, 0, 0)),
            ("TSF_Prop_ExteriorLamp_West", new Vector3(-1, 0, 0)), ("TSF_Prop_ExteriorLamp_East", new Vector3(1, 0, 0)),
        };

        private static Material GlassMat(string name, Color baseCol, float smooth, Color emission, bool twoSided)
        {
            string path = Dir + "Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", baseCol);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Cull", twoSided ? 0f : 2f);
            // see-through glass (premultiplied: keeps the moonlight glint), no sky-cubemap reflections
            // (until the rooms have reflection probes the sky would show as a bright blocky mirror from inside)
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 1f);
            m.SetFloat("_SrcBlend", (float)BlendMode.One); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetFloat("_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            m.SetFloat("_SpecularHighlights", 1f); m.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
            m.SetShaderPassEnabled("DepthOnly", false); m.SetShaderPassEnabled("ShadowCaster", false);
            if (emission.maxColorComponent > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); }
            EditorUtility.SetDirty(m);
            return m;
        }

        public static void AddRealStation()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(RealStationModel);
            if (model == null) { Debug.LogWarning("[TSF R4] " + RealStationModel + " not imported yet."); return; }
            GameObject station = GameObject.Find("TSF_Station_Exterior");
            if (station == null) { Debug.LogError("[TSF R4] TSF_Station_Exterior not found."); return; }

            var old = GameObject.Find(RealStationRoot); if (old != null) Object.DestroyImmediate(old);
            var oldDoor = GameObject.Find("TSF_RS_Door"); if (oldDoor != null) Object.DestroyImmediate(oldDoor);

            Material glassOff = GlassMat("TSF_Real_Glass", new Color(0.05f, 0.06f, 0.07f, 0.22f), 0.92f, Color.black, true);
            Material glassOn = GlassMat("TSF_Real_Glass_Lit", new Color(0.3f, 0.2f, 0.1f, 0.3f), 0.9f, new Color(0.55f, 0.36f, 0.15f), true);
            Material glassBroken = GlassMat("TSF_Real_Glass_Broken", new Color(0.04f, 0.045f, 0.05f, 0.45f), 0.8f, Color.black, true);
            var red = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/TSF_Mat_Warning_Red_Emissive.mat");

            var root = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            root.name = RealStationRoot;
            root.transform.SetParent(station.transform.parent, false);
            root.transform.localPosition = station.transform.localPosition;
            root.transform.localRotation = station.transform.localRotation;
            root.transform.localScale = station.transform.localScale;

            var glass = new List<Renderer>();
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string n = mats[i] != null ? mats[i].name : "";
                    int sp = n.IndexOf(' '); if (sp > 0) n = n.Substring(0, sp);
                    if (n.StartsWith("TSF_Surf_") && Mats.TryGetValue(n.Substring(9), out Material sm)) mats[i] = sm;
                    else if (n == "TSF_Real_Glass_Broken") mats[i] = glassBroken;
                    else if (n == "TSF_Real_Glass") mats[i] = glassOff;
                    else if (n.StartsWith("TSF_Mat_Warning_Red") && red != null) mats[i] = red;
                }
                r.sharedMaterials = mats;
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
                bool isGlass = r.name.StartsWith("TSF_Station_Window_") && r.name.Contains("_Glass");
                if (isGlass) { r.shadowCastingMode = ShadowCastingMode.Off; if (!r.name.Contains("Broken")) glass.Add(r); }
                if (r.name != "TSF_RS_Door")
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
                                                                        StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.ContributeGI);
            }

            // the door leaf swings with the existing pivot (its trigger, collider and lock stay on the old leaf)
            Transform door = root.transform.Find("TSF_RS_Door");
            GameObject pivot = GameObject.Find("TSF_Door_Main_Pivot");
            if (door != null && pivot != null) door.SetParent(pivot.transform, true);

            // hide what the rebuilt exterior replaces: the U7c cabin restyle and the old porch, stairs, door and windows.
            // The old walls stay (their inside faces are the rooms' walls); the new siding sits outside them.
            int hidden = 0;
            GameObject cabin = GameObject.Find(TSF_U7c_StationBuilder.RootName);
            if (cabin != null) foreach (Renderer r in cabin.GetComponentsInChildren<Renderer>(true)) { r.enabled = false; hidden++; }
            foreach (string n in OldVisuals)
            {
                GameObject g = GameObject.Find(n);
                if (g == null) continue;
                foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
                    if (!r.transform.IsChildOf(root.transform) && r.name != "TSF_RS_Door") { r.enabled = false; hidden++; }
            }

            // wall props: out onto the new siding (12 cm), using the station's own axes (Blender x,y,z -> Unity -x,z,-y)
            int moved = 0;
            foreach (var (name, bout) in WallProps)
            {
                GameObject g = GameObject.Find(name);
                if (g == null || g.transform.Find("TSF_R4_OnSiding") != null) continue;   // only once
                Vector3 local = new Vector3(-bout.x, bout.z, -bout.y);
                g.transform.position += station.transform.TransformDirection(local).normalized * 0.13f;
                new GameObject("TSF_R4_OnSiding").transform.SetParent(g.transform, false);
                moved++;
            }

            // window glow follows the power on the new glass
            int wired = 0;
            var grid = Object.FindAnyObjectByType<TSF.Gameplay.TSF_PowerGrid>();
            if (grid != null && glass.Count > 0)
            {
                var glow = grid.GetComponent<TSF.Gameplay.TSF_WindowGlow>();
                if (glow == null) glow = grid.gameObject.AddComponent<TSF.Gameplay.TSF_WindowGlow>();
                glow.Configure(grid, glass.ToArray(), glassOff, glassOn);
                EditorUtility.SetDirty(glow);
                wired = glass.Count;
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[TSF R4] Rebuilt station exterior: lap siding, framed windows, panel door, porch, slate roof, gutters; "
                      + hidden + " old renderers hidden, " + moved + " wall props moved onto the siding, " + wired + " window panes follow the power.");
        }

        // ------------------------------------------------------------------ scene

        /// <summary>Stable name from the path under the root (sibling indices keep duplicates apart).</summary>
        private static string HierarchyKey(Transform t, Transform root)
        {
            var sb = new System.Text.StringBuilder();
            while (t != null && t != root)
            {
                sb.Insert(0, "_" + t.GetSiblingIndex() + t.name);
                t = t.parent;
            }
            string k = sb.ToString();
            foreach (char c in Path.GetInvalidFileNameChars()) k = k.Replace(c, '_');
            k = k.Replace(' ', '_');
            return k.Length > 120 ? k.Substring(k.Length - 120) : k;
        }

        private static int Resurface(string[] roots, System.Func<string, string, string, string> map, out int slots)
        {
            int parts = 0; slots = 0;
            foreach (string rootName in roots)
            {
                GameObject root = GameObject.Find(rootName);
                if (root == null) { Debug.Log("[TSF R4/R5] " + rootName + " not in the scene, skipped."); continue; }
                foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    if (r.name.StartsWith("TSF_RS_") || r.name.StartsWith("TSF_Real_")) continue;   // rebuilt parts keep their own UVs
                    Material[] mats = r.sharedMaterials;
                    var surf = new string[mats.Length];
                    bool any = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        surf[i] = map(mats[i] != null ? mats[i].name : null, rootName, r.gameObject.name);
                        if (surf[i] != null && Mats.ContainsKey(surf[i])) any = true; else surf[i] = null;
                    }
                    if (!any) continue;
                    string asset = rootName + "__" + HierarchyKey(r.transform, root.transform);
                    mf.sharedMesh = Retexture(mf.sharedMesh, r.transform, surf, asset);
                    for (int i = 0; i < mats.Length; i++)
                        if (surf[i] != null) { mats[i] = Mats[surf[i]]; slots++; }
                    r.sharedMaterials = mats;
                    parts++;
                }
            }
            AssetDatabase.SaveAssets();
            return parts;
        }

        public static void AddToOpenScene()
        {
            BuildMaterials();
            int parts = Resurface(Roots, SurfaceFor, out int slots);
            AddDetailedProps();
            AddRealStation();
            Debug.Log("[TSF R4] Realistic exterior: " + parts + " parts re-surfaced (" + slots + " material slots) with Poly Haven siding, planks, slate, concrete, steel and rust.");
        }

        // ------------------------------------------------------------------ R5a: interior surfaces

        private static readonly string[] InteriorRoots =
        {
            "TSF_Int_Shell", "TSF_Int_Doors", "TSF_Door_Pivots", "TSF_Int_WindowTrim", "TSF_RoomB_Props", "TSF_RoomD_Props",
            "TSF_Rooms_ACE_Props", "TSF_Rooms_BD_Props",
        };

        private static string InteriorSurfaceFor(string mat, string root, string obj)
        {
            if (string.IsNullOrEmpty(mat)) return null;
            if (mat.StartsWith("TSF_Surf_")) return mat.Substring(9);
            int sp = mat.IndexOf(' '); if (sp > 0) mat = mat.Substring(0, sp);
            if (obj.StartsWith("TSF_Int_Floor")) return mat == "TSF_Mat_Wood_Weathered" ? "Floor" : null;
            if (obj.StartsWith("TSF_Int_Ceiling")) return "Ceiling";
            if (obj.StartsWith("TSF_Int_Wall")) return "Plaster";
            switch (mat)
            {
                case "TSF_Mat_Wood_Weathered":
                case "TSF_Mat_Wood_Dark": return "WoodDark";
                case "TSF_Mat_Blue_Grey": return "BluePaint";
                case "TSF_Mat_Metal_DarkSteel": return "Steel";
                case "TSF_Mat_Metal_Rusted": return "Rust";
                case "TSF_Mat_Concrete_Grey": return "Concrete";
                default: return null;   // paper, glass, lamps, warning colours, soil stay as they are
            }
        }

        public static void ResurfaceInterior()
        {
            BuildMaterials();
            int parts = Resurface(InteriorRoots, InteriorSurfaceFor, out int slots);
            Debug.Log("[TSF R5] Realistic interior surfaces: " + parts + " parts (" + slots + " slots): wooden floors, plaster partitions, "
                      + "board ceilings, plank doors, painted-steel cabinets and racks, worn steel, rust.");
        }

        [MenuItem("TSF/R5/Build Realistic Interior Surfaces In Open Scene")]
        public static void ApplyInteriorToOpenScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF R5] Stop Play mode first."); return; }
            ResurfaceInterior();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        [MenuItem("TSF/R4/Build Realistic Exterior In Open Scene")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF R4] Stop Play mode first."); return; }
            AddToOpenScene();
            if (GameObject.Find("TSF_NavMeshSurface") != null) TSF_U5a_ListenerBuilder.BakeNavMesh();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
