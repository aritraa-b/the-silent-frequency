using System.Text;

namespace TSF.Gameplay
{
    /// <summary>Pure logic of the transmitter keypad: the digits typed so far and the check against the code.</summary>
    public sealed class TSF_TransmitterCode
    {
        public enum Result { Incomplete, Wrong, Correct }

        private readonly string _code;
        private readonly StringBuilder _entry = new StringBuilder();

        public TSF_TransmitterCode(string code)
        {
            _code = string.IsNullOrEmpty(code) ? "0" : code;
        }

        public int Length => _code.Length;
        public string Entry => _entry.ToString();
        public int Attempts { get; private set; }

        /// <summary>Add a digit 0-9. False if the entry is already full or the digit is out of range.</summary>
        public bool Append(int digit)
        {
            if (digit < 0 || digit > 9 || _entry.Length >= _code.Length) return false;
            _entry.Append((char)('0' + digit));
            return true;
        }

        public void Backspace()
        {
            if (_entry.Length > 0) _entry.Length--;
        }

        public void Clear()
        {
            _entry.Length = 0;
        }

        /// <summary>Check the entry. Incomplete until all digits are typed; a wrong entry counts an attempt and clears.</summary>
        public Result Submit()
        {
            if (_entry.Length < _code.Length) return Result.Incomplete;
            Attempts++;
            bool ok = _entry.ToString() == _code;
            if (!ok) Clear();
            return ok ? Result.Correct : Result.Wrong;
        }

        /// <summary>The entry for display, padded with underscores, e.g. "7 _ _".</summary>
        public string Display()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _code.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(i < _entry.Length ? _entry[i] : '_');
            }
            return sb.ToString();
        }
    }
}
