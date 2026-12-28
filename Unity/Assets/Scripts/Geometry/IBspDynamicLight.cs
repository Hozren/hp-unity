using UnityEngine;

namespace Hp2.Geometry
{
    // A runtime light that is not serialized in the map's static LightActors list.
    // Position is in scene-local metres; Radius uses the native 25-UU light units.
    public interface IBspDynamicLight
    {
        Vector3 Position { get; }
        float Radius { get; }
        byte Brightness { get; }
        byte FullBrightness { get; }
        byte Hue { get; }
        byte Saturation { get; }
        float LightRadiusInner { get; }
    }
}
