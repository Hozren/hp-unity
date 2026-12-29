using System.Buffers.Binary;
using Hp2.Geometry;
using Hp2.Packages;

if (args.Length < 3)
{
    Console.Error.WriteLine("usage: DumpTextures <package> <output-dir> <texture-name>...");
    return 2;
}

var packagePath = args[0];
var outputDir = args[1];
Directory.CreateDirectory(outputDir);
var package = UnrealPackage.Open(packagePath);
var textures = new SurfaceTextures(package);
var byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
for (int i = 0; i < package.Exports.Length; i++)
    byName[package.Exports[i].Name] = i + 1;

var failures = 0;
foreach (var name in args.Skip(2))
{
    if (!byName.TryGetValue(name, out int reference))
    {
        Console.Error.WriteLine($"MISSING {name}");
        failures++;
        continue;
    }

    bool gotAny = false;
    try
    {
        var image = textures.Read(reference, false);
        WriteRgba(Path.Combine(outputDir, name + ".rgba"), image.Width, image.Height, image.Rgba);
        Console.WriteLine($"PALETTE {name} {image.Width}x{image.Height}");
        gotAny = true;
    }
    catch (Exception err)
    {
        Console.WriteLine($"palette-fail {name}: {err.GetType().Name}: {err.Message}");
    }

    try
    {
        var maskedImage = textures.Read(reference, true);
        WriteRgba(Path.Combine(outputDir, name + "_m.rgba"), maskedImage.Width, maskedImage.Height, maskedImage.Rgba);
        Console.WriteLine($"MASKED {name} {maskedImage.Width}x{maskedImage.Height}");
    }
    catch (Exception err)
    {
        Console.WriteLine($"masked-fail {name}: {err.GetType().Name}: {err.Message}");
    }

    try
    {
        var (width, height, blocks) = textures.ReadDxt5(reference);
        WriteDxt5(Path.Combine(outputDir, name + ".dxt5"), width, height, blocks);
        Console.WriteLine($"DXT5 {name} {width}x{height}");
        gotAny = true;
    }
    catch (Exception err)
    {
        Console.WriteLine($"dxt5-fail {name}: {err.GetType().Name}: {err.Message}");
    }

    if (!gotAny) failures++;
}
return failures == 0 ? 0 : 1;

static void WriteRgba(string path, int width, int height, byte[] rgba)
{
    using var stream = File.Create(path);
    Span<byte> header = stackalloc byte[8];
    BinaryPrimitives.WriteInt32LittleEndian(header[..4], width);
    BinaryPrimitives.WriteInt32LittleEndian(header[4..], height);
    stream.Write(header);
    stream.Write(rgba);
}

static void WriteDxt5(string path, int width, int height, byte[] blocks)
{
    using var stream = File.Create(path);
    Span<byte> header = stackalloc byte[8];
    BinaryPrimitives.WriteInt32LittleEndian(header[..4], width);
    BinaryPrimitives.WriteInt32LittleEndian(header[4..], height);
    stream.Write(header);
    stream.Write(blocks);
}
