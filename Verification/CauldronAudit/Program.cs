using System.Numerics;
using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Models;
using Hp2.Packages;

var original = args[0];
var packages = Directory.EnumerateFiles(Path.Combine(original, "System"), "*.u")
    .ToDictionary(path => Path.GetFileNameWithoutExtension(path), UnrealPackage.Open, StringComparer.OrdinalIgnoreCase);
var classes = new ClassCatalog(packages);
var modelNames = packages.Values.SelectMany(p => p.Exports.Where(e => p.ClassName(e) == "SkeletalMesh" && Pot(e.Name)).Select(e => (p,e)))
    .ToDictionary(row => row.e.Name, StringComparer.OrdinalIgnoreCase);
var models = modelNames.ToDictionary(pair => pair.Key, pair => SkeletalModel.Read(pair.Value.p,pair.Value.e), StringComparer.OrdinalIgnoreCase);
using var placements = new Csv(args[1], "cauldron_placements.csv",
    "map,actor,export_index,kind,class,class_package,mesh,mesh_package,tag,cut_name,event,group,initial_state,excluded_game_states,in_current_game_state,hidden,draw_scale,collision_radius_uu,collision_half_height_uu," +
    "ue_x,ue_y,ue_z,pitch_rotator,yaw_rotator,roll_rotator,unity_x_m,unity_y_m,unity_z_m,unity_yaw_deg,pre_pivot_ue_x,pre_pivot_ue_y,pre_pivot_ue_z,saved_prepivot_z_uu," +
    "floor_ue_z,floor_unity_y_m,floor_texture,pivot_above_floor_uu,physics,collide_type,align_bottom,align_bottom_always,aligned_before_fix,before_fix_bind_min_unity_y_m,before_fix_bind_max_unity_y_m,before_fix_bind_top_above_floor_m,bronze_pivot_base_m,bronze_pivot_top_m,beans,bmixing_enabled,requested_animation,requested_animation_in_mesh");
