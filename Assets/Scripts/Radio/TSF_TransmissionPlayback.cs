using System;
using System.Collections.Generic;

namespace TSF.Radio
{
    /// <summary>
    /// Pure-logic subtitle timeline for one transmission: which line is showing and when it is
    /// finished. Driven by Tick(deltaTime). Completed fires once, when the last line ends.
    /// </summary>
    public sealed class TSF_TransmissionPlayback
    {
        private TSF_Transmission _transmission;
        private IReadOnlyList<TSF_TransmissionLine> _lines;
        private int _lineIndex;
        private float _elapsedInLine;
        private bool _complete;

        public event Action<TSF_Transmission> Completed;

        public TSF_Transmission Current => _transmission;
        public bool IsPlaying => _transmission != null && !_complete;
        public bool IsComplete => _complete;
        public int LineIndex => _lineIndex;
        public string CurrentText => IsPlaying ? _lines[_lineIndex].text : "";

        public void Start(TSF_Transmission transmission)
        {
            Stop();
            if (transmission == null) return;

            _transmission = transmission;
            _lines = transmission.Lines;
            if (_lines.Count == 0) Finish();
        }

        public void Stop()
        {
            _transmission = null;
            _lines = null;
            _lineIndex = 0;
            _elapsedInLine = 0f;
            _complete = false;
        }

        public void Tick(float deltaTime)
        {
            if (!IsPlaying || deltaTime <= 0f) return;

            _elapsedInLine += deltaTime;
            while (_elapsedInLine >= LineSeconds(_lineIndex))
            {
                _elapsedInLine -= LineSeconds(_lineIndex);
                _lineIndex++;
                if (_lineIndex >= _lines.Count)
                {
                    Finish();
                    return;
                }
            }
        }

        private float LineSeconds(int index)
        {
            float s = _lines[index].seconds;
            return s < TSF_Transmission.MinLineSeconds ? TSF_Transmission.MinLineSeconds : s;
        }

        private void Finish()
        {
            _complete = true;
            Completed?.Invoke(_transmission);
        }
    }
}
