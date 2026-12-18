using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TSF.Gameplay
{
    /// <summary>
    /// Cinematic look (v1.2 polish), added automatically to every scene with a player, so it needs no scene rebuild:
    ///  1. A filmic grade on top of each chapter's own: ACES, cool teal shadows against warm lamp highlights, deeper
    ///     blacks, soft far-distance blur, a touch of lens fringing and grain.
    ///  2. Real night reflections: the scenes' reflection probes were never baked, so glass and wet streets reflected a
    ///     bright default sky. Unbaked probes are rendered live instead, and a low-cost probe follows the player outdoors.
    ///  3. Light shafts: a soft beam under every outdoor lamp, following the lamp's own flicker and power.
    /// The exposure lift each chapter needs goes through TSF_GameSettings so the brightness slider keeps working.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class TSF_CinematicLook : MonoBehaviour
    {
        private struct Shaft { public Light light; public float baseIntensity; public Transform t; public Material mat; public float strength; }

        private readonly List<Shaft> _shafts = new List<Shaft>();
        private readonly List<ReflectionProbe> _liveProbes = new List<ReflectionProbe>();
        private ReflectionProbe _follow;
        private float _nextProbe, _nextFollow;
        private int _probeIndex;
        private Volume _volume;
        private bool _chapter2, _chapter3;
        private static Material _shaftMaterial;
        private static Texture2D _shaftTexture;
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Ensure();
        }

        private static void OnSceneLoaded(Scene s, LoadSceneMode m) => Ensure();

        private static void Ensure()
        {
            if (FindAnyObjectByType<TSF_CinematicLook>() != null) return;
            if (FindAnyObjectByType<TSF.Player.TSF_PlayerMotor>() == null) return;
            new GameObject("TSF_CinematicLook").AddComponent<TSF_CinematicLook>();
        }

        private void Awake()
        {
            _chapter3 = SceneManager.GetActiveScene().name.Contains("Ch3");
            _chapter2 = SceneManager.GetActiveScene().name.Contains("Ch2") || _chapter3;   // Chapter 3 shares Chapter 2's settings, colder
            BuildGrade();
            _bias = _chapter2 ? 0.8f : 1.35f;   // v1.2: brighter, so the detail reads (Aritra: "too dark")
            TSF_GameSettings.SetExposureBias(_bias);   // ACES sits darker than the old neutral curve
        }

        private float _bias;

        private void Start()
        {
            QualitySettings.realtimeReflectionProbes = true;   // off in the quality levels: live probes would never draw
            SetupProbes();
            BuildShafts();
            CompensateFlashlight();
            if (!_chapter2) BuildMoonSpill();
            BuildDust();
        }

        // ---------------------------------------------------------------- floating dust

        private ParticleSystem _dust;
        private float _dustCheck;

        /// <summary>Slow dust motes drifting around the camera, the kind you see in the air of abandoned rooms. Only
        /// under a roof (never in the rain), and lit by nothing: they are faint additive specks.</summary>
        private void BuildDust()
        {
            var mat = Resources.Load<Material>("TSF_DustMote");
            if (mat == null) return;
            var go = new GameObject("TSF_Dust");
            _dust = go.AddComponent<ParticleSystem>();
            _dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _dust.main;
            main.loop = true; main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.035f);
            main.startColor = new Color(1f, 0.93f, 0.8f, 0.55f);
            main.maxParticles = 400;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = _dust.emission; em.rateOverTime = 45f;
            var sh = _dust.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(9f, 4f, 9f);
            var noise = _dust.noise; noise.enabled = true; noise.strength = 0.08f; noise.frequency = 0.25f; noise.scrollSpeed = 0.05f;
            var col = _dust.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.3f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        }

        private void UpdateDust()
        {
            if (_dust == null) return;
            var cam = Camera.main; if (cam == null) return;
            _dust.transform.position = cam.transform.position + cam.transform.forward * 2f;
            _dustCheck -= Time.deltaTime;
            if (_dustCheck > 0f) return;
            _dustCheck = 0.5f;
            bool roof = Physics.Raycast(cam.transform.position, Vector3.up, 12f, ~0, QueryTriggerInteraction.Ignore);
            if (roof && !_dust.isEmitting) _dust.Play();
            else if (!roof && _dust.isEmitting) _dust.Stop(false, ParticleSystemStopBehavior.StopEmitting);
        }

        // ---------------------------------------------------------------- torch and moonlight

        /// <summary>The exposure lift brightens the scene for the new curve, but the flashlight was already tuned: at
        /// close range it blew out to a flat white disc. Take the same number of stops back off the beam.</summary>
        private void CompensateFlashlight()
        {
            foreach (var f in FindObjectsByType<TSF_Flashlight>())
            {
                Light l = f.LightSource;
                if (l != null) l.intensity *= Mathf.Pow(2f, -Mathf.Min(_bias, 0.75f));   // the beam was right at 0.75 stops
            }
        }

        /// <summary>The station has no power at the start, so its rooms were pure black away from the flashlight. A faint
        /// cold spill inside each window (shadowless spot pointing into the room) lets the shapes read in silhouette,
        /// the way moonlight does, without lighting anything the player needs the torch for.</summary>
        private void BuildMoonSpill()
        {
            var interior = FindAnyObjectByType<TSF_StationInterior>();
            Vector3 centre = new Vector3(0f, 1.6f, -6.5f);
            var root = new GameObject("TSF_MoonSpill").transform;
            int n = 0;
            foreach (var t in FindObjectsByType<Transform>())
            {
                if (!t.name.StartsWith("TSF_Station_Window_") || t.name.Contains("_Glass")) continue;
                var rs = t.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) continue;
                Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                Vector3 inward = centre - b.center; inward.y = 0f;
                if (inward.sqrMagnitude < 0.01f) continue;
                inward.Normalize();
                Vector3 pos = b.center + inward * 0.35f + Vector3.up * 0.2f;
                if (interior != null && !interior.Contains(pos)) pos = b.center + inward * 0.6f;
                var go = new GameObject("Moon_" + t.name);
                go.transform.SetParent(root, false);
                go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(inward + Vector3.down * 0.55f));
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.color = new Color(0.55f, 0.66f, 0.92f);
                l.intensity = 1.5f;
                l.range = 7.5f;
                l.spotAngle = 110f; l.innerSpotAngle = 30f;
                l.shadows = LightShadows.None;
                l.renderMode = LightRenderMode.ForcePixel;
                n++;
            }
            Debug.Log("[TSF Look] moon spill at " + n + " station window(s)");
        }

        private void OnDestroy()
        {
            TSF_GameSettings.SetExposureBias(0f);
            if (_volume != null && _volume.sharedProfile != null) Destroy(_volume.sharedProfile);
        }

        // ---------------------------------------------------------------- 1. grade

        private void BuildGrade()
        {
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.ACES);

            var ca = profile.Add<ColorAdjustments>(true);
            // a lived-in, overgrown look: softer contrast so the shadows keep their detail, greens allowed to be green,
            // and a faint warm-green cast (nature has taken the place back)
            ca.contrast.Override(_chapter2 ? 8f : 10f);
            ca.saturation.Override(_chapter2 ? -3f : 2f);
            ca.colorFilter.Override(_chapter3 ? new Color(0.94f, 0.98f, 1.04f) : _chapter2 ? new Color(0.99f, 1f, 0.96f) : new Color(0.97f, 1f, 1f));

            var split = profile.Add<SplitToning>(true);   // teal shadows, amber highlights
            split.shadows.Override(new Color(0.33f, 0.46f, 0.52f));
            split.highlights.Override(new Color(1f, 0.78f, 0.56f));
            split.balance.Override(_chapter2 ? -8f : -14f);

            var smh = profile.Add<ShadowsMidtonesHighlights>(true);   // tint only: a night scene is almost all shadow, never crush it
            smh.shadows.Override(new Vector4(0.96f, 1f, 1.05f, 0.07f));      // lift the shadows: detail, not black
            smh.midtones.Override(new Vector4(0.99f, 1.02f, 0.97f, 0.02f));  // a touch of green in the mid range
            smh.highlights.Override(new Vector4(1.04f, 1f, 0.93f, 0f));

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.95f); bloom.intensity.Override(_chapter2 ? 0.85f : 0.95f); bloom.scatter.Override(0.75f);
            bloom.tint.Override(new Color(1f, 0.9f, 0.78f)); bloom.highQualityFiltering.Override(true);

            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.22f); vig.smoothness.Override(0.45f); vig.color.Override(new Color(0f, 0.005f, 0.01f));

            var grain = profile.Add<FilmGrain>(true);
            grain.type.Override(FilmGrainLookup.Medium1); grain.intensity.Override(0.14f); grain.response.Override(0.8f);

            profile.Add<ChromaticAberration>(true).intensity.Override(0.07f);

            var dof = profile.Add<DepthOfField>(true);   // only the far distance softens: the play space stays sharp
            dof.mode.Override(DepthOfFieldMode.Gaussian);
            dof.gaussianStart.Override(_chapter2 ? 32f : 38f); dof.gaussianEnd.Override(_chapter2 ? 120f : 140f);
            dof.gaussianMaxRadius.Override(0.75f); dof.highQualitySampling.Override(true);

            var go = new GameObject("TSF_CinematicGrade"); go.transform.SetParent(transform, false);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true; _volume.priority = 20f;   // over the chapter grade (1–10), under the brightness slider (50)
            _volume.sharedProfile = profile;
        }

        // ---------------------------------------------------------------- 2. reflections

        private void SetupProbes()
        {
            foreach (var p in FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Exclude))
            {
                if (p.mode == ReflectionProbeMode.Baked && p.bakedTexture != null) continue;   // a real bake: keep it
                if (p.mode == ReflectionProbeMode.Custom && p.customBakedTexture != null) continue;
                p.mode = ReflectionProbeMode.Realtime;
                p.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                p.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;   // spread over frames: no hitch
                p.resolution = Mathf.Min(p.resolution, 128);
                p.hdr = true;
                p.RenderProbe();
                _liveProbes.Add(p);
            }

            // one cheap probe that follows the player, so streets, puddles and glass away from any room probe reflect the
            // real night instead of the default sky
            var go = new GameObject("TSF_FollowProbe"); go.transform.SetParent(transform, false);
            _follow = go.AddComponent<ReflectionProbe>();
            _follow.mode = ReflectionProbeMode.Realtime;
            _follow.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            _follow.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            _follow.resolution = 64; _follow.hdr = true; _follow.importance = 0;
            _follow.size = new Vector3(600f, 200f, 600f);
            _follow.nearClipPlane = 0.5f; _follow.farClipPlane = 250f;
            _follow.shadowDistance = 0f;
            PlaceFollowProbe();
            _follow.RenderProbe();
        }

        private void PlaceFollowProbe()
        {
            var cam = Camera.main;
            if (cam != null && _follow != null) _follow.transform.position = cam.transform.position + Vector3.up * 1.5f;
        }

        // ---------------------------------------------------------------- 3. light shafts

        private void BuildShafts()
        {
            if (_shaftMaterial == null)
            {
                var src = Resources.Load<Material>("TSF_LightShaft");
                if (src == null) { Debug.LogWarning("[TSF Look] Resources/TSF_LightShaft material missing: no light shafts."); return; }
                _shaftMaterial = src;
            }
            if (_shaftTexture == null) _shaftTexture = MakeShaftTexture();
            var root = new GameObject("TSF_LightShafts").transform; root.SetParent(transform, false);
            var player = FindAnyObjectByType<TSF.Player.TSF_PlayerMotor>();
            int n = 0;
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Exclude))
            {
                if (n >= 40) break;
                if (l.type != LightType.Point && l.type != LightType.Spot) continue;
                if (l.range < 5f) continue;
                if (player != null && l.transform.IsChildOf(player.transform)) continue;
                string nm = l.name.ToLowerInvariant();
                if (nm.Contains("aviation") || nm.Contains("neon") || nm.Contains("window") || nm.Contains("warning") || nm.Contains("beacon")
                    || nm.Contains("flash") || nm.Contains("torch") || nm.Contains("fill") || nm.Contains("relay")) continue;
                Vector3 p = l.transform.position;
                if (p.y < 1.8f) continue;
                if (Physics.Raycast(p + Vector3.up * 0.35f, Vector3.up, 40f, ~0, QueryTriggerInteraction.Ignore)) continue;   // under a roof
                float h = Physics.Raycast(p, Vector3.down, out var hit, 20f, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : Mathf.Min(l.range, 8f);
                if (h < 1.5f || h > 12f) continue;   // street and pole lamps, not mast or rooftop beacons
                MakeShaft(root, l, p, h);
                n++;
            }
            Debug.Log("[TSF Look] grade on, " + _liveProbes.Count + " live probe(s), " + n + " light shaft(s)");
        }

        private void MakeShaft(Transform root, Light l, Vector3 top, float h)
        {
            var go = new GameObject("Shaft_" + l.name);
            go.transform.SetParent(root, false);
            go.transform.position = top + Vector3.down * 0.15f;
            float topW = 0.22f, botW = Mathf.Clamp(h * 0.95f, 1.2f, 6f);
            var mesh = new Mesh { name = "TSF_Shaft" };
            mesh.vertices = new[] { new Vector3(-topW, 0, 0), new Vector3(topW, 0, 0), new Vector3(-botW, -h, 0), new Vector3(botW, -h, 0) };
            mesh.uv = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 0), new Vector2(1, 0) };
            mesh.triangles = new[] { 0, 1, 2, 2, 1, 3 };
            mesh.bounds = new Bounds(new Vector3(0, -h * 0.5f, 0), new Vector3(botW * 2f, h, botW * 2f));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            var mat = new Material(_shaftMaterial);
            mat.SetTexture(BaseMap, _shaftTexture);
            mr.sharedMaterial = mat;
            float strength = _chapter2 ? 0.28f : 0.32f;
            _shafts.Add(new Shaft { light = l, baseIntensity = Mathf.Max(0.01f, l.intensity), t = go.transform, mat = mat, strength = strength });
        }

        private static Texture2D MakeShaftTexture()
        {
            const int W = 64, H = 128;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "TSF_ShaftTex" };
            var px = new Color[W * H];
            for (int y = 0; y < H; y++)
            {
                float v = y / (H - 1f);                                     // 0 bottom, 1 top
                float vert = Mathf.Pow(v, 1.6f) * Mathf.SmoothStep(0f, 1f, (1f - v) * 12f + 0.15f);
                for (int x = 0; x < W; x++)
                {
                    float u = Mathf.Abs(x / (W - 1f) * 2f - 1f);
                    float a = Mathf.Exp(-u * u * 5f) * vert;
                    px[y * W + x] = new Color(a, a, a, a);
                }
            }
            tex.SetPixels(px); tex.Apply(false, true);
            return tex;
        }

        // ---------------------------------------------------------------- per frame

        private void LateUpdate()
        {
            UpdateDust();
            var cam = Camera.main;
            if (cam != null)
            {
                Vector3 cp = cam.transform.position;
                foreach (var s in _shafts)
                {
                    if (s.t == null) continue;
                    Vector3 to = cp - s.t.position; to.y = 0f;
                    if (to.sqrMagnitude > 0.001f) s.t.rotation = Quaternion.LookRotation(-to.normalized, Vector3.up);
                    float k = s.light != null && s.light.isActiveAndEnabled ? Mathf.Clamp01(s.light.intensity / s.baseIntensity) : 0f;
                    // fade out right underneath (a flat card seen edge-on from below looks wrong) and far away
                    float d = to.magnitude;
                    float near = Mathf.SmoothStep(0f, 1f, (d - 1.5f) / 4f);
                    float far = 1f - Mathf.SmoothStep(0f, 1f, (d - 45f) / 35f);
                    Color c = s.light != null ? s.light.color : Color.white;
                    s.mat.SetColor(BaseColor, c * (s.strength * k * near * far));
                }
            }

            float t = Time.unscaledTime;
            if (_liveProbes.Count > 0 && t >= _nextProbe)   // room probes: one every 4 s, so lights coming on show up
            {
                _nextProbe = t + 4f;
                _probeIndex = (_probeIndex + 1) % _liveProbes.Count;
                if (_liveProbes[_probeIndex] != null) _liveProbes[_probeIndex].RenderProbe();
            }
            if (_follow != null && t >= _nextFollow)
            {
                _nextFollow = t + 3f;
                PlaceFollowProbe();
                _follow.RenderProbe();
            }
        }
    }
}
