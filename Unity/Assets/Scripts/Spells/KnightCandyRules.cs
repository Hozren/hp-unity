using System;
using System.Collections.Generic;
using System.Globalization;

namespace Hp2.Spells
{
    // Pure rules for the guaranteed candy drop from Knightspawn.
    // Kept free of UnityEngine so they can be covered by ordinary unit tests.
    internal static class KnightCandyRules
    {
        internal const string FallbackCandy = "Jellybean";
        internal const int MaxCollectedSkips = 100000;

        internal static string[] EnsureAtLeastOneCandy(string[] planned, Func<string, bool> isCandy)
        {
            if (planned != null && isCandy != null)
                foreach (string item in planned)
                    if (!string.IsNullOrEmpty(item) && isCandy(item)) return planned;
            var result = planned != null ? new List<string>(planned) : new List<string>();
            result.Add(FallbackCandy);
            return result.ToArray();
        }

        internal static bool TryNextAvailableId(string spawner, int startSerial,
            Func<string, bool> collected, out string id, out int nextSerial)
        {
            int serial = Math.Max(0, startSerial);
            for (int skips = 0; skips <= MaxCollectedSkips; skips++)
            {
                string candidate = spawner + "/" + serial.ToString(CultureInfo.InvariantCulture);
                serial++;
                if (collected != null && collected(candidate)) continue;
                id = candidate;
                nextSerial = serial;
                return true;
            }
            id = null;
            nextSerial = serial;
            return false;
        }

        // Only for a new release. Keep the last slot numeric for ChestLootForDrop
        // and keep retries separate from the chest's numbered cooldown cycles.
        internal static string FreshDropId(string id, Func<string, bool> collected)
        {
            if (!collected(id)) return id;
            int split = id.LastIndexOf('/');
            string prefix = id.Substring(0, split) + "/retry";
            string slot = id.Substring(split);
            for (int retry = 1; ; retry++)
            {
                string candidate = prefix + retry.ToString(CultureInfo.InvariantCulture) + slot;
                if (!collected(candidate)) return candidate;
            }
        }

        internal static bool NeedsFallback(int physicalCandySpawned) => physicalCandySpawned <= 0;

        internal static int GuaranteedCandyCount(int physicalCandySpawned, int fallbackCandy) =>
            physicalCandySpawned > 0 ? physicalCandySpawned : Math.Max(0, fallbackCandy);
    }
}
