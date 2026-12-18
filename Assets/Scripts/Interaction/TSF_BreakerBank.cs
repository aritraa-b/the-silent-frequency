using System;
using UnityEngine;

namespace TSF.Interaction
{
    /// <summary>
    /// Aggregates 6 TSF_Lever components into a readable bool[6] state array and OnStateChanged event.
    /// Contains zero power/generator puzzle logic (deferred to U3).
    /// </summary>
    public sealed class TSF_BreakerBank : MonoBehaviour
    {
        public const int LeverCount = 6;

        [SerializeField] private TSF_Lever[] levers = new TSF_Lever[LeverCount];

        private readonly bool[] _states = new bool[LeverCount];
        private readonly bool[] _notifyCopy = new bool[LeverCount];

        public int Count => levers != null ? levers.Length : 0;

        public event Action<bool[]> OnStateChanged;

        public void ConfigureLevers(TSF_Lever[] orderedLevers)
        {
            UnsubscribeAll();
            levers = orderedLevers ?? new TSF_Lever[0];
            SyncFromLevers();
            SubscribeAll();
        }

        public bool GetState(int index)
        {
            if (index < 0 || index >= _states.Length) return false;
            return _states[index];
        }

        public bool[] GetStatesSnapshot()
        {
            var copy = new bool[LeverCount];
            CopyStates(copy);
            return copy;
        }

        public void CopyStates(bool[] destination)
        {
            if (destination == null) return;
            int n = Mathf.Min(destination.Length, _states.Length);
            for (int i = 0; i < n; i++) destination[i] = _states[i];
        }

        private void Awake()
        {
            SyncFromLevers();
        }

        private void OnEnable()
        {
            SyncFromLevers();
            SubscribeAll();
        }

        private void OnDisable()
        {
            UnsubscribeAll();
        }

        private void SubscribeAll()
        {
            if (levers == null) return;
            for (int i = 0; i < levers.Length; i++)
            {
                if (levers[i] == null) continue;
                levers[i].OnStateChanged -= HandleLeverChanged;
                levers[i].OnStateChanged += HandleLeverChanged;
            }
        }

        private void UnsubscribeAll()
        {
            if (levers == null) return;
            for (int i = 0; i < levers.Length; i++)
            {
                if (levers[i] != null) levers[i].OnStateChanged -= HandleLeverChanged;
            }
        }

        private void SyncFromLevers()
        {
            if (levers == null) return;
            int n = Mathf.Min(LeverCount, levers.Length);
            for (int i = 0; i < n; i++)
            {
                _states[i] = levers[i] != null && levers[i].IsOn;
            }
        }

        private void HandleLeverChanged(TSF_Lever lever, bool state)
        {
            if (levers == null) return;
            for (int i = 0; i < Mathf.Min(LeverCount, levers.Length); i++)
            {
                if (levers[i] == lever)
                {
                    _states[i] = state;
                }
            }
            Array.Copy(_states, _notifyCopy, LeverCount);
            OnStateChanged?.Invoke(_notifyCopy);
        }
    }
}
