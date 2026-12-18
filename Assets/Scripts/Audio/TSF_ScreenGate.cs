namespace TSF.Audio
{
    /// <summary>
    /// Shared screen state for every on-screen (IMGUI) drawer: while a menu owns the screen (main menu, pause menu), the
    /// game's HUD, prompts, subtitles and notes stay hidden. Lives in TSF.Audio because every UI assembly references it.
    /// </summary>
    public static class TSF_ScreenGate
    {
        /// <summary>True while the main menu or the pause menu is open.</summary>
        public static bool HideGameUi;

        /// <summary>Player setting: show the radio voice-over subtitles.</summary>
        public static bool SubtitlesEnabled = true;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() { HideGameUi = false; }
    }
}
