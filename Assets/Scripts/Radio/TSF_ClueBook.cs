using System;
using System.Collections.Generic;

namespace TSF.Radio
{
    /// <summary>One journal entry, earned by hearing a transmission to the end.</summary>
    public sealed class TSF_ClueEntry
    {
        public readonly string Id;
        public readonly string Title;
        public readonly string Summary;
        public readonly string Fragment;

        public TSF_ClueEntry(string id, string title, string summary, string fragment)
        {
            Id = id;
            Title = title;
            Summary = summary;
            Fragment = fragment;
        }
    }

    /// <summary>Pure-logic journal: entries in the order they were earned, no duplicates.</summary>
    public sealed class TSF_ClueBook
    {
        private readonly List<TSF_ClueEntry> _entries = new List<TSF_ClueEntry>();

        public event Action<TSF_ClueEntry> Added;

        public int Count => _entries.Count;
        public IReadOnlyList<TSF_ClueEntry> Entries => _entries;

        public bool Contains(string id)
        {
            for (int i = 0; i < _entries.Count; i++)
            {
                if (_entries[i].Id == id) return true;
            }
            return false;
        }

        /// <summary>Returns true if the entry was new; false for null, no id, or a duplicate.</summary>
        public bool Add(TSF_ClueEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.Id) || Contains(entry.Id)) return false;

            _entries.Add(entry);
            Added?.Invoke(entry);
            return true;
        }
    }
}
