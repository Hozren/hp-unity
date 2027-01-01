namespace Hp2.Spells
{
    internal static class GnomeFood
    {
        internal static bool CanSeek(int beans, int limit, bool holding) => !holding && beans < limit;

        internal static bool Touching(float horizontalSquared, float height, float radii, float halfHeights) =>
            horizontalSquared <= radii * radii && System.Math.Abs(height) <= halfHeights;

        // Apply the Unreal per-tick multiplier at a fixed reference rate across render speeds.
        internal static float Scale(float hunger, float seconds) =>
            (float)System.Math.Pow(hunger, 60 * System.Math.Max(0, seconds));
    }
}
