using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Hp2.Models
{
    public sealed partial class CharacterModel
    {
        static Material Optics(string part)
        {
            var m=new Material(Resources.Load<Shader>("Hp2MeshLighting"));
            m.SetFloat("_Cull",0);
            if(part=="lens")
            {
                m.SetFloat("_StudioLens",1);
                m.SetFloat("_ActorOpacity",.075f);
                m.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite",0);
                m.renderQueue=(int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            else
            {
                m.SetVector("_StudioTint",part=="gilt"?new Vector4(.88f,.62f,.26f,1):
                    part=="bronze"?new Vector4(.42f,.285f,.17f,1):new Vector4(.125f,.107f,.10f,1));
                m.SetFloat("_HallGloss",1.25f);
                m.SetFloat("_LeatherShine",.19f);
            }
            return m;
        }

        internal bool SchoolFitted => asset != null && asset.School!=null;
        internal string PreviewMotion()
        {
            if(HasSequence("Walk"))return "Walk";
            if(asset.Animations!=null)
                foreach(var entry in asset.Animations.Sequences)
                    if(entry.Value.CanSample && entry.Value.EndSeconds>.2f)return entry.Key;
            return null;
        }
        internal int StudentHouse { get; private set; } = -1;

        // Preserve the original material indices so the map and class overrides
        // still select faces, hair, hands and story props independently.
        private sealed class SchoolWardrobe
        {
            internal int house;
            private FacultyMaterials faculty;
            private readonly List<Material> optics=new();
            private readonly List<Texture2D> portraitAtlases=new();
            private Material portraitShoes;

            private void Portrait(Material[] slots,int index,string key)
            {
                var source=Resources.Load<TextAsset>("School/"+key);
                if(!source)return;
                try
                {
                    var atlas=new Texture2D(2,2,TextureFormat.RGBA32,true){
                        name=key,anisoLevel=4,filterMode=FilterMode.Trilinear,mipMapBias=-.35f
                    };
                    if(!atlas.LoadImage(source.bytes,true))
                    {
                        UnityEngine.Object.Destroy(atlas);
                        return;
                    }
                    portraitAtlases.Add(atlas);
                    var original=slots[index];
                    var surface=new Material(original){name=original.name,mainTexture=atlas};
                    surface.SetFloat("_HallGloss",index==2?.32f:.075f);
                    if(index==2)
                    {
                        // The back of the hairstyle is a single sheet. From
                        // the front its inner face is visible behind the jaw.
                        surface.SetFloat("_Cull",(float)UnityEngine.Rendering.CullMode.Off);
                        surface.SetFloat("_LeatherShine",.065f);
                    }
                    optics.Add(surface);
                    slots[index]=surface;
                }
                finally {Resources.UnloadAsset(source);}
            }
            internal string[] parts;
            private static readonly Dictionary<string,Material> materials=new();
            private static Texture2D[] fabrics;
            private static int clients;
            private static readonly Vector4[] trim={
                new(1.24f,.18f,.24f,1),new(.10f,.88f,.53f,1),
                new(1.6f,1.04f,.16f,1),new(.20f,.59f,1.34f,1)
            };

            internal static SchoolWardrobe Load(Asset owner)
            {
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--cast-original")>=0)return null;
                string name=owner.Mesh.name;
                if(!name.StartsWith("sk",StringComparison.OrdinalIgnoreCase)) return null;
                var file=Resources.Load<TextAsset>("School/"+name);
                bool adult=!file;
                if(adult)file=Resources.Load<TextAsset>("Faculty/"+name);
                if(!file) return null;
                try
                {
                    using var r=new BinaryReader(new MemoryStream(file.bytes,false));
                    var fit=new SchoolWardrobe();
                    var rig=SchoolRig.Map(r,Array.ConvertAll(owner.Model.Bones,b=>b.Name),out fit.house);
                    int count=r.ReadInt32();
                    var vertices=new Vector3[count];
                    var normals=new Vector3[count];
                    var uv=new Vector2[count];
                    var tones=new Vector2[count];
                    var weights=new BoneWeight[count];
                    for(int i=0;i<count;i++)
                    {
                        vertices[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                        normals[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                        uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle());
                        weights[i]=new BoneWeight {
                            boneIndex0=rig[r.ReadUInt16()],boneIndex1=rig[r.ReadUInt16()],
                            boneIndex2=rig[r.ReadUInt16()],boneIndex3=rig[r.ReadUInt16()],
                            weight0=r.ReadSingle(),weight1=r.ReadSingle(),weight2=r.ReadSingle(),weight3=r.ReadSingle()
                        };
                        tones[i].x=r.ReadSingle()-1;
                    }
                    var parts=new List<string>();
                    var faces=new List<int[]>();
                    for(int i=0;i<owner.Slots.Length;i++){parts.Add(null);faces.Add(Array.Empty<int>());}
                    int groups=r.ReadInt32();
                    for(int i=0;i<groups;i++)
                    {
                        var label=r.ReadString();
                        int[] ids=new int[r.ReadInt32()];
                        for(int j=0;j<ids.Length;j++) ids[j]=r.ReadUInt16();
                        if(int.TryParse(label,out int index))faces[index]=ids;
                        else {parts.Add(label);faces.Add(ids);}
                    }
                    fit.parts=parts.ToArray();
                    foreach(var surface in owner.Slots)
                        if(surface && surface.HasProperty("_StudioCloth"))surface.SetFloat("_StudioCloth",1);
                    if(adult)
                    {
                        FacultyMaterials.PreserveHair(owner,ref vertices,ref normals,ref uv,ref tones,ref weights,faces);
                        fit.faculty=new FacultyMaterials(owner,fit.parts);
                    }
                    else if(fit.house>=0)
                    {
                        EnsureFabrics();
                        clients++;
                        Array.Resize(ref owner.Slots,parts.Count);
                        fit.Assign(owner.Slots,fit.house);
                        if(name=="skhermioneMesh")
                        {
                            fit.Portrait(owner.Slots,0,"PortraitFace");
                            fit.Portrait(owner.Slots,2,"PortraitHair");
                            int shoes=parts.IndexOf("oxford");
                            var leather=new Material(owner.Slots[shoes]){name="School/oxford"};
                            leather.SetFloat("_LeatherShine",.14f);
                            leather.SetVector("_StudioTint",new Vector4(.16f,.135f,.122f,1));
                            fit.optics.Add(leather);
                            fit.portraitShoes=leather;
                            owner.Slots[shoes]=leather;
                        }
                    }
                    else if(parts.Count>owner.Slots.Length)
                    {
                        int first=owner.Slots.Length;
                        Array.Resize(ref owner.Slots,parts.Count);
                        for(int i=first;i<parts.Count;i++)
                        {
                            var mat=Optics(parts[i]);
                            mat.name="School/"+parts[i];
                            if(parts[i]=="graphite" && name.Equals("skmoaningmyrtleMesh",StringComparison.OrdinalIgnoreCase))
                            {
                                mat.SetVector("_StudioTint",new Vector4(.46f,.57f,.64f,1));
                                mat.SetFloat("_ActorOpacity",.44f);
                                mat.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                                mat.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                                mat.SetFloat("_ZWrite",0);
                                mat.renderQueue=(int)UnityEngine.Rendering.RenderQueue.Transparent;
                            }
                            fit.optics.Add(mat);
                            owner.Slots[i]=mat;
                        }
                    }
                    var mesh=owner.Mesh;
                    var bind=mesh.bindposes;
                    mesh.Clear();
                    mesh.vertices=vertices;
                    mesh.normals=normals;
                    mesh.uv=uv;
                    mesh.uv2=tones;
                    mesh.bindposes=bind;
                    mesh.boneWeights=weights;
                    mesh.subMeshCount=faces.Count;
                    for(int i=0;i<faces.Count;i++)mesh.SetTriangles(faces[i],i,false);
                    mesh.RecalculateBounds();
                    return fit;
                }
                finally {Resources.UnloadAsset(file);}
            }

            private static void EnsureFabrics()
            {
                if(fabrics!=null)return;
                var data=Resources.Load<TextAsset>("School/Fabrics");
                using var r=new BinaryReader(new MemoryStream(data.bytes,false));
                fabrics=new Texture2D[6];
                for(int i=0;i<fabrics.Length;i++)
                {
                    var tex=new Texture2D(2,2,TextureFormat.RGBA32,true){filterMode=FilterMode.Trilinear};
                    tex.wrapMode=i<2?TextureWrapMode.Repeat:TextureWrapMode.Clamp;
                    if(!tex.LoadImage(r.ReadBytes(r.ReadInt32()),true))throw new InvalidDataException("School fabric "+i);
                    fabrics[i]=tex;
                }
                Resources.UnloadAsset(data);
            }

            internal void Assign(Material[] slots,int faculty)
            {
                for(int i=0;i<parts.Length;i++)
                {
                    string part=parts[i];
                    if(part==null) continue;
                    string label="School/"+part+((part=="trim"||part=="crest"||part=="knit")?faculty.ToString():"");
                    if(!materials.TryGetValue(label,out var mat))
                    {
                        mat=new Material(Resources.Load<Shader>("Hp2MeshLighting")){name=label};
                        mat.SetFloat("_Cull",0);
                        mat.SetFloat("_StudioCloth",1);
                        mat.SetFloat("_HallGloss",.055f);
                        var tint=Vector4.one;
                        switch(part)
                        {
                            case "wool":
                            case "trim":
                                mat.mainTexture=fabrics[0];
                                tint=part=="wool"?new Vector4(.34f,.37f,.425f,1):Vector4.Lerp(trim[faculty],new(.35f,.35f,.39f,1),.28f);
                                mat.SetFloat("_StudioCloth",1);
                                mat.SetFloat("_HallGloss",.025f);
                                break;
                            case "crest":mat.mainTexture=fabrics[2+faculty];mat.SetFloat("_Masked",1);mat.SetFloat("_Cutoff",.5f);break;
                            case "knit":mat.mainTexture=fabrics[1];tint=Vector4.Lerp(new(.54f,.53f,.54f,1),trim[faculty],.42f);break;
                            case "collar":tint=new(.9f,.86f,.77f,1);break;
                            case "twill":tint=new(.28f,.26f,.25f,1);break;
                            case "skirt":
                            case "hem":
                                mat.mainTexture=fabrics[0];
                                mat.SetFloat("_StudioCloth",1);
                                tint=part=="skirt"?new(.78f,.80f,.88f,1):new(.53f,.54f,.61f,1);
                                break;
                            case "tights":tint=new(.28f,.24f,.23f,1);break;
                            case "rib":mat.mainTexture=fabrics[1];tint=new(.59f,.61f,.68f,1);break;
                            case "oxford":tint=new(.11f,.095f,.09f,1);mat.SetFloat("_HallGloss",.62f);break;
                            case "leather":tint=new(.19f,.115f,.085f,1);mat.SetFloat("_HallGloss",.54f);break;
                            case "sole":tint=new(.08f,.065f,.06f,1);break;
                            default:throw new InvalidDataException(part);
                        }
                        mat.SetVector("_StudioTint",tint);
                        materials.Add(label,mat);
                    }
                    slots[i]=part=="oxford" && portraitShoes ? portraitShoes : mat;
                }
            }

            internal void Release()
            {
                foreach(var m in optics)UnityEngine.Object.Destroy(m);
                foreach(var t in portraitAtlases)UnityEngine.Object.Destroy(t);
                faculty?.Release();
                if(house<0 || --clients>0)return;
                foreach(var mat in materials.Values) UnityEngine.Object.Destroy(mat);
                materials.Clear();
                foreach(var tex in fabrics) UnityEngine.Object.Destroy(tex);
                fabrics=null;
            }
        }

        internal void DressStudent(Dictionary<int,PlacedModelDefaults.SkinReference> resolved)
        {
            var fit=asset.School;
            if(fit==null || fit.house<0)return;
            int house=fit.house;
            if(asset.Mesh.name.StartsWith("skhp2_gen",StringComparison.OrdinalIgnoreCase))
            {
                foreach(int slot in new[]{0,-1,1})
                    if(resolved.TryGetValue(slot,out var skin))
                        house=SchoolRig.House(skin.Package.ObjectName(skin.Index),house);
            }
            var slots=Renderer.sharedMaterials;
            if(asset.Mesh.name=="skhp2_genmale2Mesh" || asset.Mesh.name=="skhp2_genfemale2Mesh")
            {
                string prefix=asset.Mesh.name.Replace("2Mesh","1_1Tex");
                for(int i=0;i<2;i++)
                {
                    if(slots[i] && slots[i].name!="S_Pawn")continue;
                    int index=Array.FindIndex(asset.Package.Exports,e=>e.Name==prefix+i);
                    if(index>=0)slots[i]=asset.Materials.MaterialFor(index+1,asset.Model.Materials[i].Flags);
                }
            }
            fit.Assign(slots,house);
            ShadowSlotsChanged();
            Renderer.sharedMaterials=slots;
            StudentHouse=house;
            if(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HP2_MECH_QA_FILE")))
                Debug.Log($"SCHOOL fitted {asset.Mesh.name} house={house} vertices={asset.Mesh.vertexCount}");
        }
    }
}
