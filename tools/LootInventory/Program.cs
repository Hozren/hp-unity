using System.Globalization;
using System.Text;
using Hp2.Actors;
using Hp2.Packages;

if (args.Length != 2)
    throw new ArgumentException("Usage: LootInventory <hp2_orig> <output directory>");

var original = Path.GetFullPath(args[0]);
Directory.CreateDirectory(args[1]);
var packages = Directory.EnumerateFiles(Path.Combine(original, "System"), "*.u")
    .ToDictionary(path => Path.GetFileNameWithoutExtension(path), UnrealPackage.Open, StringComparer.OrdinalIgnoreCase);
var classes = new ClassCatalog(packages);
using var sources = new Csv(args[1], "loot_actors.csv",
    "map,actor,export_index,class,class_package,kind,tag,event,cut_name,initial_state,excluded_game_states," +
    "ue_x,ue_y,ue_z,unity_x_m,unity_y_m,unity_z_m,location_source,pitch_uu,yaw_uu,roll_uu," +
    "mesh,draw_scale,collision_radius_uu,collision_height_uu,hidden,spell_id,card_id,in_current_game_state,odds_of_appearing," +
    "pre_pivot_ue_x,pre_pivot_ue_y,pre_pivot_ue_z,pickup_increment,pickup_event,vendor_card_after_state," +
    "randomized,count,min_per_use,max_per_use,lives,start_bone,output_event,spell_causes_trigger,spawn_persistent,trigger_actors,position_outlier,notes");
using var outputs = new Csv(args[1], "loot_outputs.csv",
    "map,actor,export_index,kind,slot,item_class,count,position_rule,property_source," +
    "offset_ue_x,offset_ue_y,offset_ue_z,velocity_ue_x,velocity_ue_y,velocity_ue_z," +
    "spawn_ue_x,spawn_ue_y,spawn_ue_z,spawn_unity_x_m,spawn_unity_y_m,spawn_unity_z_m,position_outlier,notes");
using var scripts = new Csv(args[1], "loot_script_rewards.csv",
    "source,map,actor,thread,line,command");
var scriptHosts = new Dictionary<string, List<(string Map, string Actor)>>(StringComparer.OrdinalIgnoreCase);

