using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using TSF.Audio;
using TSF.Gameplay;
using TSF.Interaction;
using TSF.Listener;
using TSF.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace TSF.Test
{
    /// <summary>Automated Chapter 3 playtest (test copy only; runs with -tsfC3 &lt;dir&gt;).</summary>
    public sealed class TSF_C3Test : MonoBehaviour
    {
        private static string OutDir
        {
            get { var a = System.Environment.GetCommandLineArgs(); for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-tsfC3") return a[i + 1]; return null; }
        }
        private static bool Has(string flag) { foreach (var a in System.Environment.GetCommandLineArgs()) if (a == flag) return true; return false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (string.IsNullOrEmpty(OutDir) || FindAnyObjectByType<TSF_C3Test>() != null) return;
            var go = new GameObject("TSF_C3Test"); DontDestroyOnLoad(go); go.AddComponent<TSF_C3Test>();
        }

        private readonly StringBuilder _r = new StringBuilder();
        private int _errors, _shot, _fails;
        private readonly HashSet<string> _seen = new HashSet<string>();

        private void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Log) { if (msg.StartsWith("[TSF")) _r.AppendLine("  log " + msg.Split('\n')[0]); return; }
            string key = type + ": " + msg.Split('\n')[0];
            if (!_seen.Add(key)) return;
            if (type != LogType.Warning) _errors++;
            _r.AppendLine("LOG " + key + (type == LogType.Exception ? "\n    " + stack.Split('\n')[0] + " | " + (stack.Split('\n').Length > 1 ? stack.Split('\n')[1] : "") : ""));
        }

        private void Check(bool ok, string what) { if (!ok) _fails++; _r.AppendLine((ok ? "PASS " : "FAIL ") + what); }

        private TSF_PlayerMotor Motor => FindAnyObjectByType<TSF_PlayerMotor>();
        private static Transform T(string n) { var g = GameObject.Find(n); return g != null ? g.transform : null; }
        private static object Get(object o, string f) => o.GetType().GetField(f, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(o);
        private static void Call(object o, string m) => o.GetType().GetMethod(m, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public)?.Invoke(o, null);

        private IEnumerator Start()
        {
            Application.logMessageReceived += OnLog;
            Directory.CreateDirectory(OutDir);
            yield return null;
            TSF_MainMenu.SkipMenuOnce = true; SceneManager.LoadScene(0);
            yield return new WaitForSecondsRealtime(4f);
            yield return ShootScreen("ch1_before"); yield return Shoot("ch1_before_cam", false);
            SceneManager.LoadScene("TSF_Ch3_Source");
            yield return null; yield return null;
            _r.AppendLine("== scene " + SceneManager.GetActiveScene().name);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shoot("title_card", true);
            yield return new WaitForSecondsRealtime(6f);
            var hud = FindAnyObjectByType<TSF_GameHud>();
            Check(hud != null && hud.Objective.Contains("gate"), "opening objective: " + (hud != null ? hud.Objective : "no hud"));
            Check(TSF_C3_Radio.Instance != null && TSF_C3_Radio.On, "radio present and on");
            var vo = TSF_VoiceOver.Instance;
            Check(vo != null && vo.IsSpeaking, "Dispatch speaking at start (" + (vo != null ? vo.CurrentId : "-") + ")");
            yield return Shoot("start", false);

            // --- creature sanity ---
            foreach (var c in FindObjectsByType<TSF_CreatureBase>(FindObjectsInactive.Include))
            {
                var anim = c.GetComponentInChildren<Animation>();
                _r.AppendLine($"CREATURE {c.name} onNav={c.NavAgent != null && c.NavAgent.isOnNavMesh} body={(anim != null ? anim.GetClipCount() + " clips" : "none")} pos={c.transform.position}");
                if (c.NavAgent == null || !c.NavAgent.isOnNavMesh) _fails++;
            }

            // --- reachability: player-sized paths from the spawn (doors opened as the story would) ---
            Vector3 spawn = Motor.transform.position;
            yield return Reach("booth key", spawn, T("TSF_C3_GuardKey").position);
            yield return Reach("north of the gate with the guardhouse door shut (expect blocked)", spawn, T("MARK_GuardDoorN").position + Vector3.back * 3f, expectBlocked: true);

            // --- choir hears the radio (creatures live for a bit) ---
            // a field Choir (on the surface), heard from 22 m (should stay calm) and then 13 m (should come)
            TSF_Choir choir = null;
            foreach (var ch in FindObjectsByType<TSF_Choir>()) if (ch.transform.position.y > -1f && (choir == null || ch.transform.position.z > choir.transform.position.z)) choir = ch;
            if (choir != null)
            {
                foreach (var other in FindObjectsByType<TSF_CreatureBase>()) if (other != choir) other.enabled = false;
                foreach (float dist in new[] { 22f, 13f })
                {
                    Vector3 cp = choir.transform.position;
                    TSF_C3_Radio.Instance.SetOn(false);
                    yield return Place(cp + Vector3.forward * dist, 180f);
                    TSF_C3_Radio.Instance.SetOn(true);
                    var seen = new System.Collections.Generic.HashSet<string>();
                    float minNoise = 9f;
                    for (float t = 0f; t < 10f; t += 0.25f) { seen.Add(choir.State.ToString()); minNoise = Mathf.Min(minNoise, TSF_Weather.NoiseMultiplier); yield return new WaitForSecondsRealtime(0.25f); }
                    _r.AppendLine($"  wind noise multiplier (min over the 10 s) = {minNoise:0.00}");
                    _r.AppendLine($"CHOIR radio on at {dist} m for 10 s: states seen={string.Join(",", seen)} end dist={Vector3.Distance(choir.transform.position, Motor.transform.position):0.0}");
                    if (dist > 20f) Check(!seen.Contains("Hunt"), "choir does not hunt a radio at 22 m");
                    else if (minNoise > 0.75f) Check(seen.Contains("Listen") || seen.Contains("Investigate") || seen.Contains("Hunt"), "choir reacts to a radio at 13 m (no gust)");
                    else _r.AppendLine("SKIP choir at 13 m: a gust was covering the radio (by design)");
                    if (dist > 20f) yield return Shoot("choir_far", true); else yield return Shoot("choir_near", true);
                }
                TSF_C3_Radio.Instance.SetOn(false);
                foreach (var other in FindObjectsByType<TSF_CreatureBase>(FindObjectsInactive.Include)) other.enabled = true;
            }
            var go = FindAnyObjectByType<TSF_GameOverScreen>();
            _r.AppendLine("gameover showing: " + (go != null && go.IsShowing));
            // freeze every creature for the walkthrough
            foreach (var c in FindObjectsByType<TSF_CreatureBase>(FindObjectsInactive.Exclude)) c.enabled = false;
            if (go != null && go.IsShowing) { TSF_Checkpoints.Instance.Respawn(); yield return new WaitForSecondsRealtime(3f); go.Hide(); _r.AppendLine("gameover after respawn: " + go.IsShowing); }

            // --- 1. the key and the guardhouse door ---
            yield return Place(T("MARK_GuardDoorN").position + Vector3.forward * 2.5f, 180f);
            yield return Shoot("guardhouse_inside", true);
            Check(hud.Objective.Contains("key"), "guardhouse hint objective: " + hud.Objective);
            var key = T("TSF_C3_GuardKey").GetComponent<TSF_PickupItem>();
            yield return Place(key.transform.position + Vector3.forward * 1.2f, 180f, 30f);
            yield return Shoot("booth_key", true);
            key.Interact(new TSF_InteractContext(Motor.gameObject));
            Check(FindAnyObjectByType<TSF_Inventory>().Has("c3_guard_key"), "key in inventory");
            var guardDoor = T("TSF_C3_Door_GuardhouseN").GetComponentInChildren<TSF_C3_Door>();
            guardDoor.Interact(new TSF_InteractContext(Motor.gameObject));
            yield return new WaitForSecondsRealtime(2f);
            Check(guardDoor.IsOpen, "guardhouse door open");
            Check(hud.Objective.Contains("mast field"), "objective after gate: " + hud.Objective);
            yield return Reach("blast door (field crossing)", spawn, T("MARK_BlastDoor").position + Vector3.forward * 3f);

            // --- the field ---
            yield return Place(T("CHK_Gate").position + Vector3.back * 3f, 180f);
            yield return Shoot("field_from_gate", false);
            Motor.GetComponentInChildren<TSF_Flashlight>().SetOn(true);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shoot("field_flashlight", false);
            var hut = T("BLK_C3_Hut1_Floor"); if (hut != null) { yield return Place(hut.GetComponent<Renderer>().bounds.center, 0f); yield return Shoot("hut1", false); }
            yield return Place(T("CHK_MastField").position, 180f);
            yield return Shoot("portal", false);
            Check(hud.Objective.Contains("crank"), "portal objective: " + hud.Objective);

            // --- 2. the crank (holding E can't be scripted: open the door the way the crank does) ---
            var crank = FindAnyObjectByType<TSF_C3_Crank>();
            yield return Place(crank.transform.position + Vector3.forward * 1.2f + Vector3.left * 0.6f, 180f);
            yield return Shoot("crank", false);
            var blast = T("TSF_C3_Door_Blast").GetComponentInChildren<TSF_C3_Door>();
            blast.Open();
            typeof(TSF_C3_Crank).GetProperty("Done").SetValue(null, true);
            var woundField = typeof(TSF_C3_Crank).GetField("Wound", BindingFlags.Static | BindingFlags.NonPublic);
            (woundField?.GetValue(null) as System.Action)?.Invoke();
            yield return new WaitForSecondsRealtime(7.5f);
            Check(blast.IsOpen, "blast door open");
            yield return Shoot("blast_open", false);
            yield return Reach("bunker corridor", spawn, T("CHK_Bunker").position);

            // --- 3. bunker, breakers ---
            yield return Place(T("CHK_Bunker").position, 180f);
            yield return new WaitForSecondsRealtime(1f);
            yield return Shoot("corridor_dark", false);
            Check(hud.Objective.Contains("breakers"), "bunker objective: " + hud.Objective);
            // the way through: the route marker, the plan on the wall, the signs and doorway lamps
            {
                var radio = TSF_C3_Radio.Instance;
                if (radio != null) radio.SetOn(true);
                yield return new WaitForSecondsRealtime(1.2f);
                var rt = typeof(TSF_C3_Radio);
                bool ok = (bool)rt.GetField("_routeOk", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(radio);
                float len = (float)rt.GetField("_routeLen", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(radio);
                Vector3 aim = (Vector3)rt.GetField("_routeAim", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(radio);
                var g = rt.GetField("_guide", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(radio) as Transform;
                float straight = g != null ? Vector3.Distance(Motor.transform.position, g.position) : -1f;
                Check(ok && len >= straight - 1f, "radio marker follows the walkable route to " + (g != null ? g.name : "null") + $": route {len:F1} m, straight {straight:F1} m, aims at {aim}");
                {
                    var np = new UnityEngine.AI.NavMeshPath();
                    UnityEngine.AI.NavMesh.SamplePosition(Motor.transform.position, out var h1, 2.5f, UnityEngine.AI.NavMesh.AllAreas);
                    UnityEngine.AI.NavMesh.SamplePosition(g.position, out var h2, 4f, UnityEngine.AI.NavMesh.AllAreas);
                    UnityEngine.AI.NavMesh.CalculatePath(h1.position, h2.position, UnityEngine.AI.NavMesh.AllAreas, np);
                    _r.AppendLine($"  player {Motor.transform.position} navFrom {h1.position} navTo {h2.position} status {np.status} corners: " + string.Join(" ", System.Array.ConvertAll(np.corners, v => v.ToString("F1"))));
                    var rp = rt.GetField("_player", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(radio) as Transform;
                    _r.AppendLine($"  timeScale {Time.timeScale} radioPlayer {(rp != null ? rp.name + " " + rp.position : "null")} routeAt {rt.GetField("_routeAt", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(radio)} now {Time.unscaledTime} radioEnabled {radio.isActiveAndEnabled} on {TSF_C3_Radio.On}");
                }
                yield return ShootScreen("bunker_marker");
                yield return Place(new Vector3(-0.8f, -8f, -179.6f), 90f, 0f);
                yield return Shoot("bunker_map", false);
                yield return Place(new Vector3(-1.2f, -8f, -183.5f), 150f, -8f);
                yield return Shoot("comms_door", false);
                yield return Place(new Vector3(1.2f, -8f, -208f), 215f, -8f);
                yield return Shoot("archive_door", false);
                yield return Place(new Vector3(-10f, -8f, -214f), 270f, 0f);
                yield return Shoot("archive_inside", false);
                yield return Place(new Vector3(-24f, -8f, -235f), 270f, 0f);
                yield return Shoot("stairs_top", false);
                yield return Place(new Vector3(-28f, -16f, -255.5f), 225f, -5f);
                yield return Shoot("pumphall_dark", false);
            }
            var breakers = new List<TSF_C3_Breaker>(FindObjectsByType<TSF_C3_Breaker>());
            breakers.Sort((a, b) => a.name.CompareTo(b.name));
            for (int i = 0; i < breakers.Count; i++)
            {
                yield return Place(breakers[i].transform.position + breakers[i].transform.forward * 1.4f, Quaternion.LookRotation(-breakers[i].transform.forward).eulerAngles.y, 8f);
                if (i == 0) yield return Shoot("breaker_before", false);
                breakers[i].Interact(new TSF_InteractContext(Motor.gameObject));
                yield return new WaitForSecondsRealtime(1f);
                yield return Shoot("breaker_" + i + "_on", false);
            }
            Check(TSF_C3_Breaker.AllOn, "all breakers on");
            yield return new WaitForSecondsRealtime(4.5f);
            var hallDoor = T("TSF_C3_Door_Hall").GetComponentInChildren<TSF_C3_Door>();
            Check(hallDoor.IsOpen, "hall door opened by power");
            Check(hud.Objective.Contains("transmitter hall"), "power objective: " + hud.Objective);
            yield return Place(T("CHK_Bunker").position, 180f);
            yield return Shoot("corridor_lit", false);
            yield return Place(T("MARK_Crawler").position + Vector3.right * 3f, 90f);
            yield return Shoot("pumphall", false);
            yield return Reach("scope console (gallery)", T("CHK_Bunker").position, T("BLK_C3_Scope_Console").GetComponent<Renderer>().bounds.center + Vector3.right * 1.5f);
            yield return Reach("outside the exit before the transmit (expect blocked)", spawn, T("MARK_ExitDoor").position + Vector3.back * 3f, expectBlocked: true);

            // --- 4. the hall and the console ---
            yield return Place(T("CHK_Hall").position + Vector3.back * 6f, 180f);
            yield return new WaitForSecondsRealtime(1f);
            yield return Shoot("hall", false);
            Check(hud.Objective.Contains("console"), "hall objective: " + hud.Objective);
            var scope = FindAnyObjectByType<TSF_C3_Scope>();
            yield return Place(scope.transform.position + Vector3.right * 1.4f, 270f, 15f);
            yield return Shoot("console", false);
            scope.GetType().GetMethod("SetOpen", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(scope, new object[] { true });
            yield return new WaitForSecondsRealtime(0.5f);
            yield return ShootScreen("console_panel");
            // tapes: take them all for the hidden ending
            foreach (var t in FindObjectsByType<TSF_CrewTape>()) t.Interact(new TSF_InteractContext(Motor.gameObject));
            yield return new WaitForSecondsRealtime(1f);
            FindAnyObjectByType<TSF_VoiceOver>().Interrupt();
            scope.GetType().GetMethod("Send", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(scope, null);
            yield return new WaitForSecondsRealtime(4f);
            Check(TSF_C3_Scope.Sent, "silence sent");
            // the finale: switch the Choir back on (as in a real game) and see them run
            foreach (var ch in FindObjectsByType<TSF_Choir>(FindObjectsInactive.Include)) ch.enabled = true;
            yield return new WaitForSecondsRealtime(5f);
            int hunting = 0;
            foreach (var ch in FindObjectsByType<TSF_Choir>()) { _r.AppendLine($"  finale+5s {ch.name} state={ch.State}"); if (ch.State.ToString() == "Hunt") hunting++; }
            Check(hunting >= 3, "the Choir hunt after the send (" + hunting + " of 5)");
            foreach (var ch in FindObjectsByType<TSF_Choir>()) ch.enabled = false;
            var exit = T("TSF_C3_Door_Exit").GetComponentInChildren<TSF_C3_Door>();
            Check(exit.IsOpen, "exit door open after transmit");
            yield return Shoot("hall_after_send", false);
            yield return new WaitForSecondsRealtime(10f);
            Check(hud.Objective.Contains("north door"), "run objective: " + hud.Objective);
            yield return Reach("ending (exit open)", spawn, T("MARK_Ending").position);
            // choir finale state
            foreach (var c in FindObjectsByType<TSF_Choir>(FindObjectsInactive.Include)) _r.AppendLine($"  finale {c.name} state={c.State}");

            // --- 5. the ending ---
            yield return Place(T("MARK_Ending").position + Vector3.forward * 4f, 180f);
            float t0 = Time.realtimeSinceStartup;
            int shots = 0;
            while (Time.realtimeSinceStartup - t0 < 150f && SceneManager.GetActiveScene().name == "TSF_Ch3_Source")
            {
                yield return new WaitForSecondsRealtime(6f);
                if (shots++ < 18) yield return ShootScreen("ending_" + shots);
            }
            Check(SceneManager.GetActiveScene().buildIndex == 0, "back to the title screen after the credits (scene " + SceneManager.GetActiveScene().name + ")");
            yield return new WaitForSecondsRealtime(3f);
            yield return ShootScreen("menu_after");

            File.WriteAllText(Path.Combine(OutDir, "report.txt"), "errors=" + _errors + " fails=" + _fails + "\n" + _r);
            Application.logMessageReceived -= OnLog;
            Application.Quit();
        }

        private IEnumerator Reach(string what, Vector3 from, Vector3 to, bool expectBlocked = false)
        {
            yield return null;
            var path = new NavMeshPath();
            NavMesh.SamplePosition(from, out NavMeshHit a, 4f, NavMesh.AllAreas);
            bool okB = NavMesh.SamplePosition(to, out NavMeshHit b, 4f, NavMesh.AllAreas);
            NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path);
            bool complete = okB && path.status == NavMeshPathStatus.PathComplete;
            float len = 0f; for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            Check(expectBlocked ? !complete : complete, $"reach {what}: {path.status} len={len:0} target={to} sampled={okB}");
        }

        private IEnumerator Place(Vector3 pos, float yaw, float pitch = 0f)
        {
            var m = Motor; if (m == null) yield break;
            if (Physics.Raycast(pos + Vector3.up * 1.0f, Vector3.down, out var hit, 30f, ~0, QueryTriggerInteraction.Ignore)) pos = hit.point;
            m.ResetVelocityAndPose(pos + Vector3.up * 0.1f, yaw);
            var look = FindAnyObjectByType<TSF_PlayerLook>(); if (look != null) look.SetOrientation(yaw, pitch);
            yield return new WaitForSecondsRealtime(1.2f);
            _r.AppendLine($"  at {pos} grounded={m.IsGrounded}");
        }

        private Camera PlayerCam()
        {
            Camera best = null;
            foreach (Camera c in Camera.allCameras) if (c.isActiveAndEnabled && c.targetTexture == null && (best == null || c.depth > best.depth)) best = c;
            return best;
        }

        private IEnumerator Shoot(string tag, bool screen)
        {
            if (screen) { yield return ShootScreen(tag); yield break; }
            yield return new WaitForEndOfFrame();
            Camera cam = PlayerCam();
            if (cam == null) { _r.AppendLine("NOCAM " + tag); yield break; }
            const int W = 1600, H = 900;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            var prev = cam.targetTexture;
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = prev;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(OutDir, $"{_shot++:000}_{tag}.jpg"), tex.EncodeToJPG(88));
            Destroy(tex); rt.Release(); Destroy(rt);
        }

        private IEnumerator ShootScreen(string tag)
        {
            yield return new WaitForEndOfFrame();
            var sc = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(OutDir, $"{_shot++:000}_S_{tag}.jpg"), sc.EncodeToJPG(85));
            Destroy(sc);
        }
    }
}
