using System;
using System.Collections.Generic;
using UnityEngine;

namespace TSF.Radio
{
    /// <summary>The transmissions that exist on the dial. Assign one to the TSF_RadioReceiver.</summary>
    [CreateAssetMenu(fileName = "TransmissionSet", menuName = "TSF/Radio/Transmission Set")]
    public sealed class TSF_TransmissionSet : ScriptableObject
    {
        [SerializeField] private TSF_Transmission[] transmissions = new TSF_Transmission[0];

        public int Count => transmissions.Length;
        public IReadOnlyList<TSF_Transmission> Items => transmissions;

        public void Configure(TSF_Transmission[] items)
        {
            transmissions = items ?? new TSF_Transmission[0];
        }

        public TSF_Transmission FindById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < transmissions.Length; i++)
            {
                if (transmissions[i] != null && transmissions[i].Id == id) return transmissions[i];
            }
            return null;
        }

        /// <summary>Check the set is usable: unique ids and frequencies, in range, with at least one line each.</summary>
        public bool Validate(out string error)
        {
            for (int i = 0; i < transmissions.Length; i++)
            {
                TSF_Transmission t = transmissions[i];
                if (t == null) { error = "entry " + i + " is empty (null)"; return false; }
                if (string.IsNullOrEmpty(t.Id)) { error = "entry " + i + " has no id"; return false; }
                if (t.FrequencyTenths < TSF_RadioTuner.MinFrequencyTenths || t.FrequencyTenths > TSF_RadioTuner.MaxFrequencyTenths)
                {
                    error = t.Id + " is outside 88.0 to 108.0 MHz";
                    return false;
                }
                if (t.Lines.Count == 0) { error = t.Id + " has no lines"; return false; }

                for (int j = 0; j < i; j++)
                {
                    TSF_Transmission other = transmissions[j];
                    if (other == null) continue;
                    if (other.Id == t.Id) { error = "duplicate id " + t.Id; return false; }
                    if (other.FrequencyTenths == t.FrequencyTenths) { error = "duplicate frequency for " + t.Id; return false; }
                }
            }

            error = null;
            return true;
        }
    }
}
