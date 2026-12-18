using System;
using System.Collections.Generic;
using UnityEngine;

namespace TSF.Radio
{
    /// <summary>One subtitle line of a transmission and how long it stays on screen.</summary>
    [Serializable]
    public struct TSF_TransmissionLine
    {
        [TextArea(1, 4)] public string text;
        [Min(0.1f)] public float seconds;

        public TSF_TransmissionLine(string text, float seconds)
        {
            this.text = text;
            this.seconds = seconds;
        }
    }

    /// <summary>
    /// One radio transmission as an editable data asset: where it sits on the dial, what it says
    /// (subtitle lines), and the journal entry it earns once it has been heard to the end.
    /// Edit these in the Inspector to replace the placeholder writing.
    /// </summary>
    [CreateAssetMenu(fileName = "Transmission", menuName = "TSF/Radio/Transmission")]
    public sealed class TSF_Transmission : ScriptableObject
    {
        public const float MinLineSeconds = 0.1f;

        [SerializeField] private string id = "signal_x";
        [SerializeField] private string title = "Untitled transmission";
        [SerializeField, Range(TSF_RadioTuner.MinFrequencyTenths, TSF_RadioTuner.MaxFrequencyTenths)]
        private int frequencyTenths = 913;
        [SerializeField] private TSF_TransmissionLine[] lines = new TSF_TransmissionLine[0];

        [Header("Journal entry")]
        [SerializeField, TextArea(2, 5)] private string clueSummary = "";
        [Tooltip("The piece of the final transmitter sequence this message gives (used by the endgame puzzle later).")]
        [SerializeField] private string clueFragment = "";

        public string Id => id;
        public string Title => title;
        public int FrequencyTenths => frequencyTenths;
        public float FrequencyMHz => frequencyTenths / 10f;
        public IReadOnlyList<TSF_TransmissionLine> Lines => lines;
        public string ClueSummary => clueSummary;
        public string ClueFragment => clueFragment;

        public float TotalSeconds
        {
            get
            {
                float total = 0f;
                for (int i = 0; i < lines.Length; i++) total += Mathf.Max(MinLineSeconds, lines[i].seconds);
                return total;
            }
        }

        /// <summary>Fill the asset from code (used by the scene builder and by tests).</summary>
        public void Configure(
            string newId, string newTitle, int newFrequencyTenths,
            TSF_TransmissionLine[] newLines, string newClueSummary, string newClueFragment)
        {
            id = newId;
            title = newTitle;
            frequencyTenths = newFrequencyTenths;
            lines = newLines ?? new TSF_TransmissionLine[0];
            clueSummary = newClueSummary ?? "";
            clueFragment = newClueFragment ?? "";
        }
    }
}
