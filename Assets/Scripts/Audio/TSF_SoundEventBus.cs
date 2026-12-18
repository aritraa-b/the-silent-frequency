using System;
using System.Collections.Generic;

namespace TSF.Audio
{
    /// <summary>
    /// Zero-allocation static event bus dispatching TSF_SoundEvent notifications to listeners.
    /// </summary>
    public static class TSF_SoundEventBus
    {
        private static readonly List<Action<TSF_SoundEvent>> Listeners = new List<Action<TSF_SoundEvent>>(16);
        private static readonly List<Action<TSF_SoundEvent>> PendingRemovals = new List<Action<TSF_SoundEvent>>(4);
        private static int _dispatchDepth;
        private static bool _clearRequestedDuringDispatch;

        public static int SubscriberCount => Listeners.Count;

        public static void Subscribe(Action<TSF_SoundEvent> handler)
        {
            if (handler == null || Listeners.Contains(handler)) return;
            Listeners.Add(handler);
        }

        public static void Unsubscribe(Action<TSF_SoundEvent> handler)
        {
            if (handler == null) return;
            if (_dispatchDepth > 0)
            {
                if (!PendingRemovals.Contains(handler))
                    PendingRemovals.Add(handler);
                return;
            }
            Listeners.Remove(handler);
        }

        public static void Clear()
        {
            if (_dispatchDepth > 0)
            {
                _clearRequestedDuringDispatch = true;
                return;
            }
            Listeners.Clear();
            PendingRemovals.Clear();
        }

        public static void Raise(in TSF_SoundEvent soundEvent)
        {
            int count = Listeners.Count;
            if (count == 0) return;

            _dispatchDepth++;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    Action<TSF_SoundEvent> handler = Listeners[i];
                    if (handler != null)
                        handler.Invoke(soundEvent);
                }
            }
            finally
            {
                _dispatchDepth--;
                if (_dispatchDepth == 0)
                {
                    if (_clearRequestedDuringDispatch)
                    {
                        Listeners.Clear();
                        PendingRemovals.Clear();
                        _clearRequestedDuringDispatch = false;
                    }
                    else if (PendingRemovals.Count > 0)
                    {
                        for (int i = 0; i < PendingRemovals.Count; i++)
                            Listeners.Remove(PendingRemovals[i]);
                        PendingRemovals.Clear();
                    }
                }
            }
        }
    }
}
