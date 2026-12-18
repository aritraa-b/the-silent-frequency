using System;
using System.Collections.Generic;
using UnityEngine;

namespace TSF.Audio
{
    /// <summary>One recorded radio line: what triggers it (key), who speaks, the subtitle and the clip.</summary>
    [Serializable]
    public sealed class TSF_VoiceLine
    {
        public string id;
        public string key;
        public string speaker;
        public string subtitle;
        public AudioClip clip;
    }

    /// <summary>All the radio voice-over in the game, found by id or by key (the text that triggers the line).</summary>
    [CreateAssetMenu(menuName = "TSF/Voice Bank")]
    public sealed class TSF_VoiceBank : ScriptableObject
    {
        [SerializeField] private List<TSF_VoiceLine> lines = new List<TSF_VoiceLine>();

        public IReadOnlyList<TSF_VoiceLine> Lines => lines;

        public void SetLines(List<TSF_VoiceLine> newLines) { lines = newLines ?? new List<TSF_VoiceLine>(); }

        public TSF_VoiceLine Find(string keyOrId)
        {
            if (string.IsNullOrEmpty(keyOrId)) return null;
            foreach (TSF_VoiceLine l in lines)
                if (l != null && (l.key == keyOrId || l.id == keyOrId)) return l;
            return null;
        }
    }
}
