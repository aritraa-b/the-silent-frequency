using UnityEditor;

namespace TSF.Editor
{
    /// <summary>
    /// C1 — the intro/outro cinematics use existing scene objects (TSF_Tower, TSF_Station_Exterior) and the
    /// existing voice-over pipeline, so no scene rebuild is needed for them. This just reloads the voice bank
    /// from Assets/Audio/Voice/TSF_VoiceLines.json so the new intro_*/outro_* lines and recordings are picked up.
    /// </summary>
    public static class TSF_C1_CinematicMenu
    {
        [MenuItem("TSF/C1/Rebuild Voice Bank (pick up Intro Outro lines)")]
        public static void RebuildVoiceBank()
        {
            TSF_U5i_VoiceBuilder.EnsureBank();
        }
    }
}
