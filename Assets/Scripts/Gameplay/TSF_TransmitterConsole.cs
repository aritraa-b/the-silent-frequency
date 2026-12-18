using TSF.Interaction;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Goes on the console's SEND button (the rightmost, button 6, which is also a TSF_PushButton).
    /// Pressing it opens the transmitter keypad, if the station has power.
    /// </summary>
    public sealed class TSF_TransmitterConsole : MonoBehaviour
    {
        [SerializeField] private TSF_PowerGrid grid;
        [SerializeField] private TSF_GameHud hud;
        [SerializeField] private TSF_EndingSequence ending;

        private TSF_PushButton _button;

        public void Configure(TSF_PowerGrid powerGrid, TSF_GameHud gameHud, TSF_EndingSequence endingSequence)
        {
            grid = powerGrid;
            hud = gameHud;
            ending = endingSequence;
        }

        private void OnEnable()
        {
            _button = GetComponent<TSF_PushButton>();
            if (_button != null) _button.Pressed += OnPressed;
        }

        private void OnDisable()
        {
            if (_button != null) _button.Pressed -= OnPressed;
        }

        /// <summary>The SEND button was pressed.</summary>
        public void OnPressed()
        {
            if (ending == null) return;

            if (grid == null || !grid.MainPower)
            {
                if (hud != null) hud.ShowMessage("The transmitter has no power.");
                return;
            }

            if (ending.State == TSF_EndingSequence.EndingState.Waiting) ending.OpenKeypad();
            else if (hud != null) hud.ShowMessage("The transmitter is already sending.");
        }
    }
}
