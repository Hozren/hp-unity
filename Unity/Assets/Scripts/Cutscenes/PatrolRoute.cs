using System;
using System.Collections.Generic;

namespace Hp2.Cutscenes
{
    internal static class PatrolRoute
    {
        // HChar.CanSeeHarry uses a horizontal facing test but a 3D watch radius.
        internal static bool CanSpot(bool disguised, float distance, float range, float dot) =>
            !disguised && distance <= range && dot >= -.7f;

        // HPawn.patrol.startup saves the first navigation point on entering patrol.
        internal static bool HasStart(string state, string point) =>
            string.Equals(state, "patrol", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrEmpty(point) && !string.Equals(point, "None", StringComparison.OrdinalIgnoreCase);

        internal static List<T> Follow<T>(T point, Dictionary<string,T> points,
            Func<T,string> next, out int loopAt) where T : class
        {
            var route = new List<T>();
            var visits = new Dictionary<T,int>();
            loopAt = -1;
            while (point != null)
            {
                if (visits.TryGetValue(point, out int index)) { loopAt = index; break; }
                visits.Add(point, route.Count);
                route.Add(point);
                string name = next(point);
                if (string.IsNullOrEmpty(name) || !points.TryGetValue(name, out point)) break;
            }
            return route;
        }
    }
}
