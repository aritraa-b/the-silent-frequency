using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace TSF.Editor
{
    /// <summary>
    /// R5b — realistic furniture and equipment. Each low-poly prop keeps its GameObject, colliders, triggers, hiding spots
    /// and prompts; only its renderers are switched off and a scanned model is fitted to the same footprint, turned to face
    /// into its room. The breaker panel, fuse box (door on the lid hinge), seated fuse and spare fuse are detailed
    /// models made for this station (TSF_Real_Electrical.fbx). Runs at the very end of the scene build (after the stealth
    /// hiding spots and the fuse-box lid have measured the old props).
    /// </summary>
    public static class TSF_R5_FurnitureBuilder
    {
        private const string Furniture = "Assets/Art/Real/interior_furniture/interior_furniture.fbx";
        private const string Gear = "Assets/Art/Real/radio_gear/radio_gear.fbx";
        private const string Electrical = "Assets/Art/Models/Rooms/TSF_Real_Electrical.fbx";
        private const string Cabinets = "Assets/Art/Models/Rooms/TSF_Real_Cabinets.fbx";
        private static readonly string[] OldCabinets = { "TSF_Prop_FilingCabinet", "ACE_C_Cabinet_1", "ACE_C_Cabinet_2", "ACE_E_Cabinet_1", "ACE_E_Cabinet_2" };
        private const string Surf = "Assets/Art/Real/Surfaces/Materials/";
        private const string RootName = "TSF_Real_Furniture";

        private enum Fit { Box, Height, Max, Top }

        // old object -> (model, part, fit)
        private static readonly (string old, string model, string part, Fit fit)[] Swaps =
        {
            ("TSF_Prop_OperatorDesk", Furniture, "Furn_Desk", Fit.Box), ("ACE_C_Desk", Furniture, "Furn_Desk", Fit.Box),
            ("TSF_Prop_OperatorChair", Furniture, "Furn_Chair", Fit.Height), ("ACE_C_Chair", Furniture, "Furn_Chair", Fit.Height),
            ("TSF_Prop_MetalShelf_A", Furniture, "Furn_Rack", Fit.Box), ("TSF_Prop_MetalShelf_B", Furniture, "Furn_Rack", Fit.Box),
            ("ACE_E_Shelf_C1", Furniture, "Furn_Rack", Fit.Box), ("ACE_E_Shelf_C2", Furniture, "Furn_Rack", Fit.Box), ("ACE_E_Shelf_C3", Furniture, "Furn_Rack", Fit.Box),
            ("ACE_E_Shelf_W1", Furniture, "Furn_Rack", Fit.Box), ("ACE_E_Shelf_W2", Furniture, "Furn_Rack", Fit.Box), ("ACE_E_Shelf_W3", Furniture, "Furn_Rack", Fit.Box),
            ("ACE_C_Bookshelf", Furniture, "Furn_Bookshelf", Fit.Box), ("TSF_Prop_LowShelf", Furniture, "Furn_Sideboard", Fit.Box),
            ("TSF_Prop_Workbench", Furniture, "Furn_Sideboard", Fit.Box),
            ("TSF_Prop_Crate_1", Furniture, "Furn_Crate", Fit.Box), ("TSF_Prop_Crate_2", Furniture, "Furn_Crate", Fit.Box),
            ("TSF_Prop_Crate_3", Furniture, "Furn_Crate", Fit.Box), ("TSF_Prop_Crate_4", Furniture, "Furn_Crate", Fit.Box),
            ("ACE_E_Crates", Furniture, "Furn_Crate", Fit.Box),
            ("TSF_Prop_DeskLamp", Furniture, "Furn_DeskLamp", Fit.Height), ("TSF_Prop_FireExtinguisher", Furniture, "Furn_Extinguisher", Fit.Height),
            ("TSF_Prop_HangingLamp", Furniture, "Furn_HangLamp", Fit.Top),
            ("TSF_Prop_ReceiverRack_A", Gear, "Gear_RackSeismo", Fit.Height), ("TSF_Prop_ReceiverRack_B", Gear, "Gear_RackFax", Fit.Height),
            ("TSF_Prop_ReelToReel", Gear, "Gear_Radio", Fit.Max),
        };
        private static readonly string[] Fallen = { "TSF_Prop_Chair_Overturned", "ACE_A_Chair_Fallen" };
        private static readonly string[] BoxPiles = { "ACE_A_Boxes", "ACE_B_Boxes", "ACE_D_Boxes", "ACE_E_FallenBoxes" };

        private static readonly List<Bounds> Floors = new List<Bounds>();

        // ------------------------------------------------------------------ helpers

        private static Transform FindPart(GameObject model, string child)
        {
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) if (t.name == child) return t;
            return null;
        }

        /// <summary>A root with a plain copy of one model part (mesh + materials) under it; returns the root and the part's local bounds.</summary>
        private static GameObject Spawn(string modelPath, string part, Transform parent, out Bounds local)
        {
            local = new Bounds();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null) { Debug.LogWarning("[TSF R5] " + modelPath + " not imported yet (TSF > Real > Reimport All Real Assets)."); return null; }
            Transform src = FindPart(model, part);
            if (src == null || src.GetComponent<MeshFilter>() == null) { Debug.LogWarning("[TSF R5] " + part + " missing in " + modelPath); return null; }
            var go = new GameObject("TSF_Real_" + part);
            go.transform.SetParent(parent, false);
            var vis = new GameObject(part);
            vis.transform.SetParent(go.transform, false);
            Matrix4x4 m = src.localToWorldMatrix;
            vis.transform.localPosition = (Vector3)m.GetColumn(3) - src.position;
            vis.transform.localRotation = m.rotation;
            vis.transform.localScale = m.lossyScale;
            Mesh mesh = src.GetComponent<MeshFilter>().sharedMesh;
            vis.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = vis.AddComponent<MeshRenderer>();
            r.sharedMaterials = src.GetComponent<MeshRenderer>().sharedMaterials;
            r.lightProbeUsage = LightProbeUsage.BlendProbes;
            GameObjectUtility.SetStaticEditorFlags(vis, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.ContributeGI);
            // bounds of the part in the root's space
            Bounds mb = mesh.bounds; Matrix4x4 vm = Matrix4x4.TRS(vis.transform.localPosition, vis.transform.localRotation, vis.transform.localScale);
            local = new Bounds(vm.MultiplyPoint3x4(mb.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                local.Encapsulate(vm.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
            return go;
        }

        /// <summary>World bounds of an old prop from its meshes (works on disabled renderers).</summary>
        private static bool OldBounds(GameObject g, out Bounds b)
        {
            b = new Bounds(); bool any = false;
            foreach (MeshFilter mf in g.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.name.StartsWith("TSF_Real_") || mf.transform.parent != null && mf.transform.parent.name.StartsWith("TSF_Real_")) continue;
                Bounds lb = mf.sharedMesh.bounds; Matrix4x4 m = mf.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 p = m.MultiplyPoint3x4(lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            return any;
        }

        private static void Hide(GameObject g)
        {
            foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
                if (!r.name.StartsWith("TSF_Real_") && !r.name.StartsWith("Real_") && (r.transform.parent == null || !r.transform.parent.name.StartsWith("TSF_Real_")))
                    r.enabled = false;
        }

        /// <summary>Yaw (0/90/180/270) that lines the model's width up with the old prop's long side and faces it into its room.</summary>
        private static float Yaw(Bounds old)
        {
            Vector3 c = old.center;
            Vector3 room = c;
            foreach (Bounds f in Floors)
                if (c.x >= f.min.x - 0.2f && c.x <= f.max.x + 0.2f && c.z >= f.min.z - 0.2f && c.z <= f.max.z + 0.2f) { room = f.center; break; }
            Vector3 to = room - c; to.y = 0f;
            bool alongX = old.size.x >= old.size.z;
            // the model's front is +Z; with its width along X it can face +Z (0) or -Z (180); along Z it faces +X (90) or -X (270)
            if (alongX) return to.z >= 0f ? 0f : 180f;
            return to.x >= 0f ? 90f : 270f;
        }

        private static GameObject Place(Bounds old, string model, string part, Fit fit, Transform parent, float yawOverride = float.NaN)
        {
            var go = Spawn(model, part, parent, out Bounds lb);
            if (go == null) return null;
            float yaw = float.IsNaN(yawOverride) ? Yaw(old) : yawOverride;
            bool swap = Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) < 1f || Mathf.Abs(Mathf.DeltaAngle(yaw, 270f)) < 1f;
            float ex = swap ? old.size.z : old.size.x, ez = swap ? old.size.x : old.size.z;   // old extents along the model's x / z
            Vector3 s;
            switch (fit)
            {
                case Fit.Box: s = new Vector3(ex / Mathf.Max(0.01f, lb.size.x), old.size.y / Mathf.Max(0.01f, lb.size.y), ez / Mathf.Max(0.01f, lb.size.z)); break;
                case Fit.Height: s = Vector3.one * (old.size.y / Mathf.Max(0.01f, lb.size.y)); break;
                case Fit.Top: s = Vector3.one * (Mathf.Max(ex, ez) / Mathf.Max(0.01f, Mathf.Max(lb.size.x, lb.size.z))); break;
                default: s = Vector3.one * Mathf.Min(ex / Mathf.Max(0.01f, lb.size.x), Mathf.Min(old.size.y / Mathf.Max(0.01f, lb.size.y), ez / Mathf.Max(0.01f, lb.size.z))); break;
            }
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = s;
            // bottom-centre of the model onto the old prop's bottom-centre (top for hanging lamps)
            Vector3 pivotLocal = new Vector3(lb.center.x, fit == Fit.Top ? lb.max.y : lb.min.y, lb.center.z);
            Vector3 target = new Vector3(old.center.x, fit == Fit.Top ? old.max.y : old.min.y, old.center.z);
            go.transform.position = target - go.transform.rotation * Vector3.Scale(pivotLocal, s);
            return go;
        }

        private static Material Simple(string name, Color c, float metal, float smooth, Color emission = default)
        {
            string path = Surf + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", smooth);
            if (emission.maxColorComponent > 0f) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ electrical (breaker panel, fuse box, fuses)

        private static int AddElectrical(Transform root)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Electrical);
            GameObject roomD = GameObject.Find("TSF_RoomD_Props");
            if (model == null || roomD == null) { Debug.LogWarning("[TSF R5] Electrical model or TSF_RoomD_Props missing."); return 0; }
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = "TSF_Real_Electrical";
            inst.transform.SetParent(roomD.transform.parent, false);
            inst.transform.localPosition = roomD.transform.localPosition;
            inst.transform.localRotation = roomD.transform.localRotation;
            inst.transform.localScale = roomD.transform.localScale;
            inst.transform.SetParent(root, true);

            var mats = new Dictionary<string, Material>
            {
                { "TSF_Real_Bakelite", Simple("TSF_Real_Bakelite", new Color(0.035f, 0.032f, 0.03f), 0f, 0.62f) },
                { "TSF_Real_Brass", Simple("TSF_Real_Brass", new Color(0.72f, 0.56f, 0.3f), 0.85f, 0.55f) },
                { "TSF_Real_Ceramic", Simple("TSF_Real_Ceramic", new Color(0.86f, 0.84f, 0.78f), 0f, 0.7f) },
                { "TSF_Real_Copper", Simple("TSF_Real_Copper", new Color(0.72f, 0.38f, 0.2f), 0.8f, 0.5f) },
            };
            Material paper = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/TSF_Mat_Paper_Aged.mat");
            foreach (MeshRenderer r in inst.GetComponentsInChildren<MeshRenderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    string n = ms[i] != null ? ms[i].name : ""; int sp = n.IndexOf(' '); if (sp > 0) n = n.Substring(0, sp);
                    if (mats.TryGetValue(n, out Material m)) ms[i] = m;
                    else if (n == "TSF_Real_Label" && paper != null) ms[i] = paper;
                    else if (n.StartsWith("TSF_Surf_")) { var sm = AssetDatabase.LoadAssetAtPath<Material>(Surf + n + ".mat"); if (sm != null) ms[i] = sm; }
                    else if (n.StartsWith("TSF_Mat_")) { var om = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/" + n + ".mat"); if (om != null) ms[i] = om; }
                }
                r.sharedMaterials = ms;
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
            }

            int n2 = 0;
            foreach (string old in new[] { "TSF_Prop_BreakerPanel", "TSF_Prop_BreakerPanel_StatusLamps", "TSF_Prop_FuseBox",
                                           "TSF_Prop_BreakerPanel_Switch_1", "TSF_Prop_BreakerPanel_Switch_2", "TSF_Prop_BreakerPanel_Switch_3",
                                           "TSF_Prop_BreakerPanel_Switch_4", "TSF_Prop_BreakerPanel_Switch_5", "TSF_Prop_BreakerPanel_Switch_6" })
            {
                GameObject g = GameObject.Find(old);
                if (g != null) { Hide(g); n2++; }
            }
            // each breaker toggle rides its switch object (TSF_Lever rotates it when flipped)
            for (int i = 1; i <= 6; i++)
            {
                GameObject sw = GameObject.Find("TSF_Prop_BreakerPanel_Switch_" + i);
                Transform tg = inst.transform.Find("Real_Breaker_Toggle_" + i);
                if (sw != null && tg != null) tg.SetParent(sw.transform, true);
            }
            // the door rides the lid hinge; the old lid blocks are hidden
            GameObject lid = GameObject.Find("TSF_FuseBox_Lid");
            Transform door = inst.transform.Find("Real_FuseBox_Door");
            if (lid != null)
            {
                Transform hinge = lid.transform.Find("Hinge");
                if (hinge != null)
                {
                    foreach (Transform t in hinge) if (!t.name.StartsWith("Real_")) foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                    if (door != null) door.SetParent(hinge, true);
                }
                Transform seated = lid.transform.Find("SeatedFuse");
                Transform rseat = inst.transform.Find("Real_SeatedFuse");
                if (seated != null && rseat != null)
                {
                    var sr = seated.GetComponent<Renderer>(); if (sr != null) sr.enabled = false;
                    rseat.SetParent(seated, true);
                }
            }
            // the spare fuse on the office floor (picked up with its pickup root)
            GameObject pickup = GameObject.Find("TSF_Pickup_Fuse");
            Transform spare = inst.transform.Find("Real_SpareFuse");
            if (pickup != null && spare != null)
            {
                Transform fv = pickup.transform.Find("FuseVisual");
                if (fv != null) { var fr = fv.GetComponent<Renderer>(); if (fr != null) fr.enabled = false; }
                spare.SetParent(pickup.transform, false);
                spare.localPosition = Vector3.zero;
                spare.localRotation = Quaternion.Euler(0f, 25f, 0f);
                spare.localScale = Vector3.one;
                // a faint warm glint so the fuse can still be spotted on a dark floor
                var glint = new GameObject("Real_SpareFuse_Glint").AddComponent<Light>();
                glint.transform.SetParent(pickup.transform, false);
                glint.transform.localPosition = new Vector3(0f, 0.12f, 0f);
                glint.type = LightType.Point; glint.range = 0.6f; glint.intensity = 0.35f; glint.color = new Color(1f, 0.78f, 0.5f);
                glint.shadows = LightShadows.None;
            }
            return n2;
        }

        /// <summary>Gives a filing cabinet from TSF_Real_Cabinets.fbx its real materials (worn enamel, steel, aged paper
        /// labels, bakelite, brass) in place of the FBX's flat embedded ones. Shared with Chapter 2's furniture.</summary>
        internal static void PaintCabinet(GameObject go)
        {
            Material paint = CabinetPaint();
            Material steel = AssetDatabase.LoadAssetAtPath<Material>(Surf + "TSF_Surf_Steel.mat");
            Material paper = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/TSF_Mat_Paper_Aged.mat");
            Material bakelite = Simple("TSF_Real_Bakelite", new Color(0.035f, 0.032f, 0.03f), 0f, 0.62f);
            Material brass = Simple("TSF_Real_Brass", new Color(0.72f, 0.56f, 0.3f), 0.85f, 0.55f);
            foreach (MeshRenderer r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    string mn = ms[i] != null ? ms[i].name : ""; int sp = mn.IndexOf(' '); if (sp > 0) mn = mn.Substring(0, sp);
                    if (mn == "TSF_Real_CabinetPaint") ms[i] = paint;
                    else if (mn == "TSF_Surf_Steel" && steel != null) ms[i] = steel;
                    else if (mn == "TSF_Real_Label" && paper != null) ms[i] = paper;
                    else if (mn == "TSF_Real_Bakelite") ms[i] = bakelite;
                    else if (mn == "TSF_Real_Brass") ms[i] = brass;
                }
                r.sharedMaterials = ms;
            }
        }

        // ------------------------------------------------------------------ filing cabinets (R5c)

        /// <summary>Worn grey-green enamel over the steel surface's scratches and grime (not metallic).</summary>
        private static Material CabinetPaint()
        {
            string path = Surf + "TSF_Real_CabinetPaint.mat";
            var steel = AssetDatabase.LoadAssetAtPath<Material>(Surf + "TSF_Surf_Steel.mat");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = steel != null ? new Material(steel) : new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            else if (steel != null) m.CopyPropertiesFromMaterial(steel);
            m.SetColor("_BaseColor", new Color(0.66f, 0.72f, 0.64f));
            if (m.HasProperty("_MetallicGlossMap")) m.SetTexture("_MetallicGlossMap", null);
            m.DisableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_Metallic", 0.12f);
            m.SetFloat("_Smoothness", 0.4f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Vector3 RoomCentre(Vector3 c)
        {
            foreach (Bounds f in Floors)
                if (c.x >= f.min.x - 0.2f && c.x <= f.max.x + 0.2f && c.z >= f.min.z - 0.2f && c.z <= f.max.z + 0.2f) return f.center;
            return c;
        }

        private static int AddCabinets(Transform root)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(Cabinets) == null) { Debug.LogWarning("[TSF R5] " + Cabinets + " not imported yet."); return 0; }
            int n = 0;
            foreach (string name in OldCabinets)
            {
                GameObject g = GameObject.Find(name);
                if (g == null || !OldBounds(g, out Bounds b)) continue;
                float lo = Mathf.Min(b.size.x, b.size.z), hi = Mathf.Max(b.size.x, b.size.z);
                bool lateral = hi / Mathf.Max(0.01f, lo) > 1.5f;
                string part = lateral ? "Furn_FileLateral" : (b.size.y < 1.15f ? "Furn_FileCab3" : "Furn_FileCab4");
                // lateral: drawers along the long side; upright: along the short side; nearly square: whichever side faces the room
                Vector3 to = RoomCentre(b.center) - b.center;
                bool widthAlongX = hi / Mathf.Max(0.01f, lo) < 1.15f ? Mathf.Abs(to.z) >= Mathf.Abs(to.x)
                                 : (lateral ? b.size.x >= b.size.z : b.size.x < b.size.z);
                float yaw = widthAlongX ? (to.z >= 0f ? 0f : 180f) : (to.x >= 0f ? 90f : 270f);
                var go = Place(b, Cabinets, part, Fit.Box, root, yaw);
                if (go == null) continue;
                PaintCabinet(go);
                Hide(g); n++;
            }
            return n;
        }

        // ------------------------------------------------------------------ build

        public static void AddToOpenScene()
        {
            var old = GameObject.Find(RootName);
            if (old != null)
            {
                // anything we parented to gameplay objects last time goes too
                Object.DestroyImmediate(old);
            }
            {
                var names = new HashSet<string> { "Real_FuseBox_Door", "Real_SeatedFuse", "Real_SpareFuse", "Real_SpareFuse_Glint" };
                foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
                    if (t != null && (names.Contains(t.name) || t.name.StartsWith("Real_Breaker_Toggle_"))) Object.DestroyImmediate(t.gameObject);
            }
            var root = new GameObject(RootName).transform;

            Floors.Clear();
            foreach (MeshRenderer r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include))
                if (r.name.StartsWith("TSF_Int_Floor_")) Floors.Add(r.bounds);

            int swapped = 0;
            foreach (var (oldName, model, part, fit) in Swaps)
            {
                GameObject g = GameObject.Find(oldName);
                if (g == null || !OldBounds(g, out Bounds b)) continue;
                if (Place(b, model, part, fit, root) == null) continue;
                Hide(g); swapped++;
            }
            // overturned chairs: on their side
            foreach (string n in Fallen)
            {
                GameObject g = GameObject.Find(n);
                if (g == null || !OldBounds(g, out Bounds b)) continue;
                var c = Spawn(Furniture, "Furn_Chair", root, out Bounds lb);
                if (c == null) continue;
                float yaw = b.size.x >= b.size.z ? 0f : 90f;
                c.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, 90f);
                c.transform.localScale = Vector3.one * 0.95f;
                c.transform.position = new Vector3(b.center.x, b.min.y, b.center.z);
                // drop it onto the floor
                Bounds wb = new Bounds(c.transform.position, Vector3.zero);
                foreach (Renderer r in c.GetComponentsInChildren<Renderer>()) wb.Encapsulate(r.bounds);
                c.transform.position += new Vector3(b.center.x - wb.center.x, b.min.y - wb.min.y, b.center.z - wb.center.z);
                Hide(g); swapped++;
            }
            // box piles: real cardboard boxes, two on the floor and one on top
            int boxes = 0;
            foreach (string n in BoxPiles)
            {
                GameObject g = GameObject.Find(n);
                if (g == null || !OldBounds(g, out Bounds b)) continue;
                var rng = new System.Random(n.GetHashCode());
                Vector3[] spots = { new Vector3(-0.22f, 0f, -0.15f), new Vector3(0.2f, 0f, 0.12f), new Vector3(-0.05f, 1f, 0f) };
                int count = b.size.y > 0.5f ? 3 : 2;
                for (int i = 0; i < count; i++)
                {
                    var bx = Spawn(Furniture, "Furn_Box", root, out Bounds lb);
                    if (bx == null) break;
                    float sc = 0.85f + 0.3f * (float)rng.NextDouble();
                    bx.transform.localScale = Vector3.one * sc;
                    bx.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    float y = spots[i].y > 0.5f ? b.min.y + lb.size.y * 0.95f : b.min.y;
                    Vector3 p = new Vector3(b.center.x + spots[i].x * b.size.x, y, b.center.z + spots[i].z * b.size.z);
                    bx.transform.position = p - bx.transform.rotation * Vector3.Scale(new Vector3(lb.center.x, lb.min.y, lb.center.z), bx.transform.localScale);
                    boxes++;
                }
                Hide(g);
            }
            // the radio console stays the original model (its buttons, dials, lamps and power switch are what the player
            // reads and uses); earlier builds of this step replaced it, so make sure it is visible again
            GameObject console = GameObject.Find("TSF_Prop_RadioConsole");
            if (console != null)
            {
                Transform parent = console.transform.parent != null ? console.transform.parent : console.transform;
                foreach (Renderer r in console.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
                foreach (Transform t in parent)
                    if (t.name.StartsWith("TSF_Prop_RadioConsole_"))
                        foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true)) r.enabled = true;
            }
            int electrical = AddElectrical(root);
            int cabinets = AddCabinets(root);
            AssetDatabase.SaveAssets();
            Debug.Log("[TSF R5] Realistic furniture and equipment: " + swapped + " props replaced, " + boxes + " cardboard boxes, "
                      + electrical + " electrical parts rebuilt (breaker panel, fuse box + door, fuses), " + cabinets + " filing cabinets. Colliders, hiding spots and prompts unchanged.");
        }

        [MenuItem("TSF/R5/Build Realistic Furniture And Equipment In Open Scene")]
        public static void ApplyToOpenScene()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF R5] Stop Play mode first."); return; }
            AddToOpenScene();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }
}