using var other = new Csv(args[2], "AdditionalCauldronReferences.csv", "map,actor,class,tag,cut_name,mesh,role,ue_x,ue_y,ue_z");
using var evidence = new Csv(args[2], "CauldronMeshEvidence.csv", "package,mesh,scale_x,scale_y,scale_z,origin_x,origin_y,origin_z,origin_pitch,origin_yaw,origin_roll,declared_bounds_min_z,point_min_z,point_max_z,faces,texture_names,material_flags,animations");
var sequences = new Dictionary<string, ICollection<string>>(StringComparer.OrdinalIgnoreCase);
foreach(var (name, model) in models)
{
    var (p,e) = modelNames[name]; sequences[name] = model.Animation > 0 ? ModelAnimations.Read(p,p.Exports[model.Animation-1]).Sequences.Keys : Array.Empty<string>();
    evidence.Write(Path.GetFileName(p.Path),name,model.Scale.X,model.Scale.Y,model.Scale.Z,model.Origin.X,model.Origin.Y,model.Origin.Z,model.OriginPitch,model.OriginYaw,model.OriginRoll,model.BoundsMin.Z,
        model.Points.Min(v=>v.Z),model.Points.Max(v=>v.Z),model.Faces.Length,string.Join("|",model.Textures.Select(p.ObjectName)),string.Join("|",model.Materials.Select(m=>m.Flags.ToString("X"))),string.Join("|",sequences[name]));
}
foreach (var path in Directory.EnumerateFiles(Path.Combine(original,"Maps"),"*.unr").Order())
{
    var map = UnrealPackage.Open(path);
    var mapName = Path.GetFileNameWithoutExtension(path);
    var indices = map.Exports.Select((e,i)=>(e,i)).ToDictionary(pair=>pair.e,pair=>pair.i);
    BspWorld world = null;
    foreach (var actor in LevelActors.InLevel(map))
    {
        var props = Properties.Read(map,actor);
        var cls = classes.Resolve(map,actor.ClassIndex);
        var data = new ActorData(props,classes,cls);
        string className = map.ClassName(actor);
        string mesh = data.Get<string>("Mesh");
        string tag = data.Get<string>("Tag") ?? className;
        string cutName = data.Get<string>("CutName");
        var pos = data.Get<Vec>("Location");
        bool bronze = classes.IsA(cls,"BronzeCauldron");
        bool mixing = classes.IsA(cls,"CauldronMixing");
        var asset = models.GetValueOrDefault(mesh ?? "");
        bool decorative = !bronze && !mixing && (asset != null || Pot(className) && Pot(mesh));
        if (!bronze && !mixing && !decorative)
        {
            bool spawned = new[]{"SpawnClass","GoodieToSpawn","BaseCreatureToSpawn"}.Any(key=>Enumerable.Range(0,key=="SpawnClass"?1:16).Any(slot=>Pot(data.Get<string>(key,slot))));
            if (spawned || Pot(actor.Name) || Pot(tag) || Pot(cutName))
                other.Write(mapName,actor.Name,className,tag,cutName,mesh,spawned?"spawn reference":"named actor",pos.X,pos.Y,pos.Z);
            continue;
        }
        world ??= BspWorld.Load(map);
        var floor = FindFloor(world,pos);
        var rot = data.Get<Rot>("Rotation");
        var scale = data.Find("DrawScale").Value is float s ? s : 1f;
        var prePivot = data.Get<Vec>("PrePivot");
        var savedPivot = data.Get<float>("SavedPrePivotZ");
        var halfHeight = data.Get<float>("CollisionHeight");
        var physics = data.Get<byte>("Physics");
        var collideType = data.Get<byte>("CollideType");
        bool align = data.Get<bool>("bAlignBottom");
        bool always = data.Get<bool>("bAlignBottomAlways");
        bool alignUnity = !className.Equals("CauldronMixing",StringComparison.OrdinalIgnoreCase) &&
            (always || align && data.Get<bool>("bCollideWorld") && physics!=0 && collideType!=3 || classes.IsA(cls,"Pawn"));
        double? low = null, high = null, rawLow = null, rawHigh = null;
        if (asset != null)
        {
            var originRotation = MeshRotation(asset.OriginPitch,asset.OriginYaw,asset.OriginRoll);
            var actorRotation = MeshRotation(rot.Pitch,rot.Yaw,rot.Roll);
            var shift = new Vector3((float)prePivot.Y, (float)prePivot.Z + savedPivot, (float)prePivot.X);
            var alignment = alignUnity ? (asset.Origin.Z - asset.BoundsMin.Z) * asset.Scale.Z * scale - halfHeight - 2.5f : 0;
            var vertexHeights = asset.Wedges.Select(w=>
            {
                var p = asset.Points[w.Point];
                var v = new Vector3(
                    -(p.Y-asset.Origin.Y)*asset.Scale.Y,
                    (p.Z-asset.Origin.Z)*asset.Scale.Z,
                    (p.X-asset.Origin.X)*asset.Scale.X);
                return pos.Z + Vector3.Transform(Vector3.Transform(v,originRotation)*scale + shift,actorRotation).Y;
            }).ToArray();
            low = vertexHeights.Min()*.0254;
            high = vertexHeights.Max()*.0254; if (bronze) { rawLow=low; rawHigh=high; } var aligned=Vector3.Transform(new Vector3(0,alignment,0),actorRotation).Y*.0254; low+=aligned; high+=aligned;
        }
        var unity = pos.Unity(); var anim = data.Get<string>("AnimSequence");
        placements.Write(mapName,actor.Name,indices[actor],bronze?"flipendo":mixing?"mixing":"decorative",className,cls?.PackageName,mesh,
            asset==null?null:Path.GetFileNameWithoutExtension(modelNames[mesh].p.Path),tag,cutName,data.Get<string>("Event"),
            data.Get<string>("Group"),data.Get<string>("InitialState"),data.Get<string>("ExcludeGameStates"),data.Find("bInCurrentGameState").Value,data.Get<bool>("bHidden"),scale,
            data.Get<float>("CollisionRadius"),halfHeight,pos.X,pos.Y,pos.Z,rot.Pitch,rot.Yaw,rot.Roll,unity.X,unity.Y,unity.Z,rot.Yaw*360d/65536,
            prePivot.X,prePivot.Y,prePivot.Z,savedPivot,floor?.height,floor?.height*.0254,floor==null?null:map.ObjectName(floor.Value.texture),pos.Z-floor?.height,
            physics,collideType,align,always,alignUnity,low,high,high-floor?.height*.0254,rawLow,rawHigh,bronze?data.Get<int>("iNumberOfBeans"):null,mixing?data.Get<bool>("bMixingEnabled"):null,anim,asset==null || anim==null ? null : sequences[mesh].Any(a=>a.Replace("_","").Equals(anim.Replace("_",""),StringComparison.OrdinalIgnoreCase)));
    }
}
Console.WriteLine($"Placements: {placements.Count}. Other references: {other.Count}");
static bool Pot(string s) => s?.Contains("cauldron",StringComparison.OrdinalIgnoreCase) == true;
static Quaternion MeshRotation(int pitch,int yaw,int roll) =>
    Quaternion.CreateFromYawPitchRoll(yaw*MathF.Tau/65536,-pitch*MathF.Tau/65536,-roll*MathF.Tau/65536);

static (double height,int texture)? FindFloor(BspWorld w,Vec pos)
{
    (double height,int texture)? result = null;
    foreach (var n in w.Nodes)
    {
        if(n.VertexCount<3 || n.PlaneNormal.Z<.7f || !w.Surfaces[n.Surface].IsSolid) continue;
        var a=w.Points[w.VertexPool[n.FirstVertex]];
        for(int i=1;i<n.VertexCount-1;i++)
        {
            var b=w.Points[w.VertexPool[n.FirstVertex+i]];
            var c=w.Points[w.VertexPool[n.FirstVertex+i+1]];
            var det=(b.Y-c.Y)*(a.X-c.X)+(c.X-b.X)*(a.Y-c.Y);
            if(Math.Abs(det)<.001f) continue;
            double u=((b.Y-c.Y)*(pos.X-c.X)+(c.X-b.X)*(pos.Y-c.Y))/det;
            double v=((c.Y-a.Y)*(pos.X-c.X)+(a.X-c.X)*(pos.Y-c.Y))/det;
            if(u<-.0001 || v<-.0001 || u+v>1.0001) continue;
            double z=u*a.Z+v*b.Z+(1-u-v)*c.Z;
            if(z<=pos.Z+1 && (result==null || z>result.Value.height)) result=(z,w.Surfaces[n.Surface].Texture);
        }
    }
    return result;
}



