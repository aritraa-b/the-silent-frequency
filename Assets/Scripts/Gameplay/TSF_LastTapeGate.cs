using TSF.Audio;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Act 4: the crew's last tape is not in the station at first. It appears on the control room desk as soon as
    /// the player has heard the other three tapes (a moment after the third one finishes playing), or once the
    /// player has the whole transmitter sequence, whichever comes first. A HUD message points the player to it.
    /// </summary>
    public sealed class TSF_LastTapeGate : MonoBehaviour
    {
        [SerializeField] private GameObject lastTape;
        [SerializeField] private TSF_GameHud hud;
        private bool _shown;
        private TSF_CrewTape[] _others;
        private float _quietFor;
        private Light _glow;
        private TSF_CrewTape _lastTapeComp;

        public void Configure(GameObject tape, TSF_GameHud gameHud)
        {
            lastTape = tape; hud = gameHud;
        }

        private void Start()
        {
            if (lastTape == null) return;
            _lastTapeComp = lastTape.GetComponentInChildren<TSF_CrewTape>(true);
            var all = FindObjectsByType<TSF_CrewTape>(FindObjectsInactive.Include);
            var list = new System.Collections.Generic.List<TSF_CrewTape>();
            foreach (var t in all) if (t != null && t != _lastTapeComp) list.Add(t);
            _others = list.ToArray();
            lastTape.SetActive(false);
        }

        private bool OtherTapesHeard()
        {
            if (_others == null || _others.Length == 0) return false;
            foreach (var t in _others) if (!t.Taken) return false;
            return true;
        }

        private void Update()
        {
            if (lastTape == null) return;
            if (_shown) { Pulse(); return; }

            bool sequence = hud != null && !string.IsNullOrEmpty(hud.Objective) && hud.Objective.StartsWith("You have the whole sequence");
            if (OtherTapesHeard())
            {
                // wait for the third tape to finish playing, so the new tape does not talk over it
                var vo = TSF_VoiceOver.Instance;
                _quietFor = (vo != null && vo.IsSpeaking) ? 0f : _quietFor + Time.deltaTime;
                if (_quietFor > 1.5f) Reveal();
            }
            else if (sequence) Reveal();
        }

        /// <summary>
        /// Put the tape ON the control room desk, on its right-hand end near the front edge, in the lamp's light.
        /// The desk has no collider on its top (the player hides under it), so the top is measured from the lamp's
        /// base (it stands on the desk) and the desk's own mesh bounds, not by raycasts.
        /// </summary>
        private void PutOnDeskTop()
        {
            GameObject lampProp = GameObject.Find("TSF_Prop_DeskLamp");
            Bounds lamp;
            if (lampProp == null || !RenderBounds(lampProp, out lamp)) return;
            float top = lamp.min.y;
            Vector3 l = lamp.center;

            // the desk: the biggest renderer under the lamp whose top is the lamp's base
            Bounds desk = default; float bestArea = 0f;
            foreach (Renderer r in FindObjectsByType<Renderer>())
            {
                if (r.transform.IsChildOf(lastTape.transform) || r.transform.IsChildOf(lampProp.transform)) continue;
                Bounds b = r.bounds;
                if (Mathf.Abs(b.max.y - top) > 0.1f || b.size.y < 0.3f) continue;
                if (l.x < b.min.x || l.x > b.max.x || l.z < b.min.z || l.z > b.max.z) continue;
                float area = b.size.x * b.size.z;
                if (area > bestArea) { bestArea = area; desk = b; }
            }
            if (bestArea <= 0f) { lastTape.transform.position = new Vector3(l.x, top + 0.002f, l.z); return; }

            // long axis = the desk's length; the lamp sits at one end (the right) near the back
            bool alongX = desk.size.x >= desk.size.z;
            Vector3 c = desk.center;
            float longC = alongX ? c.x : c.z, shortC = alongX ? c.z : c.x;
            float longL = alongX ? l.x : l.z, shortL = alongX ? l.z : l.x;
            float halfLong = (alongX ? desk.size.x : desk.size.z) * 0.5f, halfShort = (alongX ? desk.size.z : desk.size.x) * 0.5f;
            float endSign = Mathf.Sign(longL - longC);                 // toward the lamp's end
            float frontSign = -Mathf.Sign(shortL - shortC);            // away from the lamp, toward the room
            if (Mathf.Abs(shortL - shortC) < 0.02f) frontSign = 1f;
            // try spots from the right end toward the middle, front edge first, and take the first one with nothing on it
            Vector3 p = Vector3.zero; bool found = false;
            for (float inS = 0.12f; inS <= halfShort && !found; inS += 0.08f)
                for (float inL = 0.16f; inL <= halfLong && !found; inL += 0.06f)
                {
                    float longP = longC + endSign * (halfLong - inL);
                    float shortP = shortC + frontSign * (halfShort - inS);
                    p = alongX ? new Vector3(longP, top + 0.002f, shortP) : new Vector3(shortP, top + 0.002f, longP);
                    found = IsClear(p, desk);
                }
            if (!found)
            {
                float longP = longC + endSign * (halfLong - 0.2f), shortP = shortC + frontSign * (halfShort - 0.14f);
                p = alongX ? new Vector3(longP, top + 0.002f, shortP) : new Vector3(shortP, top + 0.002f, longP);
            }

            lastTape.transform.position = p;
            float yaw = alongX ? 0f : 90f;
            lastTape.transform.rotation = Quaternion.Euler(0f, yaw + 12f * endSign, 0f);
        }

        /// <summary>Nothing else (cup, notebook, papers, radio) on the desk within the tape's footprint.</summary>
        private bool IsClear(Vector3 p, Bounds desk)
        {
            var spot = new Bounds(p + Vector3.up * 0.03f, new Vector3(0.18f, 0.05f, 0.18f));
            foreach (Renderer r in FindObjectsByType<Renderer>())
            {
                if (r.transform.IsChildOf(lastTape.transform) || r is ParticleSystemRenderer) continue;
                Bounds b = r.bounds;
                if (b.size.x * b.size.z >= desk.size.x * desk.size.z * 0.8f) continue;   // the desk itself, the floor, walls
                if (b.size.y > 2.5f) continue;
                if (b.Intersects(spot)) return false;
            }
            return true;
        }

        private static bool RenderBounds(GameObject go, out Bounds b)
        {
            b = default; bool any = false;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
            {
                if (r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any;
        }

        private void Pulse()
        {
            if (_glow == null) return;
            if (_lastTapeComp != null && _lastTapeComp.Taken) { Destroy(_glow.gameObject); _glow = null; return; }
            _glow.intensity = 0.5f + 0.45f * (0.5f + 0.5f * Mathf.Sin(Time.time * 3f));
        }

        /// <summary>Put the last tape on the desk now (also used by the TSF/A4 test menu).</summary>
        public void Reveal()
        {
            if (_shown || lastTape == null) return;
            _shown = true;
            lastTape.SetActive(true);
            PutOnDeskTop();
            if (hud != null) hud.ShowMessage("A cassette is lying on the control room desk, under the lamp. It wasn't there before.", 7f);
        }
    }
}
