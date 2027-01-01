using System.Text.Json;
using UnityEngine;
using Hp2.Actors;
using Hp2.Packages;

// Only the engine and map inputs are simulated. The linked component owns all marker state.
namespace UnityEngine
{
    internal class Object
    {
        public static implicit operator bool(Object value) => value != null;
    }
    internal class MonoBehaviour : Object
    {
        public Transform transform = new();
        public T[] GetComponentsInChildren<T>(bool inactive) => [];
    }
    internal class Transform
    {
        public GameObject gameObject = new();
        public Vector3 position => default;
        public Vector3 TransformPoint(Vector3 point) => point;
        public T GetComponentInChildren<T>(bool inactive) => default;
    }
    internal class GameObject
    {
        public MonoBehaviour Component;
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            var component = new T();
            Component = component;
            return component;
        }
    }
    internal readonly record struct Vector3(float x)
    {
        public float sqrMagnitude => x * x;
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x);
    }
    internal class CharacterController : MonoBehaviour
    {
        public bool enabled = true;
        public Vector3 center;
        public float radius = 1, height = 2;
    }
    internal class AudioListener : MonoBehaviour { public bool isActiveAndEnabled => true; }
    internal static class Debug { public static void Log(string message) { } }
    internal static class JsonUtility
    {
        private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };
        public static string ToJson<T>(T data) => JsonSerializer.Serialize(data, Options);
        public static T FromJson<T>(string data) => JsonSerializer.Deserialize<T>(data, Options);
    }
}

namespace Hp2.Player
{
    internal interface IMapCheckpoint { string CaptureCheckpoint(); void RestoreCheckpoint(string data); }
    internal static class CampaignPauseMenu { public static bool DebugOpen => false; }
}
namespace Hp2.Music
{
    internal class MapSoundEffects : UnityEngine.Object
    {
        public int Calls;
        public int PlaySpatial(Vector3 position, string sound, float radius, float gain) => ++Calls;
    }
}
namespace Hp2.Packages
{
    internal record UnrealPackage(params ActorProperties[] Actors)
    {
        public string ClassName(ActorProperties actor) => actor.Kind;
    }
    internal static class LevelActors
    {
        public static ActorProperties[] InLevel(UnrealPackage map) => map.Actors;
    }
    internal static class TaggedDefaults
    {
        public static bool TryBool(UnrealPackage map, ActorProperties actor, string key, out bool touch)
        {
            touch = actor.Touch;
            return true;
        }
    }
}
namespace Hp2.Actors
{
    internal record ActorProperties(string Name, string Tag, string Kind = "SecretAreaMarker",
        bool Present = true, bool Touch = true)
    {
        public bool PresentIn(string state) => Present;
        public bool HasCollisionRadiusOverride => false;
        public bool HasCollisionHeightOverride => false;
        public float CollisionRadius, CollisionHeight;
        public bool CollideActors => true;
        public Vector3 Position { get; init; }
        public static ActorProperties Read(UnrealPackage map, ActorProperties actor) => actor;
    }
    internal static class TriggerVolume
    {
        public static bool Overlaps(ActorProperties actor, Vector3 center, float radius, float height)
            => actor.Position == center;
    }
}
