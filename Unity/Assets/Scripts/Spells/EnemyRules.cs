using System;

namespace Hp2.Spells
{
    internal static class EnemyRules
    {
        internal static int Damage(int raw, float multiplier, float minimum, bool suppress) =>
            suppress ? 0 : (int)Math.Max(raw * (multiplier > 0 ? multiplier : 1f), minimum);

        internal static int SwordDamage(float regional, bool blind, int difficulty)
        {
            int damage = (int)regional;
            if (blind) damage /= 2;
            return (int)(damage * (difficulty == 2 ? .5f : difficulty == 1 ? .75f : 1f));
        }

        internal static bool BiteInReach(float squaredDistance, float reach, bool captured) =>
            !captured && squaredDistance <= reach * reach;

        internal static bool WithinSight(float squaredDistance, float radius) =>
            radius > 0 && squaredDistance < radius * radius;
    }
}
