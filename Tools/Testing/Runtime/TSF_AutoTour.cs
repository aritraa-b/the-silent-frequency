using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TSF.Gameplay;
using TSF.Listener;
using TSF.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TSF.Test
{
    /// <summary>
    /// Automated test tour (only runs when the TSF_AUTOTOUR environment variable is set). Skips the menu, teleports
    /// the player through key points of Chapter 1 and Chapter 2, renders the player camera to PNGs and logs errors,
    /// frame times and whether the player stays on the ground.
    /// </summary>
    public sealed class TSF_AutoTour : MonoBehaviour
    {
        private static string OutDir
        {
            get { var a = System.Environment.GetCommandLineArgs(); for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-tsfTour") return a[i + 1]; return null; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (string.IsNullOrEmpty(OutDir) || Object.FindAnyObjectByType<TSF_AutoTour>() != null) return;
            var go = new GameObject("TSF_AutoTour"); DontDestroyOnLoad(go); go.AddComponent<TSF_AutoTour>();
        }
        private readonly StringBuilder _report = new StringBuilder();
        private int _errors, _shot;
        private readonly HashSet<string> _seen = new HashSet<string>();

        
        
        private void OnLog(string msg, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert && type != LogType.Warning) return;
            string key = type + ": " + msg.Split('\n')[0];
            if (!_seen.Add(key)) return;
            if (type != LogType.Warning) _errors++;
            _report.AppendLine("LOG " + key + (type == LogType.Exception ? "\n    " + stack.Split('\n')[0] : ""));
        }

        private IEnumerator Start()
        {
            Application.logMessageReceived += OnLog;
            Directory.CreateDirectory(OutDir);
            yield return null; yield return new WaitForSecondsRealtime(1f);
            yield return Shoot(Camera.main, "00_menu");
            TSF_MainMenu.SkipMenuOnce = true;
            SceneManager.LoadScene(0);
            yield return WaitLoad();
            yield return TourCh1();
            TSF_MainMenu.SkipMenuOnce = true;
            SceneManager.LoadScene(1);
            yield return WaitLoad();
            yield return TourCh2();
            File.WriteAllText(Path.Combine(OutDir, "report.txt"), "errors=" + _errors + "\n" + _report);
Application.logMessageReceived -= OnLog;
            Application.Quit();
        }

        private IEnumerator WaitLoad()
        {
            yield return null; yield return null;
            yield return new WaitForSecondsRealtime(3f);
            foreach (var b in Object.FindObjectsByType<TSF_ListenerBrain>(FindObjectsInactive.Exclude)) b.enabled = false;
            foreach (var c in Object.FindObjectsByType<TSF.Listener.TSF_CreatureBase>(FindObjectsInactive.Exclude)) c.enabled = false;
            _report.AppendLine("== scene " + SceneManager.GetActiveScene().name);
        }

        private TSF_PlayerMotor Motor => Object.FindAnyObjectByType<TSF_PlayerMotor>();

        private Camera PlayerCam()
        {
            if (Camera.main != null && Camera.main.isActiveAndEnabled) return Camera.main;
            var m = Motor;
            if (m != null && m.CameraTransform != null) { var c = m.CameraTransform.GetComponentInChildren<Camera>(); if (c != null) return c; }
            return Camera.main;
        }

        private IEnumerator Place(Vector3 pos, float yaw, float pitch = 0f)
        {
            var m = Motor; if (m == null) yield break;
            if (Physics.Raycast(pos + Vector3.up * 1.0f, Vector3.down, out var hit, 30f, ~0, QueryTriggerInteraction.Ignore)) pos = hit.point;
            m.ResetVelocityAndPose(pos + Vector3.up * 0.1f, yaw);
            var look = Object.FindAnyObjectByType<TSF_PlayerLook>(); if (look != null) look.SetOrientation(yaw, pitch);
            yield return new WaitForSecondsRealtime(1.5f);
        }

        private IEnumerator Point(string tag, Vector3 pos, float yaw0 = 0f)
        {
            yield return Place(pos, yaw0);
            float y0 = Motor != null ? Motor.transform.position.y : 0f;
            float t = 0f; int n = 0; float worst = 0f;
            while (t < 1f) { yield return null; t += Time.unscaledDeltaTime; n++; worst = Mathf.Max(worst, Time.unscaledDeltaTime); }
            float drop = Motor != null ? y0 - Motor.transform.position.y : 0f;
            _report.AppendLine($"POINT {tag} pos={pos} fps~{n / t:0} worstFrame={worst * 1000f:0}ms drop={drop:0.00} grounded={(Motor != null && Motor.IsGrounded)}");
            for (int i = 0; i < 4; i++)
            {
                var look = Object.FindAnyObjectByType<TSF_PlayerLook>(); if (look != null) look.SetOrientation(yaw0 + i * 90f, 0f);
                yield return null; yield return null;
                yield return Shoot(PlayerCam(), tag + "_" + (i * 90));
                if (tag.Contains("FrontDoor") || tag.Contains("room_0"))
                {
                    yield return new WaitForEndOfFrame();
                    var sc = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(OutDir, $"{SceneManager.GetActiveScene().buildIndex}_{_shot++:000}_SCREEN_{tag}_{i * 90}.png"), sc.EncodeToJPG(88));
                    _report.AppendLine("SCREEN " + tag + " " + sc.width + "x" + sc.height);
                    Object.Destroy(sc);
                }
            }
        }

        private IEnumerator LookAt(string tag, Transform target, float dist = 7f)
        {
            if (target == null) { _report.AppendLine("MISSING target " + tag); yield break; }
            Vector3 c = target.position + Vector3.up * 1.2f;
            Vector3 best = c + Vector3.back * dist; float bestScore = -1;
            for (int i = 0; i < 12; i++)
            {
                Vector3 d = Quaternion.Euler(0, i * 30f, 0) * Vector3.forward;
                Vector3 e = c + d * dist;
                float score = Physics.Linecast(c, e, ~0, QueryTriggerInteraction.Ignore) ? 0 : 1;
                if (score > bestScore) { bestScore = score; best = e; }
            }
            Vector3 to = c - best; to.y = 0;
            float yaw = Quaternion.LookRotation(to).eulerAngles.y;
            yield return Place(best, yaw, 5f);
            yield return Shoot(PlayerCam(), tag);
        }

        private IEnumerator Shoot(Camera cam, string tag)
        {
            yield return new WaitForEndOfFrame();
            if (cam == null) { _report.AppendLine("NOCAM " + tag); yield break; }
            const int W = 1600, H = 900;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture;
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(OutDir, $"{SceneManager.GetActiveScene().buildIndex}_{_shot++:000}_{tag}.png"), tex.EncodeToJPG(88));
            Object.Destroy(tex); rt.Release(); Object.Destroy(rt);
        }

        private static Transform T(string name) { var g = GameObject.Find(name); return g != null ? g.transform : null; }

        private IEnumerator TourCh1()
        {
            var m = Motor;
            if (m != null) yield return Point("ch1_start", m.transform.position, m.transform.eulerAngles.y);
            foreach (var n in new[] { "TSF_Real_Station", "TSF_Real_Generator", "TSF_Listener", "TSF_Station_Porch", "TSF_EscapeGate_PostLeafSide" })
                yield return LookAt("ch1_look_" + n, T(n), n == "TSF_Real_Station" ? 14f : 6f);
            var st = T("TSF_Station_Walls") ?? T("TSF_Real_Station");
            if (st != null)
            {
                var r = st.GetComponentsInChildren<Renderer>(); Bounds b = r.Length > 0 ? r[0].bounds : new Bounds(st.position, Vector3.one);
                foreach (var x in r) b.Encapsulate(x.bounds);
                _report.AppendLine("station bounds " + b);
                yield return Point("ch1_inside", new Vector3(b.center.x, b.min.y + 0.5f, b.center.z));
            }
            {
                // the station rooms, from TSF_StationInterior's own bounds (world space)
                var si = Object.FindAnyObjectByType<TSF_StationInterior>();
                _report.AppendLine("interior component " + (si != null));
                var fl = Object.FindAnyObjectByType<TSF_Flashlight>();
                foreach (var p in new[] { new Vector3(0f, 1.5f, -6.5f), new Vector3(-4f, 1.5f, -9f), new Vector3(4f, 1.5f, -4f) })
                    yield return Point("ch1_room_" + p.x + "_" + p.z, p);
                if (fl != null) fl.SetOn(true);
                foreach (var p in new[] { new Vector3(0f, 1.5f, -6.5f), new Vector3(-4f, 1.5f, -9f), new Vector3(4f, 1.5f, -4f) })
                    yield return Point("ch1_torch_" + p.x + "_" + p.z, p);
                if (fl != null) fl.SetOn(false);
            }
            foreach (var w in new[] { new Vector4(1.5f, 0f, 3.5f, 200f), new Vector4(11f, 0f, -6.5f, 270f), new Vector4(-11f, 0f, -6.5f, 90f), new Vector4(2f, 0f, -16f, 0f) })
            {
                yield return Place(new Vector3(w.x, 1.5f, w.z), w.w, 4f);
                yield return Shoot(PlayerCam(), "ch1_wall_" + w.x + "_" + w.z);
            }
            foreach (var n in new[] { "TSF_Station_Porch", "TSF_Env_Generator", "TSF_Sign_RoadDirection_Post_Left" })
            { var t = T(n); if (t != null) yield return Point("ch1_at_" + n, t.position + t.forward * 2.5f); }
        }

        private IEnumerator TourCh2()
        {
            var weather = GameObject.Find("TSF_C2_Weathering");
            if (weather != null)
            {
                int cnt = weather.transform.childCount;
                _report.AppendLine("weathering children " + cnt);
                for (int i = 0; i < 0 && cnt > 0; i++)
                {
                    var t = weather.transform.GetChild((i * 97) % cnt);
                    var dp = t.GetComponent<UnityEngine.Rendering.Universal.DecalProjector>();
                    _report.AppendLine("decal " + t.name + " pos=" + t.position + " mat=" + (dp != null && dp.material != null ? dp.material.name + "/" + dp.material.shader.name + " tex=" + dp.material.GetTexture("Base_Map") : "-"));
                    Vector3 back = -t.forward; back.y = 0; back.Normalize();
                    Vector3 eye = t.position + back * 6f;
                    float yaw = Quaternion.LookRotation(-back).eulerAngles.y;
                    yield return Place(eye, yaw, -8f);
                    yield return Shoot(PlayerCam(), "ch2_decal_" + i + "_" + t.name);
                }
            }
            foreach (var n in new[] { "SPAWN_Player", "Jump_RailBridge", "Jump_ChurchSquare", "Jump_BasementRamp", "Jump_MastFoot",
                                      "TSF_C2_Checkpoint_RailBridge", "TSF_C2_Checkpoint_FenceClimb", "TSF_C2_Checkpoint_Ex_FrontDoor" })
            { var t = T(n); if (t == null) { _report.AppendLine("MISSING " + n); continue; } yield return Point("ch2_" + n, t.position, t.eulerAngles.y); }
            int k = 0;
            foreach (var c in Object.FindObjectsByType<TSF.Listener.TSF_CreatureBase>(FindObjectsInactive.Exclude))
            { if (k++ >= 6) break; yield return LookAt("ch2_creature_" + c.GetType().Name + "_" + k, c.transform, 5f); }
            k = 0;
            foreach (var b in Object.FindObjectsByType<TSF.Gameplay.TSF_RelayBeacon>(FindObjectsInactive.Exclude))
            { yield return LookAt("ch2_beacon_" + (k++), b.transform, 3f); }
            var p = Object.FindAnyObjectByType<TSF.Gameplay.TSF_PatchPanel>(); if (p != null) yield return LookAt("ch2_patchpanel", p.transform, 2f);
        }
    }
}
