using System.Globalization;
using Hp2.Actors;
using Hp2.Packages;

// Read-only placement dump used to design and audit the Grandstaircase_hub
// Lumos fixture prototype. Output: class,name,raw UE x/y/z and tag.
if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: LumosFixturesAudit <map.unr> [class-filter]");
    return 2;
}

var filter = args.Length > 1 ? args[1] : null;
var package = UnrealPackage.Open(args[0]);
Console.WriteLine("class,name,x,y,z,tag");
foreach (var actor in LevelActors.InLevel(package))
{
    string @class = package.ClassName(actor);
    if (filter != null && !@class.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
    var properties = Properties.Read(package, actor);
    if (properties.GetValueOrDefault(("location", 0)) is not Vec location) continue;
    string tag = properties.GetValueOrDefault(("tag", 0)) as string ?? "";
    Console.WriteLine(string.Join(",",
        Csv(@class), Csv(actor.Name),
        location.X.ToString("R", CultureInfo.InvariantCulture),
        location.Y.ToString("R", CultureInfo.InvariantCulture),
        location.Z.ToString("R", CultureInfo.InvariantCulture),
        Csv(tag)));
}
return 0;

static string Csv(string value) =>
    value.IndexOfAny([',', '"', '\r', '\n']) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
