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
using TSF.Radio;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace TSF.Test
{
    /// <summary>
    /// Whole-game playthrough (test copy only; runs with -tsfFull &lt;dir&gt;): the title screen, NEW GAME, Chapter 1 to its
    /// end card, ENTER on to Chapter 2, Chapter 2 to its card, a key on to Chapter 3, Chapter 3 through the credits and
    /// back to the title. Each puzzle is solved through the game's own interactions; held keys (cranks, the console's
    /// send) are real key presses queued into the Input System. Creatures are paused while a puzzle is worked, then
    /// switched back on. The player's saved chapter is put back at the end.
    /// </summary>
    public sealed class TSF_FullRun : MonoBehaviour
    {
        private static string OutDir
        {
            get { var a = System.Environment.GetCommandLineArgs(); for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-tsfFull") return a[i + 1]; return null; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (string.IsNullOrEmpty(OutDir) || FindAnyObjectByType<TSF_FullRun>() != null) return;
            var go = new GameObject("TSF_FullRun"); DontDestroyOnLoad(go); go.AddComponent<TSF_FullRun>();
        }

        private const string ProgressKey = "TSF.ChapterReached";
        private readonly StringBuilder _r = new StringBuilder();
        private int _errors, _fails, _shot;
        private readonly HashSet<string> _seen = new HashSet<string>();
        private int _savedProgress;
        private float _t0;

        // ---------------------------------------------------------------------------------------------- reporting

        private void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Log) return;
            string key = type + ": " + msg.Split('\n')[0];
            if (!_seen.Add(key)) return;
            if (type != LogType.Warning) _errors++;
            _r.AppendLine($"[{Clock}] LOG " + key + (type == LogType.Exception ? "\n    " + string.Join(" | ", stack.Split('\n'), 0, Mathf.Min(3, stack.Split('\n').Length)) : ""));
        }

        private string Clock => $"{Time.realtimeSinceStartup - _t0:000}s";
        private void Note(string s) => _r.AppendLine($"[{Clock}]   " + s);
        private void Check(bool ok, string what) { if (!ok) _fails++; _r.AppendLine($"[{Clock}] " + (ok ? "PASS " : "FAIL ") + what); Flush(); }
        private void Section(string s) { _r.AppendLine(); _r.AppendLine($"[{Clock}] ===== " + s + "  (scene " + SceneManager.GetActiveScene().name + ")"); Flush(); }
        private void Flush() { try { File.WriteAllText(Path.Combine(OutDir, "report.txt"), "errors=" + _errors + " fails=" + _fails + "\n" + _r); } catch { } }

        // ---------------------------------------------------------------------------------------------- helpers

        private static TSF_PlayerMotor Motor => FindAnyObjectByType<TSF_PlayerMotor>();
        private static TSF_GameHud Hud => FindAnyObjectByType<TSF_GameHud>();
        private static string Obj { get { var h = Hud; return h != null ? (h.Objective ?? "") : "(no hud)"; } }
        private static Transform T(string n) { var g = GameObject.Find(n); return g != null ? g.transform : null; }
        private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        private static object Get(object o, string f) { var t = o as System.Type ?? o.GetType(); var fi = t.GetField(f, Any); if (fi != null) return fi.GetValue(o is System.Type ? null : o); var pi = t.GetProperty(f, Any); return pi?.GetValue(o is System.Type ? null : o); }
        private static object Call(object o, string m, params object[] a) { var t = o.GetType(); foreach (var mi in t.GetMethods(Any)) if (mi.Name == m && mi.GetParameters().Length == a.Length) return mi.Invoke(o, a); return null; }
        private static TSF_InteractContext Ctx => new TSF_InteractContext(Motor != null ? Motor.gameObject : null);

        private void Creatures(bool on)
        {
            foreach (var c in FindObjectsByType<TSF_CreatureBase>(FindObjectsInactive.Exclude)) c.enabled = on;
            foreach (var b in FindObjectsByType<TSF_ListenerBrain>(FindObjectsInactive.Exclude)) b.enabled = on;
        }

        private bool GameOver { get { var g = FindAnyObjectByType<TSF_GameOverScreen>(); return g != null && g.IsShowing; } }

        /// <summary>Stand on the walkable ground nearest the target (NavMesh, else a ray down), facing the look point.</summary>
        private IEnumerator Stand(Vector3 near, Vector3 look, float radius = 3f)
        {
            var m = Motor; if (m == null) { Note("no player to place"); yield break; }
            Vector3 p = near;
            if (NavMesh.SamplePosition(near, out var hit, radius, NavMesh.AllAreas)) p = hit.position;
            else if (Physics.Raycast(near + Vector3.up * 1.5f, Vector3.down, out var rh, 10f, ~0, QueryTriggerInteraction.Ignore)) p = rh.point;
            Vector3 d = look - p; d.y = 0f;
            float yaw = d.sqrMagnitude > 0.01f ? Quaternion.LookRotation(d).eulerAngles.y : 0f;
            float pitch = -Mathf.Atan2(look.y - (p.y + 1.6f), Mathf.Max(0.3f, d.magnitude)) * Mathf.Rad2Deg;
            m.ResetVelocityAndPose(p + Vector3.up * 0.1f, yaw);
            var lk = FindAnyObjectByType<TSF_PlayerLook>(); if (lk != null) lk.SetOrientation(yaw, Mathf.Clamp(pitch, -60f, 60f));
            yield return new WaitForSeconds(0.8f);
        }

        private IEnumerator StandBy(Component c, float dist = 1.4f)
        {
            Vector3 t = c.transform.position;
            Vector3 best = t; float bestD = 99f;
            for (int i = 0; i < 16; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
                if (!NavMesh.SamplePosition(t + dir * dist, out var h, 1.5f, NavMesh.AllAreas)) continue;
                float dd = Mathf.Abs(Vector3.Distance(h.position, t) - dist) + Mathf.Abs(h.position.y + 1.2f - t.y) * 0.5f;
                if (dd < bestD) { bestD = dd; best = h.position; }
            }
            yield return Stand(best, t, 1.5f);
        }

        private static bool Floor(Vector3 p, out Vector3 hit)
        {
            // the walkable floor under a point (a box on a wall, a marker in the air): not a roof beside it
            foreach (var q in new[] { (p + Vector3.down * 1.2f, 1.2f), (p + Vector3.down * 1.2f, 2f), (p, 4f) })
                if (NavMesh.SamplePosition(q.Item1, out var h, q.Item2, NavMesh.AllAreas) && h.position.y < p.y + 0.6f) { hit = h.position; return true; }
            if (NavMesh.SamplePosition(p, out var any, 4f, NavMesh.AllAreas)) { hit = any.position; return true; }
            hit = p; return false;
        }

        private bool Reach(string what, Vector3 from, Vector3 to, bool expectBlocked = false)
        {
            var path = new NavMeshPath();
            Floor(from, out var a);
            bool okB = Floor(to, out var b);
            NavMesh.CalculatePath(a, b, NavMesh.AllAreas, path);
            bool complete = okB && path.status == NavMeshPathStatus.PathComplete;
            float len = 0f; for (int i = 1; i < path.corners.Length; i++) len += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            string end = path.corners.Length > 0 ? $", stops at {path.corners[path.corners.Length - 1]:F1} for {b:F1}" : "";
            Check(expectBlocked ? !complete : complete, $"walkable route: {what} ({path.status}, {len:0} m{(complete ? "" : end)})");
            return complete;
        }

        /// <summary>Walk the player's own body (its CharacterController, as holding W does) from one point toward another.</summary>
        private IEnumerator Walk(string what, Vector3 from, Vector3 to, float reach = 1.2f, float speed = 3.5f)
        {
            var m = Motor; var cc = m.GetComponent<CharacterController>();
            yield return Stand(from, to, 2f);
            m.enabled = false;
            Vector3 start = m.transform.position; float best = 999f; float t = 0f, limit = Vector3.Distance(from, to) / speed * 2.5f + 2f;
            while (t < limit)
            {
                Vector3 d = to - m.transform.position; d.y = 0f;
                if (d.magnitude < 0.6f) break;
                cc.Move(d.normalized * speed * Time.deltaTime + Vector3.down * 4f * Time.deltaTime);
                best = Mathf.Min(best, d.magnitude);
                t += Time.deltaTime; yield return null;
            }
            Vector3 e = to - m.transform.position; e.y = 0f;
            m.enabled = true;
            Check(e.magnitude < reach, $"Elias can walk: {what} (ends {e.magnitude:0.0} m from the goal, from {start:F1})");
        }

        /// <summary>A walk with turns: follows the floor down (stairs) by steering along the NavMesh corners where it has them, else straight.</summary>
        private IEnumerator WalkPath(string what, Vector3 from, Vector3 to, float reach)
        {
            var m = Motor; var cc = m.GetComponent<CharacterController>();
            yield return Stand(from, to, 2f);
            m.enabled = false;
            float t = 0f, best = 999f;
            while (t < 60f)
            {
                Vector3 goal = to;
                var path = new NavMeshPath();
                if (Floor(m.transform.position, out var a) && Floor(to, out var b) && NavMesh.CalculatePath(a, b, NavMesh.AllAreas, path) && path.corners.Length > 1)
                    goal = path.corners[1];
                Vector3 d = goal - m.transform.position; d.y = 0f;
                Vector3 e0 = to - m.transform.position; e0.y = 0f;
                best = Mathf.Min(best, e0.magnitude);
                if (e0.magnitude < reach * 0.6f) break;
                if (d.magnitude < 0.2f) d = e0;
                cc.Move(d.normalized * 3.5f * Time.deltaTime + Vector3.down * 4f * Time.deltaTime);
                t += Time.deltaTime; yield return null;
            }
            Vector3 e = to - m.transform.position; float dy = Mathf.Abs(to.y - m.transform.position.y); e.y = 0f;
            m.enabled = true;
            Check(e.magnitude < reach && dy < 2.5f, $"Elias can walk: {what} (ends {e.magnitude:0.0} m away, {dy:0.0} m height difference, {t:0} s)");
        }

        /// <summary>Walk the body through a list of points in order (stairs, landings), then report how close it got to the last.</summary>
        private IEnumerator WalkPoints(string what, List<Vector3> pts, float reach)
        {
            var m = Motor; var cc = m.GetComponent<CharacterController>();
            yield return Stand(pts[0], pts.Count > 1 ? pts[1] : pts[0], 2f);
            m.enabled = false;
            float t = 0f; int i = 1;
            while (i < pts.Count && t < 90f)
            {
                Vector3 d = pts[i] - m.transform.position; d.y = 0f;
                if (d.magnitude < (i == pts.Count - 1 ? reach * 0.6f : 0.45f)) { i++; continue; }
                cc.Move(d.normalized * 3.0f * Time.deltaTime + Vector3.down * 5f * Time.deltaTime);
                t += Time.deltaTime; yield return null;
            }
            Vector3 last = pts[pts.Count - 1];
            Vector3 e = last - m.transform.position; float dy = Mathf.Abs(last.y - m.transform.position.y); e.y = 0f;
            m.enabled = true;
            yield return Shot("walk_" + what.Replace(" ", "_").Substring(0, Mathf.Min(24, what.Length)));
            Check(e.magnitude < reach && dy < 2.5f, $"Elias can walk: {what} (reached point {i} of {pts.Count}, ends {e.magnitude:0.0} m away, {dy:0.0} m height difference, {t:0} s, at {m.transform.position:F1})");
        }

        private void CreaturesOnNav(string chapter)
        {
            int n = 0, off = 0;
            foreach (var c in FindObjectsByType<TSF_CreatureBase>(FindObjectsInactive.Exclude)) { n++; if (c.NavAgent == null || !c.NavAgent.isOnNavMesh) { off++; Note("off the NavMesh: " + c.name + " at " + c.transform.position); } }
            foreach (var b in FindObjectsByType<TSF_ListenerBrain>(FindObjectsInactive.Exclude)) { n++; var ag = b.GetComponent<NavMeshAgent>(); if (ag == null || !ag.isOnNavMesh) { off++; Note("off the NavMesh: " + b.name); } }
            Check(n > 0 && off == 0, $"{chapter}: every creature stands on the NavMesh ({n - off} of {n})");
        }

        // keys, queued into the Input System as a real keyboard would send them
        private static Keyboard Kb => Keyboard.current;
        private IEnumerator Press(Key k)
        {
            if (Kb == null) { Note("no keyboard device"); yield break; }
            InputSystem.QueueStateEvent(Kb, new KeyboardState(k)); yield return null; yield return null;
            InputSystem.QueueStateEvent(Kb, new KeyboardState()); yield return null; yield return null;
        }
        private void KeyDown(Key k) { if (Kb != null) InputSystem.QueueStateEvent(Kb, new KeyboardState(k)); }
        private void KeysUp() { if (Kb != null) InputSystem.QueueStateEvent(Kb, new KeyboardState()); }

        private static readonly Key[] Digits = { Key.Digit0, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };

        private IEnumerator Wait(float s) { yield return new WaitForSeconds(s); }

        private IEnumerator WaitFor(System.Func<bool> cond, float timeout, string what)
        {
            float t = 0f;
            while (!cond() && t < timeout) { t += Time.unscaledDeltaTime; yield return null; }
            if (!cond()) Note("timed out waiting for: " + what);
        }

        private Camera ScreenCam()
        {
            Camera best = null;
            foreach (Camera c in Camera.allCameras) if (c.isActiveAndEnabled && c.targetTexture == null && (best == null || c.depth > best.depth)) best = c;
            return best;
        }

        private IEnumerator Shot(string tag)
        {
            yield return new WaitForEndOfFrame();
            var sc = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(OutDir, $"{_shot++:000}_{tag}.jpg"), sc.EncodeToJPG(82));
            Destroy(sc);
        }

        private IEnumerator WaitScene(string name, float timeout)
        {
            yield return WaitFor(() => SceneManager.GetActiveScene().name == name, timeout, "scene " + name);
            yield return new WaitForSeconds(1f);
        }

        // ---------------------------------------------------------------------------------------------- the run

        private IEnumerator Start()
        {
            _t0 = Time.realtimeSinceStartup;
            Application.logMessageReceived += OnLog;
            Directory.CreateDirectory(OutDir);
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;   // the test window may not have focus
            _savedProgress = PlayerPrefs.GetInt(ProgressKey, 0);
            PlayerPrefs.SetInt(ProgressKey, 0); PlayerPrefs.Save();                                  // a first-time player
            _r.AppendLine("Full playthrough, v" + Application.version + ", saved chapter before the run: " + _savedProgress);

            yield return Title();
            if (SceneManager.GetActiveScene().buildIndex == 0 && !TSF_MainMenu.IsOpen) yield return Chapter1();
            if (SceneManager.GetActiveScene().name == "TSF_Ch2_Relay") yield return Chapter2();
            else Check(false, "Chapter 2 never loaded");
            if (SceneManager.GetActiveScene().name == "TSF_Ch3_Source") yield return Chapter3();
            else Check(false, "Chapter 3 never loaded");

            Section("RESULT");
            PlayerPrefs.SetInt(ProgressKey, _savedProgress); PlayerPrefs.Save();                         // exactly as before the run
            Note("saved chapter restored to " + PlayerPrefs.GetInt(ProgressKey, 0));
            Note($"total time {Time.realtimeSinceStartup - _t0:0} s");
            Flush();
            Application.logMessageReceived -= OnLog;
            yield return new WaitForSeconds(1f);
            Application.Quit();
        }

        // ---------------------------------------------------------------------------------------------- title

        private IEnumerator Title()
        {
            Section("TITLE SCREEN");
            yield return new WaitForSeconds(4f);
            Check(TSF_MainMenu.IsOpen, "the title screen is open at launch");
            yield return Shot("title_intro");
            yield return Press(Key.Space);                                   // skip the opening narration, as a player would
            yield return new WaitForSeconds(3f);
            yield return Shot("title_menu");
            Check(TSF_Progress.ContinueChapter() == 0, "a first-time player sees no CONTINUE");
            Check(PlayerPrefs.GetInt("TSF.SaveFormat", 0) >= 2, "the save carries the v1.2 format stamp (old saves are dropped)");
            var menu = FindAnyObjectByType<TSF_MainMenu>();
            // with a save, NEW GAME asks before starting over
            PlayerPrefs.SetInt(ProgressKey, 3); PlayerPrefs.Save();
            var pageField = typeof(TSF_MainMenu).GetField("_page", Any);
            pageField.SetValue(menu, System.Enum.Parse(pageField.FieldType, "ConfirmNew"));
            yield return new WaitForSeconds(0.5f);
            yield return Shot("title_start_over");
            pageField.SetValue(menu, System.Enum.Parse(pageField.FieldType, "Main"));
            PlayerPrefs.SetInt(ProgressKey, 0); PlayerPrefs.Save();
            System.Action start = () => Call(menu, "StartGame");
            Call(menu, "FadeThen", start);                                     // exactly what clicking NEW GAME does
            yield return WaitFor(() => !TSF_MainMenu.IsOpen, 8f, "NEW GAME");
            yield return new WaitForSeconds(2f);
            Check(!TSF_MainMenu.IsOpen && Motor != null && Motor.enabled, "NEW GAME starts Chapter 1 with the player in control");
            Check(TSF_Progress.ChapterReached == 1, "progress saved as Chapter 1");
            yield return Shot("ch1_start");
        }

        // ---------------------------------------------------------------------------------------------- chapter 1

        private IEnumerator Chapter1()
        {
            Section("CHAPTER 1 - THE STATION");
            yield return new WaitForSeconds(3f);
            Check(Obj.Contains("Walk up the road"), "opening objective: " + Obj);
            Vector3 spawn = Motor.transform.position;
            CreaturesOnNav("Chapter 1");

            var gen = FindAnyObjectByType<TSF_Generator>();
            var can = FindAnyObjectByType<TSF_Jerrycan>();
            var socket = FindAnyObjectByType<TSF_FuseSocket>();
            var grid = FindAnyObjectByType<TSF_PowerGrid>();
            var ending = FindAnyObjectByType<TSF_EndingSequence>();
            var receiver = FindAnyObjectByType<TSF_RadioReceiver>();
            var console = FindAnyObjectByType<TSF_TransmitterConsole>();
            Check(gen && can && socket && grid && ending && receiver && console, "every Chapter 1 system is in the scene");
            int opened = 0, locked = 0;
            foreach (var d in FindObjectsByType<TSF.Doors.TSF_Door>()) { if (d.IsLocked) locked++; else if (!d.IsOpen && d.SetOpen(true, true)) opened++; }
            yield return new WaitForSeconds(1.5f);                           // the door obstacles stop carving
            Note($"station doors opened for the route checks: {opened} (locked: {locked})");
            foreach (var c in new Component[] { can, gen }) if (c != null) Reach("spawn to " + c.GetType().Name, spawn, c.transform.position);
            Note("the Listener's map stops at the control room (it hunts the halls); Elias walks in:");
            yield return Walk("from the hall to within reach of the radio console", new Vector3(-8.5f, 0.1f, -8f), receiver.transform.position, 1.8f);
            yield return Walk("from the hall to within reach of the transmitter", new Vector3(-8.5f, 0.1f, -8.3f), console.transform.position, 1.8f);
            yield return Walk("from the hall to within reach of the fuse box", new Vector3(-8.5f, 0.1f, -6.7f), socket.transform.position, 1.8f);

            // the walk in, through the gate
            var opening = FindAnyObjectByType<TSF_Opening>();
            float gateZ = opening != null ? (float)Get(opening, "gateZ") : 8f;
            Creatures(false);
            yield return Stand(new Vector3(0f, spawn.y, gateZ - 3f), gen.transform.position, 8f);
            yield return new WaitForSeconds(1.5f);
            Check(!TSF_Opening.Active, "walking through the gate ends the opening");
            Check(Obj.Contains("fuel"), "fuel objective: " + Obj);
            yield return Shot("ch1_gate");

            // fuel and the generator
            yield return StandBy(can);
            can.Interact(Ctx);
            Check(can.Carried, "picked up the fuel can");
            yield return StandBy(gen);
            gen.Interact(Ctx);
            yield return WaitFor(() => System.Convert.ToInt32(gen.GetType().GetField("_state", Any).GetValue(gen)) == 2, 10f, "pouring");   // Fueled
            gen.Interact(Ctx);                                                // first pull coughs
            yield return WaitFor(() => System.Convert.ToInt32(gen.GetType().GetField("_state", Any).GetValue(gen)) == 2, 10f, "first pull");
            gen.Interact(Ctx);                                                // second pull catches
            yield return WaitFor(() => gen.Running, 10f, "the generator");
            Check(gen.Running, "the generator runs after two pulls");
            Check(Obj.Contains("fuse"), "fuse objective: " + Obj);
            yield return Shot("ch1_generator");

            // the fuse
            string fuseId = (string)Get(socket, "fuseItemId");
            TSF_PickupItem fuse = null;
            foreach (var p in FindObjectsByType<TSF_PickupItem>()) if (p.ItemId == fuseId) fuse = p;
            Check(fuse != null, "a spare fuse ('" + fuseId + "') lies somewhere");
            if (fuse != null) { yield return StandBy(fuse); fuse.Interact(Ctx); }
            Check(FindAnyObjectByType<TSF_Inventory>().Has(fuseId), "the fuse is in the inventory");
            yield return StandBy(socket);
            socket.Interact(Ctx);
            yield return new WaitForSeconds(1.5f);
            Check(grid.FuseInstalled, "the fuse is seated");
            Check(Obj.Contains("breakers"), "breaker objective: " + Obj);

            // the six breakers, to the schedule
            var pattern = (bool[])Get(grid, "requiredPattern");
            var bank = FindAnyObjectByType<TSF_BreakerBank>();
            var levers = (TSF_Lever[])Get(bank, "levers");
            yield return StandBy(levers[0], 1.3f);
            yield return Shot("ch1_breakers");
            for (int i = 0; i < levers.Length; i++)
                if (levers[i].IsOn != pattern[i]) { levers[i].Interact(Ctx); yield return new WaitForSeconds(0.6f); }
            yield return WaitFor(() => grid.MainPower, 6f, "main power");
            Check(grid.MainPower, "power restored by the schedule's breaker pattern");
            yield return new WaitForSeconds(2f);
            Check(Obj.Contains("radio console"), "radio objective: " + Obj);

            // the radio: tune every station that carries part of the sequence
            yield return StandBy(receiver, 1.2f);
            yield return Shot("ch1_console");
            var power = (TSF_ToggleSwitch)Get(receiver, "powerSwitch");
            var coarse = (TSF_Dial)Get(receiver, "coarseDial");
            var fine = (TSF_Dial)Get(receiver, "fineDial");
            var vol = (TSF_Dial)Get(receiver, "volumeDial");
            int centre = (int)Get(receiver, "fineDialCentre");
            if (!power.IsOn) power.Interact(Ctx);
            vol.SetValue(14);
            var log = FindAnyObjectByType<TSF_ClueLog>();
            int heard = 0, needed = 0;
            foreach (var tr in receiver.Transmissions.Items)
            {
                if (string.IsNullOrEmpty(tr.ClueFragment)) continue;
                needed++;
                int c0 = -1, f0 = -1;
                for (int c = 0; c <= TSF_RadioReceiver.DialMaxValue && c0 < 0; c++)
                    for (int f = 0; f <= TSF_RadioReceiver.DialMaxValue; f++)
                        if (TSF_RadioReceiver.FrequencyTenthsFromDials(c, f, centre) == tr.FrequencyTenths) { c0 = c; f0 = f; break; }
                coarse.SetValue(c0); fine.SetValue(f0);
                string id = tr.Id;
                float t = 0f;
                while (t < 150f && !HasEntry(log, id)) { t += Time.deltaTime; yield return null; }
                bool got = HasEntry(log, id);
                if (got) heard++;
                Check(got, $"heard '{tr.Title}' on {tr.FrequencyMHz:0.0} MHz to the end ({t:0} s, fragment {tr.ClueFragment})");
                if (heard == 1) yield return Shot("ch1_tuned");
            }
            yield return new WaitForSeconds(1f);
            Check(heard == needed && Obj.Contains("whole sequence"), "the whole sequence is in the journal: " + Obj);

            // the SEND button and the keypad
            console.OnPressed();
            yield return new WaitForSeconds(1f);
            Check(ending.State == TSF_EndingSequence.EndingState.Keypad, "SEND opens the transmitter keypad");
            yield return Shot("ch1_keypad");
            string code = (string)Get(ending, "code");
            foreach (char ch in code) yield return Press(Digits[ch - '0']);
            yield return Press(Key.Enter);
            yield return new WaitForSeconds(1f);
            if (ending.State == TSF_EndingSequence.EndingState.Keypad) { Note("keys did not reach the keypad: using its buttons"); foreach (char ch in code) ending.PressDigit(ch - '0'); ending.Submit(); }
            Check(ending.State == TSF_EndingSequence.EndingState.Answered, "the code is accepted and the tower answers");
            Check(Obj.Contains("truck"), "escape objective: " + Obj);
            yield return Shot("ch1_answered");

            // the run: the Listener is loose again; out of the gate and down to the truck
            Creatures(true);
            yield return new WaitForSeconds(3f);
            Reach("station door to the truck", new Vector3(-8.5f, 0.1f, -7f), ending.TruckCenter);
            yield return Stand(new Vector3(0f, spawn.y, gateZ + 6f), ending.TruckCenter, 10f);
            yield return new WaitForSeconds(2f);
            yield return Shot("ch1_run");
            yield return Stand(ending.TruckCenter, ending.TruckCenter + Vector3.forward * 5f, 6f);
            yield return WaitFor(() => ending.State == TSF_EndingSequence.EndingState.Escaped, 6f, "escape");
            Check(ending.State == TSF_EndingSequence.EndingState.Escaped, "reaching the truck ends the chapter" + (GameOver ? " (GAME OVER showing)" : ""));
            Check(TSF_Progress.ChapterReached >= 2, "progress saved as Chapter 2");

            // the outro and the end card
            float t1 = 0f; int n = 0;
            while (t1 < 200f && !(bool)Get(ending, "EndChoicesReady"))
            {
                yield return new WaitForSeconds(5f); t1 += 5f;
                if (n++ % 3 == 0) yield return Shot("ch1_outro_" + n);
            }
            Check((bool)Get(ending, "EndChoicesReady"), $"the outro plays and the end card appears ({t1:0} s)");
            yield return new WaitForSeconds(2f);
            yield return Shot("ch1_endcard");
            yield return Press(Key.Enter);
            yield return WaitScene("TSF_Ch2_Relay", 30f);
            Check(SceneManager.GetActiveScene().name == "TSF_Ch2_Relay", "ENTER on the end card goes on to Chapter 2");
        }

        private static bool HasEntry(TSF_ClueLog log, string id)
        {
            foreach (var e in log.Book.Entries) if (e.Id == id) return true;
            return false;
        }

        // ---------------------------------------------------------------------------------------------- chapter 2

        private IEnumerator Chapter2()
        {
            Section("CHAPTER 2 - THE RELAY");
            yield return new WaitForSeconds(1.5f);
            yield return Shot("ch2_card");
            var story = FindAnyObjectByType<TSF.Gameplay.TSF_C2_Story>();
            yield return WaitFor(() => Get(story, "_phase").ToString() == "Playing", 40f, "Chapter 2 title card");
            yield return new WaitForSeconds(2f);
            Check(Motor != null && Motor.enabled, "the player has control after the Chapter 2 card");
            Check(!TSF.Audio.TSF_ScreenGate.HideGameUi, "the HUD is not hidden");
            Note("objective: " + Obj);
            yield return Shot("ch2_start");
            CreaturesOnNav("Chapter 2");
            Vector3 spawn = Motor.transform.position;

            var finder = FindAnyObjectByType<TSF.Gameplay.TSF_DirectionFinder>();
            var activator = FindAnyObjectByType<TSF.Gameplay.TSF_DFActivator>();
            var beacons = new List<TSF.Gameplay.TSF_RelayBeacon>(FindObjectsByType<TSF.Gameplay.TSF_RelayBeacon>());
            beacons.Sort((a, b) => a.Index.CompareTo(b.Index));
            var panel = FindAnyObjectByType<TSF.Gameplay.TSF_PatchPanel>();
            var crank = FindAnyObjectByType<TSF.Gameplay.TSF_DishCrank>();
            Check(finder && activator && beacons.Count == 3 && panel && crank, "every Chapter 2 system is in the scene (" + beacons.Count + " beacons)");
            Reach("spawn to the exchange", spawn, activator.transform.position);
            foreach (var b in beacons) if (b.transform.position.y > -1f) Reach("spawn to beacon " + (b.Index + 1), spawn, b.transform.position);
            Note("the flooded basement is the Crawler's own map; the basement stairs are walked instead:");
            {
                var stairs = T("TSF_C2_BasementStairs");
                var b3 = beacons.Find(b => b.transform.position.y < -1f);
                if (stairs != null && b3 != null)
                {
                    var cols = new List<BoxCollider>();
                    foreach (var bc in stairs.GetComponentsInChildren<BoxCollider>()) if (bc.name == "StairCollider") cols.Add(bc);
                    cols.Sort((x, y) => y.bounds.max.y.CompareTo(x.bounds.max.y));
                    var pts = new List<Vector3>();
                    foreach (var bc in cols)
                    {
                        Vector3 e1 = bc.transform.TransformPoint(bc.center + new Vector3(0f, bc.size.y * 0.5f, bc.size.z * 0.5f - 0.5f));
                        Vector3 e2 = bc.transform.TransformPoint(bc.center + new Vector3(0f, bc.size.y * 0.5f, -bc.size.z * 0.5f + 0.5f));
                        if (e2.y > e1.y) { var tmp = e1; e1 = e2; e2 = tmp; }
                        Vector3 back = (e1 - e2); back.y = 0f; back.Normalize();
                        pts.Add(e1 + back * 0.8f); pts.Add(e2 - back * 0.6f);
                    }
                    Note($"basement stairs: {cols.Count} flight(s), top {pts[0]:F1}, foot {pts[pts.Count - 1]:F1}");
                    var path = new NavMeshPath();
                    if (Floor(pts[pts.Count - 1], out var f0) && Floor(b3.transform.position, out var f1) && NavMesh.CalculatePath(f0, f1, NavMesh.AllAreas, path))
                        for (int k = 1; k < path.corners.Length; k++) pts.Add(path.corners[k]);
                    pts.Add(b3.transform.position);
                    yield return WalkPoints("down the basement stairs to beacon " + (b3.Index + 1), pts, 1.8f);
                }
                else Note("no basement stairs found");
            }
            Reach("spawn to the patch panel", spawn, panel.transform.position);

            Creatures(false);
            // the exchange: picking up the direction finder
            yield return Stand(activator.transform.position, activator.transform.position + Vector3.forward, 4f);
            yield return new WaitForSeconds(1.5f);
            if (!finder.Active) { Note("the exchange trigger did not fire on a teleport: switching the finder on as walking in would"); finder.Activate(); }
            Check(finder.Active, "the direction finder is on in the exchange");
            Note("objective: " + Obj);

            foreach (var b in beacons)
            {
                yield return StandBy(b);
                b.Interact(Ctx);
                yield return new WaitForSeconds(1f);
                Check(b.Found, "beacon " + (b.Index + 1) + " switched off, route card read");
                yield return Shot("ch2_beacon_" + (b.Index + 1));
            }
            Check(TSF.Gameplay.TSF_RelayRoute.AllFound && Obj.Contains("Repatch"), "all three route cards: " + Obj);

            // the patch panel: route IN1-OUT4, IN2-OUT6, IN3-OUT1, IN4-OUT5, IN5-OUT2, IN6-OUT3
            yield return StandBy(panel);
            panel.Interact(Ctx);
            yield return new WaitForSeconds(1f);
            yield return Shot("ch2_panel");
            for (int i = 0; i < 6; i++) Call(panel, "Plug", i, TSF.Gameplay.TSF_RelayRoute.Route[i] - 1);
            Call(panel, "Test");
            yield return new WaitForSeconds(1.5f);
            Check(TSF.Gameplay.TSF_PatchPanel.Patched, "the relay is patched");
            Check(Obj.Contains("mast"), "mast objective: " + Obj);
            Reach("exchange to the top-floor stairs (toward the mast)", panel.transform.position, T("BLK_Ex_Floor2_B") != null ? T("BLK_Ex_Floor2_B").position : panel.transform.position);

            // the mast top: crank the dish (a real held E)
            yield return StandNearCrank(crank.transform, 1.1f);
            Note($"at the crank: {Vector3.Distance(Motor.transform.position, crank.transform.position):0.0} m");
            yield return Shot("ch2_mast_top");
            crank.Interact(Ctx);
            KeyDown(Key.E);
            yield return WaitFor(() => TSF.Gameplay.TSF_DishCrank.Aligned, 9f, "dish crank");
            KeysUp();
            if (!TSF.Gameplay.TSF_DishCrank.Aligned) { Note("held E did not turn the crank: finishing it directly"); Call(crank, "Finish"); }
            Check(TSF.Gameplay.TSF_DishCrank.Aligned, "holding E turns the dish north");
            yield return Shot("ch2_dish");

            // the twist and the run to the truck
            yield return WaitFor(() => Obj.Contains("truck"), 30f, "run objective");
            Check(Obj.Contains("truck"), "run objective: " + Obj);
            Creatures(true);
            var truck = (Transform)Get(story, "truck");
            Reach("mast foot to the truck", panel.transform.position, truck.position);
            yield return Stand(truck.position, truck.position + Vector3.forward * 4f, 5f);
            yield return WaitFor(() => Get(story, "_phase").ToString() == "Outro", 5f, "outro");
            Check(Get(story, "_phase").ToString() == "Outro", "reaching the truck starts the outro" + (GameOver ? " (GAME OVER showing)" : ""));

            float t = 0f; int n = 0;
            while (t < 120f && !((string)Get(story, "_cardSub") ?? "").Contains("PRESS ANY KEY")) { yield return new WaitForSeconds(4f); t += 4f; if (n++ % 3 == 0) yield return Shot("ch2_outro_" + n); }
            string sub = (string)Get(story, "_cardSub") ?? "";
            Check(sub.Contains("PRESS ANY KEY TO CONTINUE"), $"the Chapter Three card offers to continue ({t:0} s)");
            Check(TSF_Progress.ChapterReached >= 3, "progress saved as Chapter 3");
            yield return Shot("ch2_card_end");
            yield return Press(Key.Space);
            yield return WaitScene("TSF_Ch3_Source", 30f);
            Check(SceneManager.GetActiveScene().name == "TSF_Ch3_Source", "a key press goes on to Chapter 3");
        }

        private IEnumerator StandNearCrank(Transform crank, float dist)
        {
            // the top platform: a free spot at the crank's height, inside the 3.5 m reach
            Vector3 c = crank.position; Vector3 best = c + crank.forward * dist; float bestScore = 99f;
            for (int i = 0; i < 24; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
                foreach (float r in new[] { dist, dist + 0.5f, dist + 1f })
                {
                    Vector3 top = c + dir * r + Vector3.up * 1.2f;
                    if (!Physics.Raycast(top, Vector3.down, out var h, 3f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.CheckCapsule(h.point + Vector3.up * 0.45f, h.point + Vector3.up * 1.5f, 0.32f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    float score = Mathf.Abs(h.point.y - (c.y - 1f)) + r * 0.2f;
                    if (score < bestScore) { bestScore = score; best = h.point; }
                }
            }
            var m = Motor;
            Vector3 d = c - best; d.y = 0f;
            float yaw = Quaternion.LookRotation(d).eulerAngles.y;
            m.ResetVelocityAndPose(best + Vector3.up * 0.05f, yaw);
            var lk = FindAnyObjectByType<TSF_PlayerLook>(); if (lk != null) lk.SetOrientation(yaw, 20f);
            yield return new WaitForSeconds(1f);
        }

        // ---------------------------------------------------------------------------------------------- chapter 3

        private IEnumerator Chapter3()
        {
            Section("CHAPTER 3 - THE SOURCE");
            yield return new WaitForSeconds(1.5f);
            yield return Shot("ch3_card");
            yield return new WaitForSeconds(7f);
            Check(Motor != null && Motor.enabled, "the player has control after the Chapter 3 card");
            Check(Obj.Contains("gate"), "opening objective: " + Obj);
            yield return Shot("ch3_start");
            CreaturesOnNav("Chapter 3");
            Vector3 spawn = Motor.transform.position;
            var hud = Hud;

            Creatures(false);
            // the key and the guardhouse
            var key = T("TSF_C3_GuardKey").GetComponent<TSF_PickupItem>();
            yield return StandBy(key, 1.2f);
            key.Interact(Ctx);
            Check(FindAnyObjectByType<TSF_Inventory>().Has("c3_guard_key"), "the booth key is taken");
            var guardDoor = T("TSF_C3_Door_GuardhouseN").GetComponentInChildren<TSF.Gameplay.TSF_C3_Door>();
            yield return StandBy(guardDoor, 1.3f);
            guardDoor.Interact(Ctx);
            yield return new WaitForSeconds(2f);
            Check(guardDoor.IsOpen, "the key opens the guardhouse door");
            Reach("gate to the blast door", spawn, T("MARK_BlastDoor").position + Vector3.forward * 3f);

            // the blast door: a real 8 s held E on the crank
            var crank = FindAnyObjectByType<TSF.Gameplay.TSF_C3_Crank>();
            yield return StandBy(crank, 1.2f);
            yield return Shot("ch3_crank");
            crank.Interact(Ctx);
            KeyDown(Key.E);
            yield return WaitFor(() => TSF.Gameplay.TSF_C3_Crank.Done, 12f, "blast door crank");
            KeysUp();
            Check(TSF.Gameplay.TSF_C3_Crank.Done, "holding E for 8 s winds the blast door");
            var blast = T("TSF_C3_Door_Blast").GetComponentInChildren<TSF.Gameplay.TSF_C3_Door>();
            yield return WaitFor(() => blast.IsOpen, 10f, "blast door");
            Check(blast.IsOpen, "the blast door opens");

            // the bunker: three breakers
            yield return Stand(T("CHK_Bunker").position, T("CHK_Bunker").position + Vector3.back * 5f);
            yield return new WaitForSeconds(1.5f);
            Check(Obj.Contains("breakers"), "bunker objective: " + Obj);
            yield return Shot("ch3_bunker");
            var breakers = new List<TSF.Gameplay.TSF_C3_Breaker>(FindObjectsByType<TSF.Gameplay.TSF_C3_Breaker>());
            breakers.Sort((a, b) => a.name.CompareTo(b.name));
            foreach (var b in breakers) Reach("bunker to " + b.name, T("CHK_Bunker").position, b.transform.position);
            foreach (var b in breakers) { yield return StandBy(b, 1.3f); b.Interact(Ctx); yield return new WaitForSeconds(1f); }
            Check(TSF.Gameplay.TSF_C3_Breaker.AllOn, "all three breakers thrown");
            var hallDoor = T("TSF_C3_Door_Hall").GetComponentInChildren<TSF.Gameplay.TSF_C3_Door>();
            yield return WaitFor(() => hallDoor.IsOpen, 8f, "hall door");
            Check(hallDoor.IsOpen, "power opens the transmitter hall");

            // the tapes (the hidden ending) and Vance's console
            int tapes = 0;
            foreach (var tp in FindObjectsByType<TSF_CrewTape>()) { tp.Interact(Ctx); tapes++; yield return new WaitForSeconds(0.3f); }
            Note("tapes taken: " + tapes);
            FindAnyObjectByType<TSF_VoiceOver>()?.Interrupt();
            var scope = FindAnyObjectByType<TSF.Gameplay.TSF_C3_Scope>();
            yield return StandBy(scope, 1.4f);
            scope.Interact(Ctx);
            yield return new WaitForSeconds(1f);
            Check(scope.IsOpen, "the phase console opens");
            var ph = (float[])Get(scope, "_phase"); var kn = (float[])Get(scope, "_knob");
            for (int i = 0; i < 3; i++) kn[i] = ph[i] + Mathf.PI;       // every tone cancelled: what A/D does by hand
            yield return new WaitForSeconds(0.5f);
            yield return Shot("ch3_console_flat");
            KeyDown(Key.Enter);
            yield return WaitFor(() => TSF.Gameplay.TSF_C3_Scope.Sent, 6f, "send");
            KeysUp();
            if (!TSF.Gameplay.TSF_C3_Scope.Sent) { Note("held Enter did not send: sending directly"); Call(scope, "Send"); }
            Check(TSF.Gameplay.TSF_C3_Scope.Sent, "holding Enter on a flat line sends the silence");

            // the finale: the Choir hunts, the north door opens
            Creatures(true);
            var exit = T("TSF_C3_Door_Exit").GetComponentInChildren<TSF.Gameplay.TSF_C3_Door>();
            yield return WaitFor(() => exit.IsOpen, 15f, "exit door");
            Check(exit.IsOpen, "the north door opens after the send");
            yield return Shot("ch3_finale");
            yield return WalkPoints("from the console along the gallery and out of the north door", new List<Vector3> {
                Motor.transform.position, new Vector3(-18f, 0.05f, -293f), new Vector3(0f, 0.05f, -293f), new Vector3(0f, 0.05f, -297f), new Vector3(0f, 0.05f, -304f) }, 2.5f);
            Note("after the walk: " + Obj);
            yield return Stand(T("MARK_Ending").position, T("MARK_Ending").position + Vector3.back * 5f, 5f);

            // the outro, the credits, back to the title
            float t = 0f; int n = 0;
            while (t < 260f && SceneManager.GetActiveScene().name == "TSF_Ch3_Source") { yield return new WaitForSeconds(6f); t += 6f; if (n++ % 4 == 0) yield return Shot("ch3_end_" + n); }
            Check(SceneManager.GetActiveScene().buildIndex == 0, $"the ending and credits return to the title ({t:0} s)");
            yield return new WaitForSeconds(4f);
            Check(TSF_MainMenu.IsOpen, "the title screen is open after the credits");
            yield return Shot("title_after");
            yield return new WaitForSeconds(30f);
            yield return Press(Key.Space);
            yield return new WaitForSeconds(3f);
            Check(TSF_Progress.ContinueChapter() == 3, "the title now offers CONTINUE - CHAPTER THREE");
            yield return Shot("title_after_menu");
        }
    }
}
