using TSF.Gameplay;
using UnityEditor;
using UnityEngine;

namespace TSF.Editor
{
    /// <summary>Act 4 test shortcut: in Play mode, put the crew's last tape on the control room desk without collecting Hale's logs first.</summary>
    public static class TSF_A4_TestMenu
    {
        [MenuItem("TSF/A4/Test: Reveal Last Tape Now (Play Mode)")]
        public static void Reveal()
        {
            if (!EditorApplication.isPlaying) { Debug.LogWarning("[TSF A4] Enter Play mode first."); return; }
            var gate = Object.FindAnyObjectByType<TSF_LastTapeGate>();
            if (gate == null) { Debug.LogError("[TSF A4] No last-tape gate in the scene: run TSF/A3/Build The Recordings first."); return; }
            gate.Reveal();
            Debug.Log("[TSF A4] Last tape revealed on the control room desk.");
        }
    }
}