int maps = 0;
foreach (var path in Directory.EnumerateFiles(Path.Combine(original, "Maps"), "*.unr").Order())
{
    var map = UnrealPackage.Open(path);
    var mapName = Path.GetFileNameWithoutExtension(path);
    maps++;
    var index = map.Exports.Select((entry, i) => (entry, i)).ToDictionary(pair => pair.entry, pair => pair.i);
    var actors = LevelActors.InLevel(map).Select(actor =>
    {
        var props = Properties.Read(map, actor);
        var cls = classes.Resolve(map, actor.ClassIndex);
        return (actor, props, cls, data: new ActorData(props, classes, cls));
    }).ToArray();
    var triggerActors = actors.Where(row => row.props.TryGetValue(("event", 0), out var value) &&
        value is string name && Present(name)).ToLookup(row => (string)row.props[("event", 0)],
            row => row.actor.Name, StringComparer.OrdinalIgnoreCase);
    foreach (var (actor, props, cls, data) in actors)
    {
        bool Is(string name) => classes.IsA(cls, name);
        var rewards = new List<Reward>();
        string kind = null, note = null;
        bool? random = null;
        int? count = null, min = null, max = null, lives = null;
        string bone = null, outputEvent = null;
        var location = data.Get<Vec>("Location");
        var rotation = data.Get<Rot>("Rotation");
        var height = data.Get<float>("CollisionHeight");
        var pickup = data.Get<string>("classStatusItem");
        var sells = Is("Characters") ? data.Find("CharacterSells").Value : null;
        var className = map.ClassName(actor);

        if (Is("chestbronze") || Is("bronzecauldron"))
        {
            bool chest = Is("chestbronze");
            kind = chest ? "chest" : "cauldron";
            var randomProperty = chest ? "bRandomBeans" : "bRandomBean";
            random = data.Get<bool>(randomProperty);
            count = Math.Clamp(data.Get<int>("iNumberOfBeans"), 0, chest ? 8 : 3);
            for (int i = 0; i < count; i++)
            {
                var item = data.Find("EjectedObjects", i);
                var offset = data.Find("ObjectStartPoint", i);
                var velocity = data.Find("ObjectStartVelocity", i);
                string name = (string)item.Value ?? "None";
                string detail = null;
                if (random == true)
                {
                    name = chest ? "BlueJellyBean|GreenJellyBean|SpottedJellyBean|GreenPurpleCheckerBean|RedBlackStripeBean" : "Jellybean";
                    if (i == 0) name += "|ChocolateFrog";
                    detail = i == 0 ? "ChocolateFrog is conditional on Harry's health" : null;
                }
                else if (chest && classes.IsNamedA(name, "WizardCardIcon"))
                    detail = "Initial spawn request; then positioned at chest Location + rotated (ObjectStartVelocity + 20 UU on X), deflected if Harry is close";
                var local = offset.Value is Vec vector ? vector : new Vec();
                rewards.Add(new(i, name, 1, "rotated_offset",
                    $"item:{(random == true ? data.Find(randomProperty).Source : item.Source)};offset:{offset.Source};velocity:{velocity.Source}",
                    local, velocity.Value as Vec?, location + rotation.Apply(local, chest ? 0 : 5000), detail));
            }
            if (count == 0) note = "Zero ejection slots";
            else if (chest) note = "FancySpawn may adjust the requested position for collision";
        }
        else if (Is("GenericSpawner") || Is("M212FlipendoVaseBronze"))
        {
            bool vase = Is("M212FlipendoVaseBronze");
            kind = vase ? "vase_spawner" : "spawner";
            var limit = data.Get<Limits>("Limits");
            min = limit.Min;
            max = limit.Max;
            lives = data.Get<int>("Lives");
            bone = data.Get<string>("StartBone");
            bool usesBone = Present(bone);
            outputEvent = data.Get<string>("EventName");
            var offset = data.Find("StartPos");
            var velocity = data.Find("StartVel");
            var local = offset.Value is Vec vector ? vector : new Vec();
            int slots = vase ? 3 : 8;
            var configured = Enumerable.Range(0, slots).Select(slot => (Slot: slot, Item: data.Find("GoodieToSpawn", slot)))
                .TakeWhile(entry => entry.Item.Value is string name && Present(name)).ToArray();
            random = !configured.Any(entry => data.Get<int>("GoodiesNumber", entry.Slot) != 0);
            foreach (var (i, item) in configured)
            {
                rewards.Add(new(i, (string)item.Value, random == true ? null : data.Get<int>("GoodiesNumber", i),
                    usesBone ? "animated_bone" : "rotated_offset",
                    $"item:{item.Source};offset:{offset.Source};velocity:{velocity.Source}",
                    local, velocity.Value as Vec?, usesBone ? null : location + rotation.Apply(local), null));
            }
            if (rewards.Count == 0) note = "No GoodieToSpawn class configured";
        }
        else if (Is("M212SpawnBeany"))
        {
            kind = "bean_trigger";
            count = data.Get<int>("CountToSpawn");
            rewards.Add(new(null, "Jellybean", count, "actor_location", "M212SpawnBeany", null, null, location, null));
        }
        else if (Is("JarBeans"))
        {
            kind = "scripted_bean_jar";
            rewards.Add(new(null, "Jellybean", null, "jar_top", "JarBeans.AddBeans",
                new Vec(0, 0, height), null, location + new Vec(0, 0, height),
                "FancySpawn may adjust position; bean value and total depend on duel stake"));
        }
        else if (Is("CauldronMixing"))
        {
            kind = "mixing_cauldron";
            rewards.Add(new(null, "WWellCauldronBottle", null, "cauldron_top", "CauldronMixing",
                new Vec(0, 0, 40), null, location + new Vec(0, 0, 40),
                "Visual bottle for Wiggenweld brewing; FancySpawn may adjust position"));
            note = $"bMixingEnabled={data.Get<bool>("bMixingEnabled")}; StartMixOn={data.Find("StartMixOn").Value}";
        }
        else if (Is("Bowtruckle") || Is("GNOME"))
        {
            bool bark = Is("Bowtruckle");
            kind = bark ? "enemy_bark_drop" : "enemy_carried_drop";
            rewards.Add(new(null, bark ? "WiggentreeBark" : "Jellybean", bark ? 1 : null,
                "runtime_actor_location", bark ? "Bowtruckle.DropBark" : "GNOME", new Vec(0, 0, height + 30), null,
                null, bark ? "Death position plus collision height and 30 UU" : "Depends on carried items and the gnome/player positions"));
        }
        else if (Is("SleepingGoyle"))
        {
            kind = "quest_interaction";
            rewards.Add(new(null, "Bit O' Goyle", 1, "scripted_interaction", "SleepingGoyle", null, null, null, null));
        }
        else if (Is("Characters") && sells is byte seller && seller < 6)
        {
            string[] stock = ["VendorNimbusBroom", "QArmor", "WiggentreeBark", "FlobberwormMucus", "BronzeCards", "SilverCards"];
            kind = "vendor";
            rewards.Add(new(null, stock[seller], 1, "relative_to_player", "Characters",
                null, null, null, "Vendor location + Z(CollisionHeight/2) + Normal(Player - Vendor) * (CollisionRadius+10)"));
        }
        else if (Is("SpawnThingy") && data.Find("SpawnClass").Value is string spawned &&
                 (IsItem(spawned) || IsDropProducer(spawned)))
        {
            kind = IsItem(spawned) ? "item_trigger" : "producer_trigger";
            rewards.Add(new(null, spawned, 1, "actor_location", data.Find("SpawnClass").Source, null, null, location,
                "FancySpawn may adjust placement for collision; see class for follow-on drops"));
        }
        else if (Is("CreatureGenerator"))
        {
            for (int i = 0; i < 16; i++)
            {
                var item = data.Find("BaseCreatureToSpawn", i);
                if (item.Value is not string creature || !Present(creature)) continue;
                if (!IsItem(creature) && !IsDropProducer(creature)) continue;
                kind = "creature_generator";
                rewards.Add(new(i, creature, null, "runtime_actor_location", item.Source, null, null, null, null));
            }
        }
        else if (Is("WizardCardIcon") || Is("PotionIngredients") || IsItem(className) ||
                 (Present(pickup) && data.Get<int>("nPickupIncrement") != 0))
        {
            kind = "placed_pickup";
            rewards.Add(new(null, className, 1, "placed_location", data.Find("Location").Source, null, null, location,
                Present(pickup) ? pickup : null));
        }

        foreach (var ((property, slot), value) in props)
            if (property.Equals("aThreadScripts", StringComparison.OrdinalIgnoreCase) && value is string thread)
                WriteScript(scripts, $"{mapName}.unr", mapName, actor.Name, slot, thread);
        if (props.TryGetValue(("filename", 0), out var fileName) && fileName is string file && Present(file))
        {
            string fileKey = Path.GetFileNameWithoutExtension(file.Trim());
            if (!scriptHosts.TryGetValue(fileKey, out var hosts))
                scriptHosts[fileKey] = hosts = new();
            hosts.Add((mapName, actor.Name));
        }

        if (kind == null) continue;
        if (cls == null) throw new InvalidDataException($"Unresolved class: {mapName}/{actor.Name}");
        var unity = location.Unity();
        var pivot = data.Find("PrePivot").Value as Vec?;
        var tag = data.Get<string>("Tag") ?? className;
        if (kind == "placed_pickup" && data.Find("bInCurrentGameState").Value is false &&
            data.Find("DrawScale").Value is float scale && scale < .001f)
            note = "Inactive map record with effectively zero draw scale; retain raw position for audit";
        sources.Write(mapName, actor.Name, index[actor], className, cls.PackageName, kind,
            tag, data.Get<string>("Event"), data.Get<string>("CutName"),
            data.Get<string>("InitialState"), data.Get<string>("ExcludeGameStates"),
            location.X, location.Y, location.Z, unity.X, unity.Y, unity.Z, data.Find("Location").Source,
            rotation.Pitch, rotation.Yaw, rotation.Roll, data.Find("Mesh").Value,
            data.Find("DrawScale").Value, data.Find("CollisionRadius").Value, data.Find("CollisionHeight").Value,
            data.Find("bHidden").Value, data.Find("eVulnerableToSpell").Value, data.Find("Id").Value,
            data.Find("bInCurrentGameState").Value, data.Find("OddsOfAppearing").Value,
            pivot?.X, pivot?.Y, pivot?.Z, data.Find("nPickupIncrement").Value,
            data.Find("EventToSendOnPickup").Value, data.Find("strVendorOwnedAfterGState").Value,
            random, count, min, max, lives, bone, outputEvent, data.Find("bSpellCausesTrigger").Value,
            data.Find("bMakeSpawnPersistent").Value, string.Join("|", triggerActors[tag]), location.IsOutlier, note);
        foreach (var reward in rewards)
        {
            var spawn = reward.Spawn;
            var position = spawn?.Unity();
            void WriteOutput(Reward entry, Vec? world, Vec? converted) => outputs.Write(mapName, actor.Name, index[actor],
                kind, entry.Slot, entry.Item, entry.Count, entry.Rule, entry.Source,
                entry.Offset?.X, entry.Offset?.Y, entry.Offset?.Z, entry.Velocity?.X, entry.Velocity?.Y, entry.Velocity?.Z,
                world?.X, world?.Y, world?.Z, converted?.X, converted?.Y, converted?.Z, world?.IsOutlier, entry.Note);

            WriteOutput(reward, spawn, position);
            if (kind is "chest" or "cauldron" or "producer_trigger" or "spawner" or "creature_generator")
                foreach (var followOn in FollowOn(reward))
                    WriteOutput(followOn, null, null);
        }
    }
}
foreach (var path in Directory.EnumerateFiles(Path.Combine(original, "System", "cutscenes"), "*.int").Order())
{
    string file = $"System/cutscenes/{Path.GetFileName(path)}";
    string text = File.ReadAllText(path);
    if (scriptHosts.TryGetValue(Path.GetFileNameWithoutExtension(path), out var hosts))
        foreach (var host in hosts)
            WriteScript(scripts, file, host.Map, host.Actor, null, text);
    else
        WriteScript(scripts, file, null, null, null, text);
}

