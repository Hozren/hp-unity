using System.Globalization;
using System.Text;
using Hp2.Packages;
readonly record struct Vec(double X, double Y, double Z)
{
    // Flag raw values far outside all normal HP2 map extents without changing them.
    internal bool IsOutlier => Suspect(X) || Suspect(Y) || Suspect(Z);
    private static bool Suspect(double component) => !double.IsFinite(component) || Math.Abs(component) > 1_000_000;
    internal Vec Unity() => new(Y * .0254, Z * .0254, X * .0254);
    public static Vec operator +(Vec a, Vec b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
}

readonly record struct Rot(int Pitch, int Yaw, int Roll)
{
    internal Vec Apply(Vec v, int extraYaw = 0)
    {
        double unit = Math.Tau / 65536;
        (double sp, double cp) = Math.SinCos(Pitch * unit);
        (double sy, double cy) = Math.SinCos((Yaw + extraYaw) * unit);
        (double sr, double cr) = Math.SinCos(Roll * unit);
        return new(cp * cy * v.X + (sr * sp * cy - cr * sy) * v.Y - (cr * sp * cy + sr * sy) * v.Z,
            cp * sy * v.X + (sr * sp * sy + cr * cy) * v.Y + (sr * cy - cr * sp * sy) * v.Z,
            sp * v.X - sr * cp * v.Y + cr * cp * v.Z);
    }
}

readonly record struct Limits(int Min, int Max);

sealed record ClassRef(UnrealPackage Package, PackageExport Export)
{
    internal string PackageName => Path.GetFileNameWithoutExtension(Package.Path);
}

sealed class ClassCatalog(Dictionary<string, UnrealPackage> packages)
{
    private readonly Dictionary<(UnrealPackage, int), ClassRef> references = new();
    private readonly ILookup<string, ClassRef> names = packages.Values
        .SelectMany(p => p.Exports.Where(e => e.ClassIndex == 0).Select(e => new ClassRef(p, e)))
        .ToLookup(cls => cls.Export.Name, StringComparer.OrdinalIgnoreCase);

    internal ClassRef Resolve(UnrealPackage package, int reference)
    {
        if (reference == 0) return null;
        if (references.TryGetValue((package, reference), out var resolved)) return resolved;
        if (reference > 0) resolved = new ClassRef(package, package.Exports[reference - 1]);
        else
        {
            var import = package.Imports[-reference - 1];
            var outer = import.OuterIndex;
            while (outer < 0 && package.Imports[-outer - 1].OuterIndex != 0)
                outer = package.Imports[-outer - 1].OuterIndex;
            string owner = package.ObjectName(outer);
            resolved = names[import.Name].FirstOrDefault(cls => cls.PackageName.Equals(owner, StringComparison.OrdinalIgnoreCase));
        }
        references[(package, reference)] = resolved;
        return resolved;
    }

    internal IEnumerable<ClassRef> Chain(ClassRef cls)
    {
        for (var ancestor = cls; ancestor != null; ancestor = Resolve(ancestor.Package, ancestor.Export.SuperIndex))
            yield return ancestor;
    }

    internal bool IsA(ClassRef cls, string parent) =>
        Chain(cls).Any(item => item.Export.Name.Equals(parent, StringComparison.OrdinalIgnoreCase));

    internal bool IsNamedA(string name, string parent) => name.Equals(parent, StringComparison.OrdinalIgnoreCase) ||
        names[name].Any(cls => IsA(cls, parent));

    internal ClassRef Named(string name) => names[name].SingleOrDefault();
}

sealed class ActorData(Dictionary<(string, int), object> placed, ClassCatalog classes, ClassRef cls)
{
    internal T Get<T>(string property, int index = 0) => Find(property, index).Value is T value ? value : default;

    internal (object Value, string Source) Find(string property, int index = 0)
    {
        if (placed.TryGetValue((property.ToLowerInvariant(), index), out var value)) return (value, "actor");
        foreach (var parent in classes.Chain(cls))
        {
            var p = parent.Package;
            var e = parent.Export;
            if (TaggedDefaults.TryObject(p, e, property, out int reference, index, includeClass: true)) value = p.ObjectName(reference);
            else if (TaggedDefaults.TryInt(p, e, property, out int number, index)) value = number;
            else if (TaggedDefaults.TryName(p, e, property, out string name, index)) value = name;
            else if (TaggedDefaults.TryString(p, e, property, out string str, index)) value = str;
            else if (TaggedDefaults.TryStruct(p, e, property, "Vector", index, out var vector)) value = Properties.Vector(vector);
            else if (TaggedDefaults.TryStruct(p, e, property, "Rotator", index, out var rotator)) value = Properties.Rotation(rotator);
            else if (TaggedDefaults.TryStruct(p, e, property, "MaxMin", index, out var limits) ||
                     TaggedDefaults.TryStruct(p, e, property, "LimitsMaxMin", index, out limits)) value = Properties.Range(limits);
            else if (index == 0 && TaggedDefaults.TryVector(p, e, property, out float x, out float y, out float z)) value = new Vec(x, y, z);
            else if (index == 0 && TaggedDefaults.TryBool(p, e, property, out bool flag)) value = flag;
            else if (index == 0 && TaggedDefaults.TryFloat(p, e, property, out float scalar)) value = scalar;
            else
            {
                byte b = 0;
                if (!TaggedDefaults.TryByte(p, e, property, ref b, index)) continue;
                value = b;
            }
            return (value, $"{parent.PackageName}.{e.Name}");
        }
        return (null, "implicit");
    }
}

static class Properties
{
    internal static Vec Vector(byte[] bytes) => new(BitConverter.ToSingle(bytes), BitConverter.ToSingle(bytes, 4), BitConverter.ToSingle(bytes, 8));
    internal static Rot Rotation(byte[] bytes) => new(BitConverter.ToInt32(bytes), BitConverter.ToInt32(bytes, 4), BitConverter.ToInt32(bytes, 8));
    internal static Limits Range(byte[] bytes) => new(BitConverter.ToInt32(bytes, 4), BitConverter.ToInt32(bytes));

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
                10 when size == 8 && structure is "maxmin" or "limitsmaxmin" => Range(reader.ReadBytes(8)),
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

