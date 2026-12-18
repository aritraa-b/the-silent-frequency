using System.IO;
using TSF.Interaction;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>
    /// Review shots for checking visual work without playing: renders close-ups to &lt;project&gt;/Review/*.png with a
    /// temporary camera and lamp. Breaker levers are posed like TSF_Lever does (base rotation * angle about its pivot
    /// axis) and restored afterwards; nothing in the scene is saved.
    /// </summary>
    public static class TSF_ReviewCaptures
    {
        private static string Out => Path.Combine(Directory.GetCurrentDirectory(), "Review");

        private static Bounds BoundsOf(GameObject g)
        {
            var rs = g.GetComponentsInChildren<Renderer>();
            Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(g.transform.position, Vector3.one * 0.5f);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        private static void Shot(string file, Vector3 eye, Vector3 target, float fov = 45f, float lamp = 2.5f)
        {
            var camGo = new GameObject("TSF_ReviewCam");
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = fov; cam.nearClipPlane = 0.02f; cam.farClipPlane = 200f;
            camGo.transform.position = eye; camGo.transform.LookAt(target);
            var lightGo = new GameObject("TSF_ReviewLamp");
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Spot; l.range = 8f; l.spotAngle = 70f; l.intensity = lamp; l.color = new Color(1f, 0.93f, 0.82f);
            lightGo.transform.position = eye + camGo.transform.right * 0.15f; lightGo.transform.rotation = camGo.transform.rotation;
            var rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 800, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 800), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            Directory.CreateDirectory(Out);
            File.WriteAllBytes(Path.Combine(Out, file), tex.EncodeToPNG());
            Object.DestroyImmediate(tex); rt.Release(); Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camGo); Object.DestroyImmediate(lightGo);
        }

        private static void PoseLevers(bool[] on)
        {
            for (int i = 1; i <= 6; i++)
            {
                var sw = GameObject.Find("TSF_Prop_BreakerPanel_Switch_" + i);
                var lever = sw != null ? sw.GetComponent<TSF_Lever>() : null;
                if (lever == null) continue;
                var so = new SerializedObject(lever);
                var axisProp = so.FindProperty("localPivotAxis");
                Vector3 axis = axisProp != null && axisProp.vector3Value.sqrMagnitude > 1e-6f ? axisProp.vector3Value.normalized : Vector3.right;
                sw.transform.localRotation = sw.transform.localRotation * Quaternion.AngleAxis(on[i - 1] ? lever.OnAngle : lever.OffAngle, axis);
            }
        }

        [MenuItem("TSF/Review/Capture Lever And Console Shots")]
        public static void CaptureLeversAndConsole()
        {
            if (EditorApplication.isPlaying) { Debug.LogWarning("[TSF Review] Stop Play mode first."); return; }
            var saved = new Quaternion[7];
            for (int i = 1; i <= 6; i++) { var sw = GameObject.Find("TSF_Prop_BreakerPanel_Switch_" + i); if (sw != null) saved[i] = sw.transform.localRotation; }
            try
            {
                var s1 = GameObject.Find("TSF_Prop_BreakerPanel_Switch_1");
                var s6 = GameObject.Find("TSF_Prop_BreakerPanel_Switch_6");
                if (s1 != null && s6 != null)
                {
                    Bounds b = new Bounds((s1.transform.position + s6.transform.position) * 0.5f, new Vector3(0.6f, 0.4f, 0.1f));
                    int kids = 0; for (int i = 1; i <= 6; i++) { var sw = GameObject.Find("TSF_Prop_BreakerPanel_Switch_" + i); if (sw != null && sw.transform.Find("Real_Breaker_Toggle_" + i) != null) kids++; }
                    Debug.Log("[TSF Review] breaker toggles mounted on their switches: " + kids + "/6");
                    Vector3 front = Vector3.forward;             // the panel faces +Z
                    Vector3 eye = b.center + front * 0.75f + Vector3.up * 0.12f + Vector3.left * 0.1f;
                    PoseLevers(new[] { false, false, false, false, false, false });
                    Shot("lever_all_off.png", eye, b.center);
                    for (int i = 1; i <= 6; i++) { var sw = GameObject.Find("TSF_Prop_BreakerPanel_Switch_" + i); if (sw != null) sw.transform.localRotation = saved[i]; }
                    PoseLevers(new[] { true, false, true, true, false, true });
                    Shot("lever_code_1on_2off_3on_4on_5off_6on.png", eye, b.center);
                    Vector3 side = b.center + front * 0.55f + Vector3.right * 0.55f + Vector3.up * 0.1f;
                    Shot("lever_side_view.png", side, b.center + Vector3.down * 0.06f);
                }
                var console = GameObject.Find("TSF_Prop_RadioConsole");
                if (console != null)
                {
                    Bounds c = BoundsOf(console);
                    // look from the room side: try both sides along the console's thin axis and keep the one with more open space
                    Vector3 thin = c.size.x < c.size.z ? Vector3.right : Vector3.forward;
                    Vector3 eyeA = c.center + thin * 1.4f + Vector3.up * 0.7f, eyeB = c.center - thin * 1.4f + Vector3.up * 0.7f;
                    Vector3 eye = Physics.Linecast(c.center + Vector3.up * 0.5f, eyeA) ? eyeB : eyeA;
                    Shot("console.png", eye, c.center + Vector3.up * 0.1f, 50f);
                }
            }
            finally
            {
                for (int i = 1; i <= 6; i++) { var sw = GameObject.Find("TSF_Prop_BreakerPanel_Switch_" + i); if (sw != null) sw.transform.localRotation = saved[i]; }
            }
            Debug.Log("[TSF Review] Shots written to " + Out);
        }
    }
}
