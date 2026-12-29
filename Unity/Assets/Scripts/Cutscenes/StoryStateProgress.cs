using System;

namespace Hp2.Cutscenes
{
    // Number of actual GState transitions in the canonical campaign up to a state.
    // Kept free of UnityEngine so debug state selection and tests can share it.
    internal static class StoryStateProgress
    {
        private static readonly string[] States =
        {
            "GState000", "GState010", "GState020", "GState030", "GState035",
            "GState040", "GState045", "GState050", "GState060", "GState065",
            "GState070", "GState080", "GState090", "GState095", "GState100",
            "GState110", "GState115", "GState120", "GState130", "GState140",
            "GState145", "GState150", "GState160", "GState170", "GState180"
        };

        // GState010 is reached three times on PrivetDrive: 000 -> 010 -> 000 -> 010.
        private static readonly int[] Transitions =
        {
            0, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
            17, 18, 19, 20, 21, 22, 23, 24, 25, 26
        };

        internal static int TransitionsFor(string state)
        {
            if (string.IsNullOrEmpty(state)) return 0;
            int index = Array.FindIndex(States, value =>
                string.Equals(value, state, StringComparison.OrdinalIgnoreCase));
            return index >= 0 ? Transitions[index] : 0;
        }
    }
}
