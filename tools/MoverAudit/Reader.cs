using System.Globalization;
using System.Numerics;
using System.Text;
using Hp2.Packages;
readonly record struct Vec(float X, float Y, float Z);

readonly record struct Rot(int Pitch, int Yaw, int Roll)
{
    internal Vector3 UnityDegrees() => new Vector3(-Pitch, Yaw, -Roll) * (360f / 65536f);

    internal Quaternion UnityQuaternion()
    {
        var angles = new Vector3(-Pitch, Yaw, -Roll) * (MathF.Tau / 65536f);
        return Quaternion.CreateFromYawPitchRoll(angles.Y, angles.X, angles.Z);
    }

    public static Rot operator +(Rot a, Rot b) => new(a.Pitch + b.Pitch, a.Yaw + b.Yaw, a.Roll + b.Roll);
    public static Rot operator -(Rot a, Rot b) => new(a.Pitch - b.Pitch, a.Yaw - b.Yaw, a.Roll - b.Roll);
}

static class Properties
{
    internal static Vec Vector(byte[] bytes) => new(BitConverter.ToSingle(bytes), BitConverter.ToSingle(bytes, 4), BitConverter.ToSingle(bytes, 8));
    internal static Rot Rotation(byte[] bytes) => new(BitConverter.ToInt32(bytes), BitConverter.ToInt32(bytes, 4), BitConverter.ToInt32(bytes, 8));

    internal static Dictionary<(string, int), object> Read(UnrealPackage package, PackageExport actor)
    {
        var properties = new Dictionary<(string, int), object>();
        using var reader = new BinaryReader(new MemoryStream(package.ReadPayload(actor)));
        if ((actor.Flags & 0x02000000) != 0)
        {
            int node = UnrealPackage.Compact(reader);
            UnrealPackage.Compact(reader);
            reader.BaseStream.Position += 12;
            if (node != 0) UnrealPackage.Compact(reader);
        }
        while (true)
        {
            var name = package.Names[UnrealPackage.Compact(reader)].ToLowerInvariant();
            if (name == "none") return properties;
            int info = reader.ReadByte();
            int type = info & 15;
            string structure = type == 10 ? package.Names[UnrealPackage.Compact(reader)].ToLowerInvariant() : null;
            int size = ((info >> 4) & 7) switch
            {
                0 => 1, 1 => 2, 2 => 4, 3 => 12, 4 => 16,
                5 => reader.ReadByte(), 6 => reader.ReadUInt16(), _ => reader.ReadInt32()
            };
            bool flag = (info & 128) != 0;
            int slot = type != 3 && flag ? ArrayIndex(reader) : 0;
            if (type == 3)
            {
                properties[(name, slot)] = flag;
                continue;
            }
            long end = reader.BaseStream.Position + size;
            if (size < 0 || end > reader.BaseStream.Length) throw new InvalidDataException($"{package.Path}:{actor.Name}:{name}");
            object value = type switch
            {
                1 when size == 1 => reader.ReadByte(),
                2 when size == 4 => reader.ReadInt32(),
                4 when size == 4 => reader.ReadSingle(),
                5 or 8 => package.ObjectName(UnrealPackage.Compact(reader)),
                6 => package.Names[UnrealPackage.Compact(reader)],
                10 when size == 12 && structure == "vector" => Vector(reader.ReadBytes(12)),
                11 when size == 12 => Vector(reader.ReadBytes(12)),
                10 when size == 12 && structure == "rotator" => Rotation(reader.ReadBytes(12)),
                12 when size == 12 => Rotation(reader.ReadBytes(12)),
                13 => ReadString(reader, end),
                _ => null
            };
            if (reader.BaseStream.Position > end) throw new InvalidDataException($"{actor.Name}:{name}");
            if (value != null) properties[(name, slot)] = value;
            reader.BaseStream.Position = end;
        }
    }

    private static int ArrayIndex(BinaryReader reader)
    {
        int first = reader.ReadByte();
        if (first < 128) return first;
        if (first < 192) return ((first & 127) << 8) | reader.ReadByte();
        return ((first & 63) << 24) | (reader.ReadByte() << 16) | (reader.ReadByte() << 8) | reader.ReadByte();
    }

    private static string ReadString(BinaryReader reader, long end)
    {
        int chars = UnrealPackage.Compact(reader);
        long bytes = chars < 0 ? -2L * chars : chars;
        if (bytes > end - reader.BaseStream.Position) throw new InvalidDataException("Invalid property string");
        return (chars < 0 ? Encoding.Unicode : Encoding.Latin1).GetString(reader.ReadBytes((int)bytes)).TrimEnd('\0');
    }
}

sealed class Csv : IDisposable
{
    private readonly StreamWriter writer;
    internal int Count { get; private set; }

    internal Csv(string directory, string file, string header)
    {
        writer = new StreamWriter(Path.Combine(directory, file), false, new UTF8Encoding(true));
        writer.WriteLine(header);
    }

    internal void Write(params object[] fields)
    {
        writer.WriteLine(string.Join(",", fields.Select(Field)));
        Count++;
    }

    private static string Field(object value)
    {
        string text = value is double number ? number.ToString(
            Math.Abs(number) is > 1_000_000 or (> 0 and < .0000005) ? "G17" : "0.######",
            CultureInfo.InvariantCulture) :
            Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        return text.IndexOfAny([',', '"', '\r', '\n']) < 0 ? text : "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    public void Dispose() => writer.Dispose();
}
