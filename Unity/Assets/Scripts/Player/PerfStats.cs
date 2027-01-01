using UnityEngine;
namespace Hp2.Player
{
    internal static class PerfStats
    {
        static int seen;
        internal static void Reset() => seen=0;
        internal static void Hit(PlayerSettings.Feature feature)
        {
            int flag=1<<(int)feature;
            if((seen&flag)!=0) return;
            seen|=flag;
            Debug.Log("PERF used="+feature);
        }
    }
}
