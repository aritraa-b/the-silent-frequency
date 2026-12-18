using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Sets the game's fonts and applies the saved settings in chapters that have no main menu (Chapter 1's menu does
    /// this itself), so the pause menu, HUD and cards look the same in every chapter.
    /// </summary>
    public sealed class TSF_UIFonts : MonoBehaviour
    {
        [SerializeField] private Font titleFont, monoFont, monoBoldFont, bodyFont;

        public void Configure(Font title, Font mono, Font monoBold, Font body)
        {
            titleFont = title; monoFont = mono; monoBoldFont = monoBold; bodyFont = body;
        }

        private void Awake()
        {
            TSF_UIStyle.SetFonts(titleFont, monoFont, monoBoldFont, bodyFont);
            TSF_GameSettings.Load();
        }

        private void Start() { TSF_GameSettings.Apply(); }
    }
}
