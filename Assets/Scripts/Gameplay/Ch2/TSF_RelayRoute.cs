using System;
using UnityEngine;

namespace TSF.Gameplay
{
    /// <summary>
    /// Chapter 2: the relay route the player is rebuilding. The patch panel has 6 inputs and 6 outputs; each of the
    /// crew's three repeater beacons holds two of the six connections. Found beacons are remembered here for the
    /// direction finder, the journal and (next step) the patch panel's check.
    /// </summary>
    public static class TSF_RelayRoute
    {
        /// <summary>Output jack (1-6) for each input jack (index 0 = input 1).</summary>
        public static readonly int[] Route = { 4, 6, 1, 5, 2, 3 };
        public const int BeaconCount = 3;

        private static readonly bool[] Found = new bool[BeaconCount];

        /// <summary>A beacon was found: its index (0-2) and where it was.</summary>
        public static event Action<int, Vector3> BeaconFound;

        public static bool IsFound(int beacon) => beacon >= 0 && beacon < BeaconCount && Found[beacon];

        public static int FoundCount
        {
            get { int n = 0; foreach (bool f in Found) if (f) n++; return n; }
        }

        public static bool AllFound => FoundCount == BeaconCount;

        /// <summary>The two inputs (1-6) a beacon carries: beacon 0 → inputs 1 and 2, beacon 1 → 3 and 4, beacon 2 → 5 and 6.</summary>
        public static string CodeText(int beacon)
        {
            int a = beacon * 2, b = a + 1;
            return "IN " + (a + 1) + " to OUT " + Route[a] + ",  IN " + (b + 1) + " to OUT " + Route[b];
        }

        public static void MarkFound(int beacon, Vector3 where)
        {
            if (beacon < 0 || beacon >= BeaconCount || Found[beacon]) return;
            Found[beacon] = true;
            BeaconFound?.Invoke(beacon, where);
        }

        /// <summary>Forget every beacon (a fresh start or a chapter restart; the direction finder calls it when the scene loads).</summary>
        public static void ResetAll() { for (int i = 0; i < BeaconCount; i++) Found[i] = false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            for (int i = 0; i < BeaconCount; i++) Found[i] = false;
            BeaconFound = null;
        }
    }
}
