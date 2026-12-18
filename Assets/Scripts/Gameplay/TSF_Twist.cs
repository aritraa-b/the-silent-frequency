using TSF.Audio;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Act 4 "The Twist": once per run, Dispatch speaks and its voice slips into the Tower's. Played after the
    /// crew's last tape, or when the player opens the transmitter keypad if they never played that tape.
    /// </summary>
    public static class TSF_Twist
    {
        public const string LineId = "twist_dispatch";
        public static bool Slipped { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Slipped = false; }

        public static void Slip()
        {
            if (Slipped) return;
            var vo = TSF_VoiceOver.Instance;
            if (vo == null || !vo.Say(LineId)) return;
            Slipped = true;
        }
    }
}
