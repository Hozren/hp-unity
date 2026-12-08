using System.Globalization;
using System.Numerics;
using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Packages;

Directory.CreateDirectory(args[1]);
using var movers = new Csv(args[1], "SecretBrushCandidates.csv",
    "map,mover,export_index,class,tag,initial_state,bsp_model,opening_sound,trigger_actors,has_nonzero_keys,textures");
using var links = new Csv(args[1], "MoverAttachmentCandidates.csv",
    "map,mover,mover_index,mover_class,mover_tag,mover_state,child,child_index,child_class,child_tag,child_attach_tag,serialized_base,evidence");
using var faces = new Csv(args[1], "EntryhallClosedSeams.csv",
    "mover,tag,mover_face,wall_face,texture_mover,texture_wall,plane_gap_uu,uv_vector_u_delta,uv_vector_v_delta,u_phase_difference_texels,v_phase_difference_texels,wall_lightmap");
foreach (var path in Directory.EnumerateFiles(args[0],"*.unr").Order())
{
    var map = UnrealPackage.Open(path);
    var name = Path.GetFileNameWithoutExtension(path);
    var indices = map.Exports.Select((e,i)=>(e,i)).ToDictionary(p=>p.e,p=>p.i);
    var actors = LevelActors.InLevel(map).Select(e=>new Row(e.Name, map.ClassName(e), indices[e], Properties.Read(map,e))).ToArray();
    var moversInLevel = actors.Where(a=>a.IsMover).ToArray();
    foreach (var mover in moversInLevel)
    {
        var secretTag = Secret(mover.Tag);
        var secretSound = Secret(mover.S("OpeningSound")) || Secret(mover.S("CloseSound"));
        if ((secretTag || secretSound) && mover.S("Brush") is { } brushName && brushName != "None")
        {
            var model = map.Exports.Single(e=> e.Name == brushName && map.ClassName(e) == "Model");
            var brush = BspWorld.LoadModel(map,model);
            movers.Write(name,mover.Name,mover.Index,mover.Class,mover.Tag,mover.S("InitialState"),
                brushName,mover.S("OpeningSound"),string.Join("|",actors.Where(a=>Eq(a.S("Event"),mover.Tag)).Select(a=>a.Name)),
                mover.Props.Any(p=>p.Key.Item1 is "keypos" or "keyrot" && p.Value is Vec or Rot &&
                    !p.Value.Equals(new Vec()) && !p.Value.Equals(new Rot())),
                string.Join("|",brush.Surfaces.Where(s=>s.IsVisible && s.Texture != 0).Select(s=>map.ObjectName(s.Texture)).Distinct()));
            if (name == "Entryhall_hub" && mover.Name is "Mover17" or "Mover32" or "Mover35")
            {
                var world = BspWorld.Load(map);
                var offset = ToVector(mover.Props.GetValueOrDefault(("location",0))) -
                    ToVector(mover.Props.GetValueOrDefault(("prepivot",0)));
                foreach(var (f,n) in brush.Nodes.Select((n,f)=>(f,n)))
                {
                    if(n.VertexCount < 3) continue;
                    var s = brush.Surfaces[n.Surface];
                    if(!s.IsVisible || s.Texture==0) continue;
                    var points=Points(brush,n,offset);
                    var normal=Vector3.Normalize(V(n.PlaneNormal));
                    if(Math.Abs(normal.Z)>.15f) continue;
                    for(int w=0;w<world.Nodes.Length;w++)
                    {
                        var wn=world.Nodes[w];
                        if(wn.VertexCount<3 || Vector3.Dot(normal,Vector3.Normalize(V(wn.PlaneNormal)))<.999f) continue;
                        var ws=world.Surfaces[wn.Surface];
                        if(!ws.IsVisible || ws.Texture==0) continue;
                        var wp=Points(world,wn,Vector3.Zero);
                        float gap=Math.Abs(Vector3.Dot(normal,points[0]-wp[0]));
                        if(gap>.1f || !Near(points,wp)) continue;
                        var u=V(brush.Vectors[s.U]); var wu=V(world.Vectors[ws.U]);
                        var v=V(brush.Vectors[s.V]); var wv=V(world.Vectors[ws.V]);
                        var a=points[0]-offset-V(brush.Points[s.BasePoint]);
                        var b=points[0]-V(world.Points[ws.BasePoint]);
                        faces.Write(mover.Name,mover.Tag,f,w,map.ObjectName(s.Texture),map.ObjectName(ws.Texture),gap,
                            (u-wu).Length(),(v-wv).Length(),
                            Vector3.Dot(a,u)+s.PanU-Vector3.Dot(b,wu)-ws.PanU,
                            Vector3.Dot(a,v)+s.PanV-Vector3.Dot(b,wv)-ws.PanV,ws.LightMap);
                    }
                }
            }
        }
        foreach (var child in actors)
        {
            if (child.Index==mover.Index) continue;
            var reasons=new List<string>();
            if(Eq(child.S("Base"),mover.Name)) reasons.Add("serialized_base");
            if(Eq(child.S("AttachTag"),mover.Tag)) reasons.Add("child_attach_tag");
            if(Eq(mover.S("AttachTag"),child.Tag) && (!child.IsMover || child.Flag("bSlave"))) reasons.Add("mover_attach_tag");
            if(child.IsMover && child.Flag("bSlave") && !mover.Flag("bSlave") &&
                !Present(mover.S("AttachTag")) && Eq(child.Tag,mover.Tag)) reasons.Add("slave_same_tag");
            if(reasons.Count>0) links.Write(name,mover.Name,mover.Index,mover.Class,mover.Tag,mover.S("InitialState"),
                child.Name,child.Index,child.Class,child.Tag,child.S("AttachTag"),child.S("Base"),string.Join("|",reasons));
        }
    }
}
Console.WriteLine($"Found {movers.Count} secret brush candidates, {links.Count} attachment links, {faces.Count} coplanar face pairs");
static bool Present(string s)=>!string.IsNullOrEmpty(s) && !s.Equals("None",StringComparison.OrdinalIgnoreCase);
static bool Eq(string a,string b)=>Present(a) && string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
static bool Secret(string s)=> s?.Contains("secret",StringComparison.OrdinalIgnoreCase)==true;
static Vector3 V(BspVector a)=>new(a.X,a.Y,a.Z);
static Vector3 ToVector(object o)=>o is Vec v ? new((float)v.X,(float)v.Y,(float)v.Z) : Vector3.Zero;
static Vector3[] Points(BspWorld b,BspNode n,Vector3 o)=>Enumerable.Range(n.FirstVertex,n.VertexCount)
    .Select(i=>V(b.Points[b.VertexPool[i]])+o).ToArray();
static bool Near(Vector3[] a,Vector3[] b)
{
    var loA=a.Aggregate(Vector3.Min); var hiA=a.Aggregate(Vector3.Max);
    var loB=b.Aggregate(Vector3.Min); var hiB=b.Aggregate(Vector3.Max);
    var separation=Vector3.Max(loA-hiB,loB-hiA);
    return Math.Max(separation.X,Math.Max(separation.Y,separation.Z))<=4f;
}

record Row(string Name,string Class,int Index,Dictionary<(string,int),object> Props)
{
    internal string S(string key)=>Props.GetValueOrDefault((key.ToLowerInvariant(),0)) as string;
    internal string Tag=>S("Tag")??Class;
    internal bool Flag(string key)=>Props.GetValueOrDefault((key.ToLowerInvariant(),0)) is true;
    internal bool IsMover=>Class.EndsWith("Mover",StringComparison.OrdinalIgnoreCase);
}
