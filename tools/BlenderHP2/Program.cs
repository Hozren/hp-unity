using Hp2.Packages;
using Hp2.Models;
using Hp2.Geometry;
using System.Text.Json;

var package = UnrealPackage.Open(Path.GetFullPath(args[0]));
var meshes = package.Exports.Where(e => package.ClassName(e) == "SkeletalMesh");
if (args.Length == 1)
{
    Console.WriteLine(JsonSerializer.Serialize(meshes.Select(e => e.Name).Order()));
    return;
}
var item = meshes.Single(e => e.Name.Equals(args[1], StringComparison.OrdinalIgnoreCase));
var model = SkeletalModel.Read(package, item);
var textures = new SurfaceTextures(package);
var images = model.Materials.Select(part =>
{
    int slot = part.TextureSlot;
    int id = slot >= 0 && slot < model.Textures.Length ? model.Textures[slot] : 0;
    if (id == 0) return null;
    try
    {
        return textures.Read(id, (part.Flags & 2) != 0);
    }
    catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException)
    {
        Console.Error.WriteLine($"{package.ObjectName(id)}: {e.Message}");
        return null;
    }
}).ToArray();
Console.WriteLine(JsonSerializer.Serialize(new { item.Name, model, images },
    new JsonSerializerOptions { IncludeFields = true }));
