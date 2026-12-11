using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Models;
using Hp2.Packages;
using System.Numerics;

if (args.Length == 3 && args[0] == "--npc-ground")
    return NpcGroundAudit.Run(args[1], args[2]);

bool auditLighting = args.Length == 3 && args[2] == "--lighting";
if (args.Length != 2 && !auditLighting)
{
    Console.Error.WriteLine("Usage: MoverAudit <GameData/Maps> <output directory> [--lighting]");
    return 2;
}

Directory.CreateDirectory(args[1]);
using var panels = new Csv(args[1], "panels.csv",
    "map,mover,export_ref,class,tag,state,brush,motion,unity_brush_path,secret_evidence,incoming_events,visibility,placed_key,tested_keys,wall_faces,edge_pairs,matching_material_edges,different_material_edges,matching_material_uv_flags,baked_wall_edges,plane_gap_edges,lateral_gap_edges,best_key,best_mover_node,best_wall_node,best_x_m,best_y_m,best_z_m,review");
const string seamHeader = "map,mover,export_ref,key,mover_node,wall_node,mover_texture,wall_texture,same_texture,edge_overlap_uu,edge_lateral_gap_uu,plane_gap_uu,wall_baked_lightmap,mover_lightmap,uv_width,uv_height,u_gradient_delta,v_gradient_delta,u_offset_texels,v_offset_texels,uv_result,x_m,y_m,z_m";
using var seams = new Csv(args[1], "seams.csv", seamHeader);
using var horizontal = auditLighting ? new Csv(args[1], "horizontal-seams.csv", seamHeader) : null;
using var leaves = auditLighting ? new Csv(args[1], "leaf-seams.csv",
    "map,first,first_ref,first_tag,first_key,first_node,first_texture,second,second_ref,second_tag,second_key,second_node,second_texture,same_texture,uv_result,edge_overlap_uu,edge_lateral_gap_uu,plane_gap_uu,x_m,y_m,z_m,nx,ny,nz") : null;
using var attachments = new Csv(args[1], "attachments.csv",
    "map,mover,mover_ref,mover_class,mover_tag,state,motion,unity_mover_path,child,child_ref,child_class,child_tag,child_attach_tag,mover_attach_tag,base,child_slave,evidence,parent_candidates,child_mesh,unity_child_path,status,key01_dx_m,key01_dy_m,key01_dz_m,key01_pitch_deg,key01_yaw_deg,key01_roll_deg,child_x_m,child_y_m,child_z_m");
using var unresolved = new Csv(args[1], "unresolved_attachments.csv",
    "map,actor,export_ref,class,property,value,existing_tag_targets");
using var coverage = new Csv(args[1], "maps.csv",
    "map,actors,movers,brushes,missing_brush,secret_signals,panels_with_edges,neutral_same_material_moving,edge_pairs,attachment_pairs,unresolved_signals");

var system = Path.GetFullPath(Path.Combine(args[0], "..", "System"));
var models = UnrealPackage.Open(Path.Combine(system, "HPModels.u"));
var props = UnrealPackage.Open(Path.Combine(system, "HProps.u"));
var game = UnrealPackage.Open(Path.Combine(system, "HGame.u"));
var catalogs = new[] { game, props }.ToDictionary(
    p => Path.GetFileNameWithoutExtension(p.Path),
    p => new[] { new ClassModelCatalog(p, models), new ClassModelCatalog(p, props) },
    StringComparer.OrdinalIgnoreCase);

