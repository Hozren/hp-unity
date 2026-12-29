using System;
using System.Globalization;

namespace Hp2.Spells
{
    // Shared settings for respawning bean rewards from chests and knight spawners.
    // HP2_CANDY_COOLDOWN is an optional verification/tuning override in seconds.
    internal static class CandyRegeneration
    {
        private const float DefaultCooldownSeconds = 60f;
        private static readonly float cooldownSeconds = ReadCooldown();

        internal static float CooldownSeconds => cooldownSeconds;
        internal static DateTime NowUtc => DateTime.UtcNow;

        internal static string Key(string mapName, string sourceName) => mapName + "/" + sourceName;

        internal static DateTime ReadyAt(long ticksUtc) =>
            ticksUtc > 0 ? new DateTime(ticksUtc, DateTimeKind.Utc) : DateTime.MinValue;

        internal static long Ticks(DateTime utc) =>
            (utc.Kind == DateTimeKind.Utc ? utc : utc.ToUniversalTime()).Ticks;

        private static float ReadCooldown()
        {
            string raw = Environment.GetEnvironmentVariable("HP2_CANDY_COOLDOWN");
            if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) &&
                value > 0f && !float.IsInfinity(value))
                return value;
            return DefaultCooldownSeconds;
        }
    }
}
