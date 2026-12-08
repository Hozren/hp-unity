using System.Numerics;

sealed record Actor(string Name, string Class, int Reference, int ClassReference,
    Dictionary<(string, int), object> Properties)
{
    internal string String(string key) => Properties.GetValueOrDefault((key, 0)) as string;
    internal string Tag => String("tag") ?? Class;
    internal string AttachTag => String("attachtag");
    internal string State => String("initialstate") ?? "";
    internal bool IsMover => Class.EndsWith("Mover", StringComparison.OrdinalIgnoreCase);
    internal bool Flag(string key) => Properties.GetValueOrDefault((key, 0)) is true;
    internal Vector3 Position => PositionValue("location");
    internal Vector3 PrePivot => PositionValue("prepivot");
    internal int InitialKey => Number("keynum", 0);
    internal int KeyCount => Number("numkeys", 2);
    internal Vector3 KeyPosition(int key) => PositionValue("keypos", key);
    internal Rot KeyRotation(int key) => RotationValue("keyrot", key);

    private int Number(string key, int fallback) => Properties.GetValueOrDefault((key, 0)) switch
    {
        byte b => b,
        int n => n,
        _ => fallback,
    };

    private Vector3 PositionValue(string property, int key = 0) =>
        Properties.GetValueOrDefault((property, key)) is Vec v ? new((float)v.X, (float)v.Y, (float)v.Z) : Vector3.Zero;

    private Rot RotationValue(string property, int key = 0) =>
        Properties.GetValueOrDefault((property, key)) is Rot r ? r : default;

    internal bool HasTravel => Enumerable.Range(0, Math.Clamp(KeyCount, 1, 8)).Any(
        key => KeyPosition(key) != KeyPosition(0) || KeyRotation(key) != KeyRotation(0));

    internal string Motion => Class == "GridMover" ? "grid_push" : HasTravel ? "different_keys" : "same_keys";

    internal string UnityPath
    {
        get
        {
            if (!Present(String("brush"))) return "no_brush";
            if (Class == "GridMover") return "grid_mover";
            if (Class == "ElevatorMover" && InitialKey < 8) return "elevator";
            bool validKeys = KeyCount is >= 2 and <= 8 && InitialKey < KeyCount;
            if (validKeys &&
                ((Class == "LoopMover" && Equal(State, "LoopMove")) ||
                 ((Class is "Mover" or "LoopMover") && (Equal(State, "TriggerToggle") || Equal(State, "TriggerOpenTimed"))) ||
                 (Class == "Mover" && Equal(State, "TriggerControl"))))
                return "toggle_mover";
            if (Class == "Mover" && !Enumerable.Range(0, 8).Any(
                key => KeyPosition(key) != Vector3.Zero || KeyRotation(key) != default))
                return "static_brush";
            return "no_known_brush_loader";
        }
    }

    internal int[] TestedKeys() => Class == "GridMover" || InitialKey == 0 || InitialKey >= 8 ? [0] : [0, InitialKey];

    internal (Vector3 Position, Quaternion Rotation) Pose(int key)
    {
        var placedRotation = RotationValue("rotation");
        if (Class == "GridMover" || UnityPath == "static_brush" ||
            (key == InitialKey && Class == "Mover" && UnityPath == "toggle_mover"))
            return (Position, placedRotation.UnityQuaternion());
        var basePosition = Properties.ContainsKey(("basepos", 0)) ? PositionValue("basepos") : Position - KeyPosition(InitialKey);
        var baseRotation = Properties.ContainsKey(("baserot", 0)) ? RotationValue("baserot") : placedRotation - KeyRotation(InitialKey);
        return (basePosition + KeyPosition(key), (baseRotation + KeyRotation(key)).UnityQuaternion());
    }

    internal static bool Present(string value) => !string.IsNullOrEmpty(value) &&
        !value.Equals("None", StringComparison.OrdinalIgnoreCase);
    internal static bool Equal(string a, string b) => Present(a) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    internal static Vector3 ToUnityAxes(Vector3 value) => new(value.Y, value.Z, value.X);
    internal static Vector3 ToUnityMetres(Vector3 value) => ToUnityAxes(value) * .0254f;
    internal static Vector3 Rotate(Vector3 value, Quaternion rotation)
    {
        var transformed = Vector3.Transform(ToUnityAxes(value), rotation);
        return new(transformed.Z, transformed.X, transformed.Y);
    }
}
