namespace Hp2.Spells
{
    internal static class TentaculaRules
    {
        internal static int[] Sockets(int count) => count switch
        {
            0 => System.Array.Empty<int>(),
            2 => new[] { 0, 4 },
            3 => new[] { 0, 3, 5 },
            >= 4 => new[] { 0, 2, 4, 6 },
            _ => new[] { 0 }
        };

        internal static float Yaw(int socket) => -45f * socket;
    }
}