foreach (var path in Directory.EnumerateFiles(args[0], "*.unr", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
{
    var map = UnrealPackage.Open(path);
    var name = Path.GetFileNameWithoutExtension(path);
    var indices = map.Exports.Select((e, i) => (e, i)).ToDictionary(pair => pair.e, pair => pair.i + 1);
    var actors = LevelActors.InLevel(map).Select(e =>
        new Actor(e.Name, map.ClassName(e), indices[e], e.ClassIndex, Properties.Read(map, e))).ToArray();
    var movers = actors.Where(actor => actor.IsMover).ToArray();
    var tagGroups = actors.ToLookup(actor => actor.Tag, StringComparer.OrdinalIgnoreCase);
    var eventGroups = actors.Where(actor => Actor.Present(actor.String("event")))
        .ToLookup(actor => actor.String("event"), StringComparer.OrdinalIgnoreCase);
    var brushes = map.Exports.Where(e => map.ClassName(e) == "Model")
        .ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
    var pairs = (from mover in movers
                 from child in actors
                 where mover.Reference != child.Reference
                 let evidence = AttachmentEvidence(mover, child)
                 where evidence.Length > 0
                 select (mover, child, evidence)).ToArray();
    var parents = pairs.ToLookup(pair => pair.child.Reference);
    var children = pairs.ToLookup(pair => pair.mover.Reference);
    int unresolvedBefore = unresolved.Count, seamsBefore = seams.Count;
    foreach (var actor in actors)
    {
        if (Actor.Present(actor.AttachTag))
        {
            var candidates = tagGroups[actor.AttachTag].Where(other => other.Reference != actor.Reference).ToArray();
            if (actor.IsMover && !children[actor.Reference].Any(pair => pair.evidence.Contains("mover_attach_tag")))
                WriteUnresolved(actor, "mover_attach_tag", actor.AttachTag, candidates);
            if (!parents[actor.Reference].Any(pair => pair.evidence.Contains("child_attach_tag")) &&
                !actor.IsMover)
                WriteUnresolved(actor, "child_attach_tag", actor.AttachTag, candidates);
        }
        if (actor.IsMover && actor.Flag("bslave") && !parents.Contains(actor.Reference))
            WriteUnresolved(actor, "bSlave", actor.Tag, tagGroups[actor.Tag].Where(other => other.Reference != actor.Reference));
    }

    void WriteUnresolved(Actor actor, string property, string value, IEnumerable<Actor> alternatives) =>
        unresolved.Write(name, actor.Name, actor.Reference, actor.Class, property, value,
            string.Join("|", alternatives.Select(other => other.Name + ":" + other.Class)));

    foreach (var (mover, child, evidence) in pairs)
    {
        int count = parents[child.Reference].Count();
        string mesh = ResolveMesh(map, child);
        string childPath = ChildPath(child, evidence, mesh);
        string status = AttachmentStatus(name, mover, child, childPath, count);
        var delta = Actor.ToUnityMetres(mover.KeyPosition(1) - mover.KeyPosition(0));
        var turn = (mover.KeyRotation(1) - mover.KeyRotation(0)).UnityDegrees();
        var point = Actor.ToUnityMetres(child.Position);
        attachments.Write(name, mover.Name, mover.Reference, mover.Class, mover.Tag, mover.State, mover.Motion, mover.UnityPath,
            child.Name, child.Reference, child.Class, child.Tag, child.AttachTag, mover.AttachTag, child.String("base"),
            child.Flag("bslave"), string.Join("|", evidence), count, mesh, childPath, status,
            delta.X, delta.Y, delta.Z, turn.X, turn.Y, turn.Z, point.X, point.Y, point.Z);
    }

    var world = BspWorld.Load(map);
    var matcher = new SeamAudit(map, world);
    var floorMatcher = auditLighting ? new SeamAudit(map, world, horizontal: true) : null;
    var moverBrushes = new List<(Actor Actor, BspWorld Brush)>();
    int withBrush = 0, missing = 0, labelled = 0, withEdges = 0, neutral = 0;
    foreach (var mover in movers)
    {
        string model = mover.String("brush");
        var incoming = eventGroups[mover.Tag].Where(actor => actor.Reference != mover.Reference).ToArray();
        string hint = SecretEvidence(mover, incoming);
        if (hint.Length > 0) labelled++;
        var matches = Array.Empty<Seam>();
        int wallFaces = 0;
        var keys = mover.TestedKeys();
        if (Actor.Present(model) && brushes.TryGetValue(model, out var export))
        {
            withBrush++;
            var brush = BspWorld.LoadModel(map, export);
            (matches, wallFaces) = matcher.Find(brush, mover, keys);
            if (floorMatcher != null)
            {
                moverBrushes.Add((mover, brush));
                foreach (var edge in floorMatcher.Find(brush, mover, keys).Matches)
                    WriteSeam(horizontal, mover, edge);
            }
        }
        else
        {
            missing++;
        }
        if (matches.Length > 0) withEdges++;
        int same = matches.Count(edge => edge.SameTexture);
        int uv = matches.Count(edge => edge.UvResult is "gradient" or "phase");
        int lighting = matches.Count(edge => edge.WallLightmap != null);
        int planeGaps = matches.Count(edge => edge.PlaneGap > .1f);
        int lateralGaps = matches.Count(edge => edge.LateralGap > .1f);
        if (hint.Length == 0 && same > 0 && mover.Motion != "same_keys") neutral++;
        var best = matches.OrderBy(edge => edge.Key != 0).ThenByDescending(edge => edge.SameTexture)
            .ThenByDescending(edge => edge.WallLightmap.HasValue).ThenBy(edge => edge.PlaneGap + edge.LateralGap)
            .ThenByDescending(edge => edge.Overlap).FirstOrDefault();
        string review = best == null ? (hint.Length > 0 ? "secret_signal_only" : "no_wall_edge")
            : mover.Motion == "same_keys" ? (hint.Length > 0 ? "static_secret_wall_edge" : "static_wall_edge")
            : same > 0 ? (hint.Length > 0 ? "secret_same_material_edge" : "neutral_same_material_edge")
            : hint.Length > 0 ? "secret_different_material_edge" : "neutral_different_material_edge";
        panels.Write(name, mover.Name, mover.Reference, mover.Class, mover.Tag, mover.State, model, mover.Motion, mover.UnityPath, hint,
            string.Join("|", incoming.Select(actor => actor.Name)),
            mover.Flag("bhidden") ? "authored_hidden" : "check_game_state",
            mover.InitialKey, string.Join("|", keys), wallFaces, matches.Length, same, matches.Length - same, uv, lighting, planeGaps,
            lateralGaps, best?.Key, best?.MoverNode, best?.WallNode, best?.UnityPoint.X, best?.UnityPoint.Y, best?.UnityPoint.Z, review);
        foreach (var edge in matches)
            WriteSeam(seams, mover, edge);
    }

    void WriteSeam(Csv output, Actor mover, Seam edge) =>
        output.Write(name, mover.Name, mover.Reference, edge.Key, edge.MoverNode, edge.WallNode, edge.MoverTexture,
            edge.WallTexture, edge.SameTexture, edge.Overlap, edge.LateralGap, edge.PlaneGap, edge.WallLightmap, edge.MoverLightmap,
            edge.Width, edge.Height, edge.UGradient, edge.VGradient, edge.UOffset, edge.VOffset, edge.UvResult,
            edge.UnityPoint.X, edge.UnityPoint.Y, edge.UnityPoint.Z);

    if (leaves != null)
    {
        foreach (var seam in matcher.FindLeafSeams(moverBrushes))
        {
            var (first, second, firstKey, secondKey, edge, normal) = seam;
            leaves.Write(name, first.Name, first.Reference, first.Tag, firstKey, edge.MoverNode, edge.MoverTexture,
                second.Name, second.Reference, second.Tag, secondKey, edge.WallNode, edge.WallTexture,
                edge.SameTexture, edge.UvResult, edge.Overlap, edge.LateralGap, edge.PlaneGap,
                edge.UnityPoint.X, edge.UnityPoint.Y, edge.UnityPoint.Z, normal.X, normal.Y, normal.Z);
        }
    }
    coverage.Write(name, actors.Length, movers.Length, withBrush, missing, labelled, withEdges, neutral, seams.Count - seamsBefore,
        pairs.Length, unresolved.Count - unresolvedBefore);
}

Console.WriteLine($"{coverage.Count} maps, {panels.Count} movers, {seams.Count} wall edges, {attachments.Count} attachment pairs, {unresolved.Count} unresolved signals.");
if (auditLighting) Console.WriteLine($"{horizontal.Count} floor and ceiling edges, {leaves.Count} vertical contacts between moving brushes.");
return 0;

string ResolveMesh(UnrealPackage map, Actor actor)
{
    if (actor.ClassReference >= 0) return "";
    var type = map.Imports[-actor.ClassReference - 1];
    if (!catalogs.TryGetValue(map.ObjectName(type.OuterIndex), out var catalog)) return "";
    if (actor.Properties.ContainsKey(("mesh", 0))) return actor.String("mesh") ?? "";
    foreach (var source in catalog)
        if (source.TryFind(actor.Class, out var mesh)) return mesh.Name;
    return "";
}

static string[] AttachmentEvidence(Actor mover, Actor child)
{
    var evidence = new List<string>();
    if (Actor.Equal(child.String("base"), mover.Name)) evidence.Add("serialized_base");
    if (Actor.Equal(child.AttachTag, mover.Tag)) evidence.Add("child_attach_tag");
    if (Actor.Equal(mover.AttachTag, child.Tag) && (!child.IsMover || child.Flag("bslave")))
        evidence.Add("mover_attach_tag");
    if (child.IsMover && child.Flag("bslave") && !mover.Flag("bslave") &&
        !Actor.Present(mover.AttachTag) && Actor.Equal(child.Tag, mover.Tag))
        evidence.Add("slave_same_tag");
    return evidence.ToArray();
}

static string ChildPath(Actor child, string[] evidence, string mesh)
{
    bool tagBinding = evidence.Contains("child_attach_tag") || evidence.Contains("mover_attach_tag");
    if (child.Class == "spellTrigger") return tagBinding ? "spell_target_point" : "spell_target_no_base_binding";
    if (child.Class is "ChallengeStar" or "FinalStar") return tagBinding ? "star_offset_and_rotation" : "star_no_base_binding";
    if (child.Class is "WCElphick" or "WCGriffindor")
        return evidence.Contains("child_attach_tag") ? "card_offset" : "card_no_base_binding";
    if (child.IsMover) return "independent_mover";
    if (child.Class is "CutCameraPos" or "BlockPlayer" or "Sound_FX") return "independent_marker_blocker_or_sound";
    return Actor.Present(mesh) ? "placed_model_at_map_root" : "inspect_actor_loader";
}

static string AttachmentStatus(string map, Actor mover, Actor child, string path, int parents)
{
    if (map == "Entryhall_hub" && mover.Name == "Mover33" && child.Name == "StatueGregorySmarmy0")
        return "reported_in_game";
    if (parents > 1) return "ambiguous_parent";
    if (mover.Motion == "same_keys") return "check_runtime_movement";
    if (mover.UnityPath is "no_known_brush_loader" or "no_brush") return "check_parent_loader";
    return path switch
    {
        "spell_target_point" or "star_offset_and_rotation" or "card_offset" => "specialized_binding_check_in_game",
        "inspect_actor_loader" => "check_child_loader",
        _ => "binding_gap_in_code"
    };
}

static string SecretEvidence(Actor mover, Actor[] incoming)
{
    static bool HasSecret(string value) => value?.Contains("secret", StringComparison.OrdinalIgnoreCase) == true;
    var hints = new List<string>();
    if (HasSecret(mover.Tag)) hints.Add("tag");
    if (new[] { "openingsound", "closingsound", "closesound", "openedsound", "closedsound", "moveambientsound" }
        .Any(key => HasSecret(mover.String(key)))) hints.Add("sound");
    if (HasSecret(mover.String("event"))) hints.Add("outgoing_event");
    if (incoming.Any(actor => HasSecret(actor.Tag) || HasSecret(actor.Name))) hints.Add("incoming_actor");
    return string.Join("|", hints);
}
