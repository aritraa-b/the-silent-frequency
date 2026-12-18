namespace TSF.Radio
{
    /// <summary>
    /// A transmission's position on the dial. Frequencies are stored in tenths of a MHz
    /// (913 = 91.3 MHz) so comparisons are exact and never suffer float rounding.
    /// </summary>
    public readonly struct TSF_RadioSignal
    {
        public readonly string Id;
        public readonly int FrequencyTenths;

        public TSF_RadioSignal(string id, int frequencyTenths)
        {
            Id = id;
            FrequencyTenths = frequencyTenths;
        }

        public float FrequencyMHz => FrequencyTenths / 10f;
    }
}
