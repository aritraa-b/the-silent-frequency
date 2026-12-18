using System.Collections.Generic;
using System.IO;
using System.Linq;
using TSF.Listener;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace TSF.Editor
{
    /// <summary>
    /// Chapter 2, step 5b: the Crawler in the exchange's flooded basement (WATER_Basement). Lays patrol points over the
    /// basement floor, places the Crawler about ten metres from the foot of the ramp so the player's light finds it on
    /// the way down, and gives it the far end to slip away to. Uses the Mixamo model from
    /// Assets/Art/Characters/Crawler/Mixamo (Crawler.fbx with skin = the crawl, Crawler@Run / @Scream / @Attack).
    /// Needs the Chapter 2 NavMesh, which TSF_C2_DrownedBuilder bakes first.
    /// </summary>
    public static class TSF_C2_CrawlerBuilder
    {
        public const string ModelFolder = "Assets/Art/Characters/Crawler/Mixamo";
        private const string AudioFolder = "Assets/Audio/Ch2/Crawler/";

        public static void AddToOpenScene()
        {
            GameObject water = GameObject.Find("WATER_Basement");
            if (water == null) { Debug.LogError("[TSF C2] WATER_Basement missing: build the blockout first."); return; }
            if (AssetDatabase.IsValidFolder(ModelFolder)) TSF_C2_DrownedBuilder.ImportLegacyFolder(ModelFolder, "Walk");

            Bounds area = water.GetComponent<Renderer>().bounds;
            GameObject floorGo = GameObject.Find("BLK_Ex_B_Floor");
            float floorY = floorGo != null ? floorGo.GetComponent<Renderer>().bounds.max.y : area.center.y - 0.5f;
            area.Expand(new Vector3(-0.6f, 0f, -0.6f));
            area.center = new Vector3(area.center.x, floorY + 1.5f, area.center.z);
            area.size = new Vector3(area.size.x, 4f, area.size.z);

            // patrol points on the basement floor
            var points = new List<Vector3>();
            const int nx = 5, nz = 6;
            for (int ix = 0; ix < nx; ix++)
                for (int iz = 0; iz < nz; iz++)
                {
                    var p = new Vector3(Mathf.Lerp(area.min.x + 1.5f, area.max.x - 1.5f, ix / (nx - 1f)), floorY,
                                        Mathf.Lerp(area.min.z + 1.5f, area.max.z - 1.5f, iz / (nz - 1f)));
                    if (NavMesh.SamplePosition(p, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - floorY) < 0.4f)
                        points.Add(hit.position);
                }
            if (points.Count < 4) { Debug.LogWarning("[TSF C2] Only " + points.Count + " basement patrol points on the NavMesh; the Crawler was not placed."); return; }

            // the way down: the foot of the ramp, and the direction the player walks down it
            GameObject ramp = GameObject.Find("BLK_Ex_B_Ramp");
            Vector3 entry = points[0], down = Vector3.forward, rampTop = area.center, rampBottom = area.center;
            if (ramp != null)
            {
                var mf = ramp.GetComponent<MeshFilter>();
                Vector3[] verts = mf.sharedMesh.vertices.Select(v => ramp.transform.TransformPoint(v)).ToArray();
                float minY = verts.Min(v => v.y), maxY = verts.Max(v => v.y);
                Vector3 bottom = Avg(verts.Where(v => v.y < minY + 0.3f)), top = Avg(verts.Where(v => v.y > maxY - 0.3f));
                down = bottom - top; down.y = 0f; down.Normalize();
                rampTop = top; rampBottom = bottom;
                Vector3 low = bottom; low.y = floorY;
                entry = points.OrderBy(p => (p - low).sqrMagnitude).First();
            }
            // the real stairs (rebuilt 5 m off the east wall, with a landing and a trail of bulbs into the basement)
            bool stairs = TSF_C2_InteriorLightsBuilder.StairWidth > 0f;
            if (stairs)
            {
                down = TSF_C2_InteriorLightsBuilder.StairDir;
                rampTop = TSF_C2_InteriorLightsBuilder.StairTop;
                Vector3 foot = TSF_C2_InteriorLightsBuilder.StairFoot; foot.y = floorY;
                rampBottom = foot;
                entry = points.OrderBy(p => (p - foot).sqrMagnitude).First();
            }
            Vector3 retreat = points.OrderByDescending(p => (p - entry).sqrMagnitude).First();
            // where the player turns to at the bottom: across the basement, sideways to the ramp, about 9 m away
            Vector3 start = points.Where(p => (p - entry).sqrMagnitude > 16f)
                                  .OrderBy(p => Mathf.Abs(Vector3.Distance(p, entry) - 9f) + 6f * Mathf.Abs(Vector3.Dot((p - entry).normalized, down)))
                                  .First();
            // with the real stairs: it waits out along the trail of bulbs leading off the landing, about 9 m away, lit
            if (stairs && TSF_C2_InteriorLightsBuilder.StairInto != Vector3.zero)
            {
                Vector3 lure = TSF_C2_InteriorLightsBuilder.StairFoot + TSF_C2_InteriorLightsBuilder.StairInto * (TSF_C2_InteriorLightsBuilder.StairWidth * 0.5f + 9f);
                lure.y = floorY;
                start = points.OrderBy(p => (p - lure).sqrMagnitude).First();
            }

            var old = GameObject.Find("TSF_C2_Crawler");
            if (old != null) Object.DestroyImmediate(old);
            var go = new GameObject("TSF_C2_Crawler");
            Vector3 face = retreat - start; face.y = 0f;
            go.transform.SetPositionAndRotation(start, Quaternion.LookRotation(face.sqrMagnitude > 0.01f ? face : Vector3.forward));

            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.45f; agent.height = 0.9f; agent.speed = 1f; agent.acceleration = 30f;
            agent.angularSpeed = 400f; agent.stoppingDistance = 0.3f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

            var crawler = go.AddComponent<TSF_Crawler>();
            crawler.Configure(area, floorY, points.ToArray(), retreat);

            Animation anim = null;
            string modelPath = ModelFolder + "/Crawler.fbx";
            GameObject model = File.Exists(modelPath) ? AssetDatabase.LoadAssetAtPath<GameObject>(modelPath) : null;
            if (model != null)
            {
                var body = (GameObject)PrefabUtility.InstantiatePrefab(model);
                PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                body.name = "Body"; body.transform.SetParent(go.transform, false);
                body.transform.localPosition = new Vector3(0f, 0.4f, 0f);    // its back and head stay above the water; limbs below
                anim = body.GetComponent<Animation>();
                if (anim == null) anim = body.AddComponent<Animation>();
                TSF_C2_DrownedBuilder.AddClip(anim, modelPath, "Walk");
                // the idle is the crawl again, nearly frozen; a legacy Animation can't hold one clip under two names, so it gets its own copy
                AnimationClip crawl = AssetDatabase.LoadAllAssetsAtPath(modelPath).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));
                if (crawl != null)
                {
                    const string idlePath = "Assets/Art/Characters/Crawler/Crawler_Idle.anim";
                    AssetDatabase.DeleteAsset(idlePath);
                    AnimationClip idle = Object.Instantiate(crawl);
                    idle.name = "Idle"; idle.legacy = true; idle.wrapMode = WrapMode.Loop;
                    AssetDatabase.CreateAsset(idle, idlePath);
                    anim.AddClip(idle, "Idle");
                }
                foreach (string c in new[] { "Run", "Scream", "Attack" }) TSF_C2_DrownedBuilder.AddClip(anim, ModelFolder + "/Crawler@" + c + ".fbx", c);
                anim.clip = anim.GetClip("Idle");
                foreach (Renderer r in body.GetComponentsInChildren<Renderer>())
                {
                    Material[] mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = TSF_C2_DrownedBuilder.WetMaterial(mats[i], "Crawler", "Assets/Art/Characters/Crawler/Materials", new Color(1.15f, 1.15f, 1.2f));
                    r.sharedMaterials = mats;
                }
                // pale wet skin catching what little light there is: a faint cold sheen that only shows up close
                Light sheen = MakeLight(go.transform, "WetSheen", go.transform.position + Vector3.up * 0.9f, new Color(0.62f, 0.75f, 0.9f), 0.5f, 3.2f);
                sheen.shadows = LightShadows.None;
            }
            else Debug.LogWarning("[TSF C2] Crawler model missing (" + modelPath + "): placed without a body.");

            var animator = go.AddComponent<TSF_CreatureAnimator>();
            var steps = new List<AudioClip>();
            for (int i = 1; i <= 6; i++) { AudioClip s = Clip("TSF_Crawler_Step_" + i + ".wav"); if (s != null) steps.Add(s); }
            animator.Configure(anim, null, crawler, steps.ToArray(), Clip("TSF_Crawler_Breath_Calm.wav"), Clip("TSF_Crawler_Breath_Hunt.wav"),
                Clip("TSF_Crawler_Scream.wav"), null, 0.6f, 4.0f);
            animator.ConfigureLocomotion(0.06f, 3.0f, 0.45f, 1.0f);
            EditorUtility.SetDirty(crawler); EditorUtility.SetDirty(animator);
            // a weak bulb over the hatch and a cold glow at the foot of the ramp, so the way down can be found
            if (ramp != null)
            {
                var lights = new GameObject("TSF_C2_BasementLights");
                lights.transform.SetParent(go.transform.parent, false);
                // (the old hatch bulb and ramp-foot glow went: the rebuilt stairs carry their own lamps, and those two
                //  shadow-casting point lights alone cost 12 of the 18 shadow maps)
                if (!stairs)
                {
                    Light bulb = MakeLight(lights.transform, "HatchBulb", rampTop + Vector3.up * 2.6f, new Color(1f, 0.74f, 0.45f), 3f, 8f);
                    bulb.shadows = LightShadows.None;
                }
                // grey light from the street vents, so the room's shape and the water read in the dark
                Light vent = MakeLight(lights.transform, "VentLight", new Vector3(area.center.x, floorY + 3.2f, area.center.z), new Color(0.45f, 0.55f, 0.7f), 0.7f, 16f);
                vent.shadows = LightShadows.None;

                // testing shortcuts (Editor / development builds): F6 rail bridge, F7 top of this ramp
                var dev = new GameObject("TSF_DevJumps");
                var jBasement = new GameObject("Jump_BasementRamp").transform;
                jBasement.SetParent(dev.transform, false);
                jBasement.SetPositionAndRotation(rampTop - down * (stairs ? 2.2f : 1.5f) + Vector3.up * 0.1f, Quaternion.LookRotation(down));
                Transform jBridge = null;
                GameObject bridge = GameObject.Find("MARK_RailBridge"), flood = GameObject.Find("WATER_FloodSouth");
                if (bridge != null)
                {
                    jBridge = new GameObject("Jump_RailBridge").transform;
                    jBridge.SetParent(dev.transform, false);
                    Vector3 look = flood != null ? flood.GetComponent<Renderer>().bounds.center - bridge.transform.position : Vector3.forward;
                    look.y = 0f;
                    jBridge.SetPositionAndRotation(bridge.transform.position, Quaternion.LookRotation(look.normalized));
                }
                dev.AddComponent<TSF_DevJump>().Configure(new[] { jBridge, jBasement });
            }

            Debug.Log("[TSF C2] Crawler placed in the basement: " + points.Count + " patrol points, model: " + (model != null ? "Mixamo" : "none") + ".");
        }

        private static Light MakeLight(Transform parent, string name, Vector3 pos, Color color, float intensity, float range)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(parent, false); l.transform.position = pos;
            l.type = LightType.Point; l.color = color; l.intensity = intensity; l.range = range; l.shadows = LightShadows.Soft;
            return l;
        }

        private static Vector3 Avg(IEnumerable<Vector3> vs)
        {
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (Vector3 v in vs) { sum += v; n++; }
            return n > 0 ? sum / n : Vector3.zero;
        }

        private static AudioClip Clip(string file) => AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + file);
    }
}
