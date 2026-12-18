namespace TSF.Gameplay
{
    /// <summary>Pure rules for the power puzzle (no scene objects, easy to test).</summary>
    public static class TSF_PowerLogic
    {
        /// <summary>True when every breaker lever matches the required pattern exactly.</summary>
        public static bool PatternMatches(bool[] levers, bool[] pattern)
        {
            if (levers == null || pattern == null || levers.Length != pattern.Length) return false;
            for (int i = 0; i < pattern.Length; i++)
            {
                if (levers[i] != pattern[i]) return false;
            }
            return true;
        }

        /// <summary>Power needs a seated fuse AND the right breaker pattern.</summary>
        public static bool IsPowered(bool fuseInstalled, bool[] levers, bool[] pattern)
        {
            return fuseInstalled && PatternMatches(levers, pattern);
        }
    }
}
