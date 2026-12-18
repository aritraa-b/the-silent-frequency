using System.IO;
using TSF.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 1, Act 3 "The Recordings": three cassettes the relief crew left behind (hall, operator office,
    /// control room). Each one plays on the handheld when taken and adds a journal entry.
    /// </summary>
    public static class TSF_A3_TapesBuilder
    {
        private const string LabelDir = "Assets/Art/Textures/Tapes/";
        private const string MatDir = "Assets/Art/Materials/Tapes/";
        private const float TapeScale = 1.3f;     // a touch larger than life, so it reads on a dark desk
        private const float LastTapeScale = 1.3f;
        private static readonly bool LastLabelGlows = false;   // the glow washed the last tape out under the lamp
        public const float DeskLampIntensity = TSF.Gameplay.TSF_LightTuning.DeskLampIntensity, DeskLampRange = TSF.Gameplay.TSF_LightTuning.DeskLampRange;   // was 1.9 / 5.5: blew out the desk once power is on

        private struct Tape
        {
            public string id, title, summary, furniture; public Vector3 near; public Vector2 offset; public string[] lines; public bool last;
        }

        private static readonly Tape[] Tapes =
        {
            new Tape { id = "tape1", title = "Day 1 - Quinn", furniture = "Furn_Box", near = new Vector3(1.43f, 0.81f, -5.43f), offset = new Vector2(0.05f, 0f),
                summary = "The relief crew reached the station and found it empty: Hale gone, his coffee still warm. Dispatch called on the night line and told them to stay and fix the transmitter.",
                lines = new[] { "tape1_1", "tape1_2", "tape1_3" } },
            new Tape { id = "tape2", title = "Day 3 - Reyes", furniture = "Furn_Desk", near = new Vector3(4.33f, 0.49f, -7.07f), offset = new Vector2(-0.15f, 0.05f),
                summary = "Something circled the cabin every night, stopping to listen. Dispatch kept calling at two in the morning with the same words: keep working, you're close.",
                lines = new[] { "tape2_1", "tape2_2", "tape2_3" } },
            new Tape { id = "tape3", title = "Day 5 - Quinn", furniture = "Furn_Desk", near = new Vector3(-2.55f, 0.49f, -9.81f), offset = new Vector2(0.3f, 0.05f),
                summary = "The generator ran dry. Reyes went out at dusk to refuel it; it roared, then stopped, and he never came back. Dispatch promised help once the sequence was sent.",
                lines = new[] { "tape3_1", "tape3_2", "tape3_3" } },
            new Tape { id = "tape4", title = "LAST - Quinn", furniture = "Furn_Desk", near = new Vector3(-2.55f, 0.49f, -9.81f), offset = new Vector2(0f, 0.22f), last = true,
                summary = "Quinn called the County on the day line. Nobody works Dispatch at night: the night line was shut down eleven years ago. Hale sent the sequence. Her last words: if Dispatch tells you to send it, don't.",
                lines = new[] { "tape4_1", "tape4_2", "tape4_3", "tape4_4" } },
        };

        private static void EnsureFolder(string path)
        {
            string[] parts = path.TrimEnd('/').Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }

        private static Material Mat(string name, Color color, float smooth, Texture2D tex = null)
        {
            EnsureFolder(MatDir);
            string path = MatDir + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", smooth);
            m.SetTexture("_BaseMap", tex);
            EditorUtility.SetDirty(m);
            return m;
        }

        private const string CassetteModel = "Assets/Art/Props/Cassette/TSF_Cassette.fbx";
        private const float CassetteLength = 0.1004f;   // a real compact cassette: 100.4 x 63.8 x 12 mm

        private static Material CasMat(string name, Color c, float smooth, float metal = 0f, bool glass = false)
        {
            var m = Mat(name, c, smooth);
            m.SetFloat("_Metallic", metal);
            if (glass)
            {
                m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// Replaces a tape's visuals with the modelled cassette (shell, label, window, hubs, screws, tape openings),
        /// keeping its own handwritten label. Returns false if the model is not imported yet.
        /// </summary>
        public static bool DressCassette(GameObject root, Material label)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(CassetteModel);
            if (model == null) return false;
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Transform c = root.transform.GetChild(i);
                if (c.name == "Shell" || c.name.StartsWith("Label_") || c.name == "Cassette") Object.DestroyImmediate(c.gameObject);
            }
            var mats = new System.Collections.Generic.Dictionary<string, Material>
            {
                { "TSF_Cas_Shell", CasMat("TSF_Cas_Shell", new Color(0.035f, 0.035f, 0.04f), 0.6f) },
                { "TSF_Cas_Window", CasMat("TSF_Cas_Window", new Color(0.12f, 0.12f, 0.14f, 0.35f), 0.92f, 0f, true) },
                { "TSF_Cas_Hub", CasMat("TSF_Cas_Hub", new Color(0.82f, 0.82f, 0.78f), 0.45f) },
                { "TSF_Cas_Dark", CasMat("TSF_Cas_Dark", new Color(0.01f, 0.01f, 0.012f), 0.25f) },
                { "TSF_Cas_Screw", CasMat("TSF_Cas_Screw", new Color(0.62f, 0.62f, 0.64f), 0.65f, 1f) },
                { "TSF_Cas_Tape", CasMat("TSF_Cas_Tape", new Color(0.17f, 0.1f, 0.06f), 0.5f) },
            };
            if (label != null)
            {
                // the label is paper: no glow (the old glow washed the last tape out under the lamp)
                label.DisableKeyword("_EMISSION");
                label.SetColor("_EmissionColor", Color.black);
                EditorUtility.SetDirty(label);
                mats["TSF_Cas_Label"] = label;
            }

            var body = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            body.name = "Cassette";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;
            body.transform.localScale = Vector3.one;
            foreach (var r in body.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] sm = r.sharedMaterials;
                for (int k = 0; k < sm.Length; k++)
                {
                    string n = sm[k] != null ? sm[k].name.Replace(" (Instance)", "") : "";
                    if (mats.TryGetValue(n, out Material m)) sm[k] = m;
                }
                r.sharedMaterials = sm;
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
            }
            // fit to real size whatever the import scale was, resting on the surface
            Bounds b = new Bounds(); bool any = false;
            foreach (var r in body.GetComponentsInChildren<Renderer>(true)) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            if (any)
            {
                float len = Mathf.Max(b.size.x, b.size.z) / Mathf.Max(0.0001f, root.transform.lossyScale.x);
                if (len > 0.0001f) body.transform.localScale = Vector3.one * (CassetteLength / len);
                b = new Bounds(); any = false;
                foreach (var r in body.GetComponentsInChildren<Renderer>(true)) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
                float lift = (root.transform.position.y - b.min.y) / Mathf.Max(0.0001f, root.transform.lossyScale.y);
                body.transform.localPosition += Vector3.up * lift;
            }
            return true;
        }

        private static GameObject BuildCassette(Transform parent, string name, Material shell, Material label)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            if (!DressCassette(root, label)) BuildPrimitiveCassette(root, shell, label);

            int layer = LayerMask.NameToLayer("Interactable");
            if (layer >= 0) root.layer = layer;
            var box = root.AddComponent<BoxCollider>();      // generous, so the small tape is easy to aim at
            box.isTrigger = true;
            box.center = new Vector3(0f, 0.12f, 0f);
            box.size = new Vector3(0.24f, 0.26f, 0.2f);
            return root;
        }

        private static void BuildPrimitiveCassette(GameObject root, Material shell, Material label)
        {
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Shell";
            Object.DestroyImmediate(body.GetComponent<Collider>());
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(0.1004f, 0.012f, 0.0638f);
            body.transform.localPosition = new Vector3(0f, 0.006f, 0f);
            body.GetComponent<MeshRenderer>().sharedMaterial = shell;
            for (int side = 0; side < 2; side++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                q.name = side == 0 ? "Label_A" : "Label_B";
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.transform.SetParent(root.transform, false);
                q.transform.localPosition = new Vector3(0f, side == 0 ? 0.0121f : -0.0001f, 0.002f);
                q.transform.localRotation = Quaternion.Euler(side == 0 ? 90f : -90f, 0f, 0f);
                q.transform.localScale = new Vector3(0.092f, 0.052f, 1f);
                var r = q.GetComponent<MeshRenderer>();
                r.sharedMaterial = label;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>()) r.lightProbeUsage = LightProbeUsage.BlendProbes;
        }

        [MenuItem("TSF/A3/Upgrade Tapes To Real Cassette")]
        public static void UpgradeTapes()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF A3] Stop Play mode first."); return; }
            AssetDatabase.ImportAsset(CassetteModel, ImportAssetOptions.ForceUpdate);
            int done = 0;
            for (int i = 0; i < Tapes.Length; i++)
            {
                GameObject tape = null;
                foreach (var t in Object.FindObjectsByType<TSF_CrewTape>(FindObjectsInactive.Include))
                    if (t.name == "TSF_A3_Tape_" + (i + 1)) tape = t.gameObject;
                if (tape == null) { Debug.LogWarning("[TSF A3] TSF_A3_Tape_" + (i + 1) + " not in the scene."); continue; }
                var label = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "TSF_Tape_Label_" + (i + 1) + ".mat");
                bool active = tape.activeSelf; tape.SetActive(true);
                tape.transform.localScale = Vector3.one * TapeScale;      // the last tape is the same size as the others now
                if (DressCassette(tape, label)) done++;
                tape.SetActive(active);
                EditorUtility.SetDirty(tape);
            }
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[TSF A3] " + done + " tapes now use the modelled cassette.");
        }

        private static Bounds? FurnitureBounds(string name, Vector3 near, out Transform found)
        {
            found = null; float best = 1.5f;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            {
                if (t.name != name) continue;
                float d = Vector3.Distance(t.position, near);
                if (d < best) { best = d; found = t; }
            }
            if (found == null) return null;
            var rs = found.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return null;
            Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>
        /// A free spot on the furniture top, as close to the wanted point as possible: no other prop (radio,
        /// monitor, lamp, box) may stand where the tape goes. Flat things like papers do not count.
        /// </summary>
        private static Vector3 ClearSpot(Transform furn, Bounds b, Vector3 want)
        {
            float top = b.max.y;
            var obstacles = new System.Collections.Generic.List<Bounds>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                if (r.transform.IsChildOf(furn) || !r.enabled) continue;
                Bounds ob = r.bounds;
                if (ob.size.magnitude > 4f || ob.max.y < top + 0.015f || ob.min.y > top + 0.6f) continue;
                if (ob.max.x < b.min.x || ob.min.x > b.max.x || ob.max.z < b.min.z || ob.min.z > b.max.z) continue;
                obstacles.Add(ob);
            }
            Vector3 best = new Vector3(Mathf.Clamp(want.x, b.min.x + 0.1f, b.max.x - 0.1f), top, Mathf.Clamp(want.z, b.min.z + 0.1f, b.max.z - 0.1f));
            float bestScore = float.MaxValue; bool found = false;
            for (float x = b.min.x + 0.11f; x <= b.max.x - 0.11f; x += 0.04f)
                for (float z = b.min.z + 0.11f; z <= b.max.z - 0.11f; z += 0.04f)
                {
                    var foot = new Bounds(new Vector3(x, top + 0.2f, z), new Vector3(0.2f, 0.38f, 0.2f));
                    bool blocked = false;
                    foreach (var ob in obstacles) if (ob.Intersects(foot)) { blocked = true; break; }
                    if (blocked) continue;
                    float score = (x - want.x) * (x - want.x) + (z - want.z) * (z - want.z);
                    if (score < bestScore) { bestScore = score; best = new Vector3(x, top, z); found = true; }
                }
            if (!found) Debug.LogWarning("[TSF A3] No clear spot on " + furn.name + ": the tape may sit under another prop.");
            return best + Vector3.up * 0.001f;
        }

        public static void AddToOpenScene()
        {
            var old = GameObject.Find("TSF_A3_Tapes"); if (old != null) Object.DestroyImmediate(old);
            TuneDeskLamp();
            var root = new GameObject("TSF_A3_Tapes");
            Physics.SyncTransforms();
            var shell = Mat("TSF_Tape_Shell", new Color(0.05f, 0.05f, 0.055f), 0.55f);

            int placed = 0;
            for (int i = 0; i < Tapes.Length; i++)
            {
                Tape t = Tapes[i];
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(LabelDir + "TSF_Tape_Label_" + (i + 1) + ".png");
                if (tex == null) Debug.LogWarning("[TSF A3] Label texture missing for " + t.id);
                var label = Mat("TSF_Tape_Label_" + (i + 1), Color.white, 0.15f, tex);
                if (LastLabelGlows && t.last && tex != null)
                {
                    // a faint glow on the label, so it catches the eye on the desk
                    label.EnableKeyword("_EMISSION");
                    label.SetTexture("_EmissionMap", tex);
                    label.SetColor("_EmissionColor", new Color(0.35f, 0.33f, 0.3f));
                    label.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    EditorUtility.SetDirty(label);
                }

                Bounds? fb = FurnitureBounds(t.furniture, t.near, out Transform furn);
                if (fb == null) { Debug.LogError("[TSF A3] " + t.furniture + " near " + t.near + " not found: " + t.id + " skipped."); continue; }
                Bounds b = fb.Value;
                Vector3 spot = ClearSpot(furn, b, new Vector3(b.center.x + t.offset.x, 0f, b.center.z + t.offset.y));
                var go = BuildCassette(root.transform, "TSF_A3_Tape_" + (i + 1), shell, label);
                go.transform.SetPositionAndRotation(spot, Quaternion.Euler(0f, 25f + 57f * i, 0f));
                go.transform.localScale = Vector3.one * (t.last ? LastTapeScale : TapeScale);
                var tape = go.AddComponent<TSF_CrewTape>();
                tape.Configure(t.id, t.title, t.summary, t.lines);
                tape.ConfigureSound(true, TSF.Audio.TSF_SoundCategory.Object, 0.1f, 2f);
                if (t.last)
                {
                    // Act 4: the last tape appears only once the player has the whole sequence
                    tape.SetTriggersTwist(true);
                    var gate = root.AddComponent<TSF_LastTapeGate>();
                    gate.Configure(go, Object.FindAnyObjectByType<TSF_GameHud>(FindObjectsInactive.Include));
                }
                placed++;
                Debug.Log("[TSF A3] " + t.title + " on " + furn.name + " at " + go.transform.position.ToString("F2"));
            }
            Debug.Log("[TSF A3] The Recordings: " + placed + " of " + Tapes.Length + " tapes placed.");
        }

        /// <summary>The control room desk lamp, toned down (the PowerGrid restores the intensity it finds at start).</summary>
        public static void TuneDeskLamp()
        {
            var dg = GameObject.Find("TSF_Light_RoomB_DeskLamp");
            var dl = dg != null ? dg.GetComponent<Light>() : null;
            if (dl == null) return;
            dl.intensity = DeskLampIntensity; dl.range = DeskLampRange;
            EditorUtility.SetDirty(dl);
        }

        [MenuItem("TSF/A3/Build The Recordings In Open Scene")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF A3] Stop Play mode first."); return; }
            TSF_U5i_VoiceBuilder.EnsureBank();     // the tape lines
            AddToOpenScene();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        [MenuItem("TSF/A3/Capture Tapes Review")]
        public static void Capture()
        {
            Directory.CreateDirectory("Review");
            for (int i = 1; i <= Tapes.Length; i++)
            {
                var go = GameObject.Find("TSF_A3_Tape_" + i);
                if (go == null) continue;
                var camGo = new GameObject("TSF_A3_ReviewCam");
                var cam = camGo.AddComponent<Camera>();
                var lightGo = new GameObject("TSF_A3_ReviewLight");
                var l = lightGo.AddComponent<Light>(); l.type = LightType.Point; l.range = 4f; l.intensity = 3f;
                Vector3 target = go.transform.position;
                camGo.transform.position = target + new Vector3(0.25f, 0.75f, 0.3f);
                camGo.transform.LookAt(target);
                lightGo.transform.position = target + new Vector3(0.3f, 0.9f, 0.2f);
                cam.fieldOfView = 45f; cam.nearClipPlane = 0.02f;
                var rt = new RenderTexture(1024, 640, 24);
                cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
                var tex = new Texture2D(1024, 640, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1024, 640), 0, 0); tex.Apply();
                File.WriteAllBytes("Review/A3_Tape_" + i + ".png", tex.EncodeToPNG());
                RenderTexture.active = null; cam.targetTexture = null;
                Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(camGo); Object.DestroyImmediate(lightGo);
            }
            Debug.Log("[TSF A3] Review shots written to Review/.");
        }
    }
}
