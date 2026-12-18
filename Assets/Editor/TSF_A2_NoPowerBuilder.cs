using System.Collections.Generic;
using System.IO;
using TSF.Gameplay;
using TSF.Interaction;
using TSF.Listener;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 1, Act 2 "No Power": the generator is dry. Puts a fuel can outside the storage shed, makes the
    /// generator interactable (pour, pull, roar), gates the power grid on it, and makes the Listener sleep until
    /// the generator wakes it (with a long fallback delay).
    /// </summary>
    public static class TSF_A2_NoPowerBuilder
    {
        private const string PropsModel = "Assets/Art/Real/station_props/station_props.fbx";
        private const string SfxDir = "Assets/Audio/Generator/";
        private const float CanHeight = 0.47f;
        private const float ListenerFallbackDelay = 300f;

        private static AudioClip Clip(string name, bool loop = false)
        {
            string path = SfxDir + name + ".wav";
            var imp = AssetImporter.GetAtPath(path) as AudioImporter;
            if (imp == null) { Debug.LogError("[TSF A2] Missing " + path); return null; }
            var s = imp.defaultSampleSettings;
            if (s.loadType != AudioClipLoadType.DecompressOnLoad || imp.forceToMono != true)
            {
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = 0.75f;
                imp.defaultSampleSettings = s; imp.forceToMono = true; imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        private static bool Ground(Vector3 xz, out Vector3 hit, Transform ignore = null)
        {
            var hits = Physics.RaycastAll(new Vector3(xz.x, xz.y + 4f, xz.z), Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue; hit = xz;
            foreach (var h in hits)
            {
                if (ignore != null && h.transform.IsChildOf(ignore)) continue;
                if (h.distance < best) { best = h.distance; hit = h.point; }
            }
            return best < float.MaxValue;
        }

        private static Bounds WorldBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            Bounds b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>The fuel can: root pivot at the top of the handle (the hand holds it there).</summary>
        private static GameObject BuildCan(Transform parent)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(PropsModel);
            if (model == null) { Debug.LogError("[TSF A2] " + PropsModel + " missing."); return null; }
            Transform src = null;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) if (t.name == "Jerrycan") { src = t; break; }
            if (src == null || src.GetComponent<MeshFilter>() == null) { Debug.LogError("[TSF A2] No 'Jerrycan' mesh in " + PropsModel); return null; }

            var root = new GameObject("TSF_A2_FuelCan");
            root.transform.SetParent(parent, false);
            var vis = new GameObject("Jerrycan");
            vis.transform.SetParent(root.transform, false);
            Matrix4x4 m = src.localToWorldMatrix;
            vis.transform.localRotation = m.rotation;
            vis.transform.localScale = m.lossyScale;
            vis.AddComponent<MeshFilter>().sharedMesh = src.GetComponent<MeshFilter>().sharedMesh;
            var mr = vis.AddComponent<MeshRenderer>();
            mr.sharedMaterials = src.GetComponent<MeshRenderer>().sharedMaterials;
            mr.lightProbeUsage = LightProbeUsage.BlendProbes;

            // scale to a real 20 L can, then put the handle top at the root
            Bounds b = mr.bounds;
            float s = b.size.y > 0.01f ? CanHeight / b.size.y : 1f;
            if (Mathf.Abs(s - 1f) > 0.15f) vis.transform.localScale *= s;
            b = mr.bounds;
            vis.transform.position -= new Vector3(b.center.x, b.max.y, b.center.z) - root.transform.position;
            b = mr.bounds;

            int layer = LayerMask.NameToLayer("Interactable");
            if (layer >= 0) root.layer = layer;
            var box = root.AddComponent<BoxCollider>();
            box.center = root.transform.InverseTransformPoint(b.center);
            box.size = b.size * 1.1f;
            return root;
        }

        public static void AddToOpenScene()
        {
            var grid = Object.FindAnyObjectByType<TSF_PowerGrid>(FindObjectsInactive.Include);
            var genGo = GameObject.Find("TSF_Real_Generator");
            var shed = GameObject.Find("TSF_StorageShed_Structure");
            var door = GameObject.Find("TSF_StorageShed_Door");
            var brain = Object.FindAnyObjectByType<TSF_ListenerBrain>(FindObjectsInactive.Include);
            if (grid == null || genGo == null || shed == null) { Debug.LogError("[TSF A2] Needs TSF_PowerGrid, TSF_Real_Generator and TSF_StorageShed_Structure in the scene."); return; }

            var old = GameObject.Find("TSF_A2_NoPower"); if (old != null) Object.DestroyImmediate(old);
            var root = new GameObject("TSF_A2_NoPower");
            Physics.SyncTransforms();

            // ---- the fuel can, just outside the shed door
            var can = BuildCan(root.transform);
            if (can == null) { Object.DestroyImmediate(root); return; }
            Bounds shedB = WorldBounds(shed);
            Bounds doorB = door != null ? WorldBounds(door) : shedB;
            Vector3 outward = doorB.center - shedB.center; outward.y = 0f;
            if (outward.sqrMagnitude < 1e-3f) outward = Vector3.forward;
            outward.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, outward);
            // from the door face, step out of the shed's footprint
            float outDist = Mathf.Abs(Vector3.Dot(shedB.extents, new Vector3(Mathf.Abs(outward.x), 0f, Mathf.Abs(outward.z))));
            Vector3 spot = new Vector3(shedB.center.x, doorB.center.y, shedB.center.z) + outward * (outDist + 0.55f) + side * (doorB.extents.magnitude * 0.6f + 0.35f);
            Ground(spot, out Vector3 g, can.transform);
            can.transform.SetPositionAndRotation(g + Vector3.up * CanHeight, Quaternion.LookRotation(side, Vector3.up) * Quaternion.Euler(0f, 12f, 0f));
            var jc = can.AddComponent<TSF_Jerrycan>();
            jc.Configure(new[] { Clip("TSF_SFX_FuelSlosh_01"), Clip("TSF_SFX_FuelSlosh_02"), Clip("TSF_SFX_FuelSlosh_03"), Clip("TSF_SFX_FuelSlosh_04") });
            jc.ConfigureSound(false, TSF.Audio.TSF_SoundCategory.Object, 0.2f, 3f);

            // ---- the generator
            var gen = genGo.GetComponent<TSF_Generator>();
            if (gen == null) gen = genGo.AddComponent<TSF_Generator>();
            gen.ConfigureSound(false, TSF.Audio.TSF_SoundCategory.Object, 0.3f, 6f);
            var trigName = "TSF_A2_GeneratorInteract";
            var oldTrig = genGo.transform.Find(trigName); if (oldTrig != null) Object.DestroyImmediate(oldTrig.gameObject);
            var trig = new GameObject(trigName);
            trig.transform.SetParent(genGo.transform, false);
            int layer = LayerMask.NameToLayer("Interactable");
            if (layer >= 0) trig.layer = layer;
            var tb = trig.AddComponent<BoxCollider>();
            tb.isTrigger = true;
            var genBox = genGo.GetComponent<BoxCollider>();
            tb.center = genBox != null ? genBox.center : new Vector3(0f, 0.95f, 0f);
            tb.size = (genBox != null ? genBox.size : new Vector3(1.3f, 1.9f, 2.35f)) + Vector3.one * 0.15f;

            // the empty can is set down beside it
            var rest = new GameObject("TSF_A2_CanRest");
            rest.transform.SetParent(root.transform, false);
            Bounds genB = genBox != null ? genBox.bounds : WorldBounds(genGo);
            Vector3 toStation = -new Vector3(genB.center.x, 0f, genB.center.z).normalized;   // the station sits near the origin
            Vector3 restXZ = genB.center + toStation * (Mathf.Max(genB.extents.x, genB.extents.z) + 0.45f) + Vector3.Cross(Vector3.up, toStation) * 0.5f;
            Ground(restXZ, out Vector3 rg, genGo.transform);
            rest.transform.SetPositionAndRotation(rg + Vector3.up * CanHeight, Quaternion.LookRotation(toStation, Vector3.up));

            gen.Configure(grid, jc, rest.transform,
                Clip("TSF_SFX_FuelPour"), Clip("TSF_SFX_Generator_Cough"), Clip("TSF_SFX_Generator_Start"), Clip("TSF_SFX_Generator_Idle_Loop"));
            EditorUtility.SetDirty(gen);
            grid.SetGenerator(gen);
            EditorUtility.SetDirty(grid);

            // ---- the Listener sleeps until the roar, then comes out of the woods
            string wakeInfo = "no Listener";
            if (brain != null)
            {
                Vector3 genPos = genGo.transform.position;
                Vector2[] candidates = { new Vector2(16f, -24f), new Vector2(12f, -22f), new Vector2(14f, -16f), new Vector2(9f, -13f), new Vector2(10f, -5f) };
                Vector3 wake = brain.transform.position; bool found = false;
                foreach (var c in candidates)
                {
                    if (NavMesh.SamplePosition(new Vector3(c.x, genPos.y, c.y), out NavMeshHit h, 3f, NavMesh.AllAreas) &&
                        Vector3.Distance(h.position, genPos) >= 25f) { wake = h.position; found = true; break; }
                }
                brain.ConfigureWake(ListenerFallbackDelay, wake);
                EditorUtility.SetDirty(brain);
                wakeInfo = found ? "wakes at " + wake.ToString("F1") + ", " + Vector3.Distance(wake, genPos).ToString("F0") + " m from the generator"
                                 : "no far NavMesh point found, wakes where it stands";
            }

            Debug.Log("[TSF A2] No Power: fuel can at " + can.transform.position.ToString("F1") + ", generator at " + genGo.transform.position.ToString("F1") + "; Listener " + wakeInfo + ".");
        }

        [MenuItem("TSF/A2/Build No Power Act In Open Scene")]
        public static void Apply()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF A2] Stop Play mode first."); return; }
            TSF_U5i_VoiceBuilder.EnsureBank();     // new Dispatch lines
            AddToOpenScene();
            var scene = EditorSceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        [MenuItem("TSF/A2/Capture Fuel Can And Generator Review")]
        public static void Capture()
        {
            var can = GameObject.Find("TSF_A2_FuelCan");
            var gen = GameObject.Find("TSF_Real_Generator");
            if (can == null || gen == null) { Debug.LogError("[TSF A2] Build the act first."); return; }
            Directory.CreateDirectory("Review");
            Shot(can.transform.position + new Vector3(0f, -0.2f, 0f), 2.2f, "Review/A2_FuelCan.png");
            Shot(gen.transform.position + Vector3.up * 0.8f, 4.5f, "Review/A2_Generator.png");
            Debug.Log("[TSF A2] Review shots written to Review/.");
        }

        private static void Shot(Vector3 target, float dist, string path)
        {
            var go = new GameObject("TSF_A2_ReviewCam");
            var cam = go.AddComponent<Camera>();
            var lightGo = new GameObject("TSF_A2_ReviewLight");
            var l = lightGo.AddComponent<Light>(); l.type = LightType.Point; l.range = dist * 3f; l.intensity = 6f;
            Vector3 dir = new Vector3(0.6f, 0.45f, -0.65f).normalized;
            go.transform.position = target + dir * dist;
            go.transform.LookAt(target);
            lightGo.transform.position = go.transform.position + Vector3.up;
            cam.fieldOfView = 45f; cam.nearClipPlane = 0.05f;
            var rt = new RenderTexture(1280, 800, 24);
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 800, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0); tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go); Object.DestroyImmediate(lightGo);
        }
    }
}
