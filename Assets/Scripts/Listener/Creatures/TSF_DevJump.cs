using TSF.Gameplay;
using TSF.Player;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TSF.Listener
{
    /// <summary>
    /// Testing aid for the Editor and development builds only: F-key shortcuts that jump the player to places
    /// that are slow to walk to. F6 = the rail bridge before the flood, F7 = the top of the basement ramp, F8 = Main Street, south of the church square.
    /// Release builds ignore it.
    /// </summary>
    public sealed class TSF_DevJump : MonoBehaviour
    {
        [SerializeField] private Transform[] points = new Transform[0];   // [0] = F6, [1] = F7, ...

        public void Configure(Transform[] jumpPoints) { points = jumpPoints ?? new Transform[0]; }
        public void AddPoint(Transform t) { var list = new System.Collections.Generic.List<Transform>(points) { t }; points = list.ToArray(); }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private TSF_PlayerMotor _motor;

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null || TSF_PauseMenu.IsPaused || TSF_MainMenu.IsOpen) return;
            if (kb.f6Key.wasPressedThisFrame) Jump(0);
            if (kb.f7Key.wasPressedThisFrame) Jump(1);
            if (kb.f8Key.wasPressedThisFrame) Jump(2);
            if (kb.f5Key.wasPressedThisFrame) _overlay = !_overlay;
            if (kb.f4Key.wasPressedThisFrame) JumpToCrawler();
            if (kb.f2Key.wasPressedThisFrame) { TSF_PatchPanel.DevPatch(); Jump(3); }   // the roof by the mast, relay patched
            if (kb.f3Key.wasPressedThisFrame)       // all three route cards, to test the patch panel
            {
                for (int b = 0; b < TSF_RelayRoute.BeaconCount; b++) TSF_RelayRoute.MarkFound(b, transform.position);
                foreach (var beacon in FindObjectsByType<TSF_RelayBeacon>(FindObjectsInactive.Exclude)) beacon.enabled = false;
                Debug.Log("[TSF Dev] All beacons marked found.");
            }
        }

        private bool _overlay;
        private GUIStyle _style;

        // F4: three metres from the Crawler, looking at it
        private void JumpToCrawler()
        {
            var crawler = FindAnyObjectByType<TSF_Crawler>();
            if (crawler == null) { Debug.LogWarning("[TSF Dev] No Crawler in the scene."); return; }
            if (_motor == null) _motor = FindAnyObjectByType<TSF_PlayerMotor>();
            if (_motor == null) return;
            Vector3 c = crawler.transform.position;
            Vector3 from = c - crawler.transform.forward * 3f;
            if (UnityEngine.AI.NavMesh.SamplePosition(from, out UnityEngine.AI.NavMeshHit hit, 3f, UnityEngine.AI.NavMesh.AllAreas)) from = hit.position;
            Vector3 look = c - from; look.y = 0f;
            _motor.ResetVelocityAndPose(from + Vector3.up * 0.1f, Quaternion.LookRotation(look.sqrMagnitude > 0.01f ? look : Vector3.forward).eulerAngles.y);
            Debug.Log("[TSF Dev] Jumped next to the Crawler at " + c + " (state " + crawler.State + ")");
        }

        // F5: where every creature is and what it is doing
        private void OnGUI()
        {
            if (!_overlay) return;
            if (_style == null) _style = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true };
            if (_motor == null) _motor = FindAnyObjectByType<TSF_PlayerMotor>();
            Camera cam = TSF_Weather.ActiveCamera();
            var sb = new System.Text.StringBuilder("<b>CREATURES (F5)</b>  F4 = jump to the Crawler, F3 = all route cards, F2 = mast (patched)\n");
            foreach (TSF_CreatureBase c in FindObjectsByType<TSF_CreatureBase>(FindObjectsInactive.Include))
            {
                string state = c is TSF_Drowned d ? d.State.ToString() : c is TSF_Crawler k ? k.State.ToString() : c is TSF_Watcher w ? w.State + (w.Watched ? " (watched)" : "") : c is TSF_Choir ch ? "Choir " + ch.State : "";
                string where = "";
                if (_motor != null)
                {
                    Vector3 to = c.transform.position - _motor.transform.position;
                    where = Mathf.RoundToInt(new Vector2(to.x, to.z).magnitude) + " m";
                    if (Mathf.Abs(to.y) > 1.5f) where += to.y < 0f ? ", below" : ", above";
                    if (cam != null)
                    {
                        Vector3 f = cam.transform.forward; f.y = 0f; to.y = 0f;
                        float a = Vector3.SignedAngle(f, to, Vector3.up);
                        where += Mathf.Abs(a) < 30f ? ", ahead" : Mathf.Abs(a) > 150f ? ", behind" : a > 0f ? ", right" : ", left";
                    }
                }
                Renderer r = c.GetComponentInChildren<Renderer>();
                string vis = r == null ? " <color=#ff6060>NO BODY</color>" : (r.enabled && r.gameObject.activeInHierarchy ? "" : " <color=#ff6060>hidden</color>");
                sb.Append(c.name).Append(": ").Append(state).Append(", ").Append(where).Append(vis).Append('\n');
            }
            GUI.Box(new Rect(10, 10, 470, 26 + 20 * 10), GUIContent.none);
            GUI.Label(new Rect(18, 14, 460, 240), sb.ToString(), _style);
        }

        private void Jump(int i)
        {
            if (i >= points.Length || points[i] == null) return;
            if (_motor == null) _motor = FindAnyObjectByType<TSF_PlayerMotor>();
            if (_motor == null) return;
            _motor.ResetVelocityAndPose(points[i].position + Vector3.up * 0.1f, points[i].eulerAngles.y);
            Debug.Log("[TSF Dev] Jumped to " + points[i].name);
        }
#endif
    }
}