Console.WriteLine($"{maps} maps, {sources.Count} actors, {outputs.Count} outputs, {scripts.Count} script commands");

bool IsItem(string name) => classes.IsNamedA(name, "WizardCardIcon") || classes.IsNamedA(name, "PotionIngredients") ||
    new[] { "Jellybean", "BlueJellyBean", "GreenJellyBean", "SpottedJellyBean", "GreenPurpleCheckerBean",
        "RedBlackStripeBean", "ChocolateFrog", "ChallengeStar", "FinalStar", "QArmor", "VendorNimbusBroom" }
    .Any(parent => classes.IsNamedA(name, parent));

bool IsDropProducer(string name) => classes.IsNamedA(name, "GenericSpawner") || classes.IsNamedA(name, "GNOME") ||
    classes.IsNamedA(name, "Bowtruckle") || classes.IsNamedA(name, "chestbronze") || classes.IsNamedA(name, "bronzecauldron");

IEnumerable<Reward> FollowOn(Reward parent)
{
    var cls = classes.Named(parent.Item);
    if (classes.IsA(cls, "GenericSpawner"))
    {
        var data = new ActorData(new(), classes, cls);
        var limits = data.Get<Limits>("Limits");
        var bone = data.Get<string>("StartBone");
        for (int slot = 0; slot < 8; slot++)
        {
            if (data.Get<string>("GoodieToSpawn", slot) is not string item || !Present(item)) break;
            int exact = data.Get<int>("GoodiesNumber", slot);
            yield return new(parent.Slot, item, exact > 0 ? exact : null, "spawned_producer",
                $"{cls.PackageName}.{cls.Export.Name}", data.Find("StartPos").Value as Vec?,
                data.Find("StartVel").Value as Vec?, null,
                $"From {parent.Item}, child slot {slot}; limits {limits.Min}–{limits.Max}, lives {data.Get<int>("Lives")}" +
                (Present(bone) ? $", bone {bone}" : ""));
        }
    }
    else if (classes.IsA(cls, "GNOME") || classes.IsA(cls, "Bowtruckle"))
    {
        bool bark = classes.IsA(cls, "Bowtruckle");
        yield return new(parent.Slot, bark ? "WiggentreeBark" : "Jellybean", bark ? 1 : null,
            "spawned_producer", $"{cls.PackageName}.{cls.Export.Name}", null, null, null, $"From {parent.Item}");
    }
}

static bool Present(string name) => !string.IsNullOrWhiteSpace(name) && !name.Equals("None", StringComparison.OrdinalIgnoreCase);

static void WriteScript(Csv output, string source, string map, string actor, int? thread, string text)
{
    var lines = text.Split('\n');
    for (int i = 0; i < lines.Length; i++)
    {
        var line = lines[i].Trim();
        if (System.Text.RegularExpressions.Regex.IsMatch(line,
            @"(?i)\b(?:AddBeans|AddJellyBeansPoints|AddPotionsPoints|GiveBeans|GiveCard|GivePotion|SpawnGoodie|SpawnBean|PickupCard|GiveHermioneBicorn|GiveHermioneBoomslang)\b"))
            output.Write(source, map, actor, thread, i + 1, line);
    }
}

record Reward(int? Slot, string Item, int? Count, string Rule, string Source, Vec? Offset, Vec? Velocity, Vec? Spawn, string Note);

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
