using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hp2.Models
{
    public sealed partial class CharacterModel
    {
        private sealed class FacultyMaterials
        {
            private readonly List<UnityEngine.Object> owned=new();
            public FacultyMaterials(Asset owner,string[] parts)
            {
                var scaler=new Material(Resources.Load<Shader>("FacultyScale"));
                var slots=owner.Slots;
                if(SnapeHair.Applies(owner.Mesh.name))
                {
                    for(int i=0;i<2;i++)
                    {
                        var png=Resources.Load<TextAsset>("Faculty/Snape"+i);
                        var atlas=new Texture2D(2,2,TextureFormat.RGBA32,true){name="Snape"+i,anisoLevel=8,filterMode=FilterMode.Trilinear};
                        owned.Add(atlas);
                        if(!png || !atlas.LoadImage(png.bytes,true))throw new InvalidOperationException(atlas.name);
                        slots[i].mainTexture=atlas;
                        Resources.UnloadAsset(png);
                        Debug.Log($"FACULTY embedded Snape{i} {atlas.width}x{atlas.height}");
                    }
                }
                var atlases=new Dictionary<Texture,Texture>();
                try
                {
                    foreach(var slot in slots)
                    {
                        slot.SetFloat("_Cull",0);
                        var source=slot.mainTexture;
                        if(!source || source.width>=1024 || source.height>=1024)continue;
                        if(!atlases.TryGetValue(source,out var atlas))
                        {
                            var rt=new RenderTexture(source.width*4,source.height*4,0,RenderTextureFormat.ARGB32)
                            {
                                useMipMap=true,autoGenerateMips=false,filterMode=FilterMode.Trilinear,
                                anisoLevel=8,wrapMode=source.wrapMode,name=source.name+" 4x"
                            };
                            owned.Add(rt);
                            var saved=RenderTexture.active;
                            try{ Graphics.Blit(source,rt,scaler);rt.GenerateMips(); }
                            finally{RenderTexture.active=saved;}
                            atlas=rt;
                            atlases.Add(source,atlas);
                        }
                        slot.mainTexture=atlas;
                    }
                }
                finally{UnityEngine.Object.Destroy(scaler);}
                int start=slots.Length;
                Array.Resize(ref slots,parts.Length);
                for(int i=start;i<slots.Length;i++)
                {
                    string part=parts[i];
                    Material m;
                    bool lining=part.StartsWith("lining",StringComparison.Ordinal);
                    if(part is "gilt" or "bronze" or "lens")m=Optics(part);
                    else if(part.StartsWith("hair_",StringComparison.Ordinal)||part.StartsWith("skin_",StringComparison.Ordinal)||part.StartsWith("nail_",StringComparison.Ordinal))
                    {
                        if(!ColorUtility.TryParseHtmlString("#"+part.Substring(5),out var color))
                            throw new ArgumentException(part);
                        m=new Material(Resources.Load<Shader>("Hp2MeshLighting"));
                        m.SetVector("_StudioTint",color);
                        m.SetFloat("_StudioCloth",1);
                        m.SetFloat("_HallGloss",part.StartsWith("hair_",StringComparison.Ordinal)?.055f:.085f);
                        if(part.StartsWith("nail_",StringComparison.Ordinal))m.SetFloat("_LeatherShine",.085f);
                    }
                    else if(lining || part.StartsWith("coat",StringComparison.Ordinal))
                    {
                        m=new Material(slots[int.Parse(part.Substring(lining?6:4))]);
                        m.SetVector("_StudioTint",lining?new Vector4(.76f,.75f,.77f,1):Vector4.one);
                    }
                    else
                    {
                        m=new Material(Resources.Load<Shader>("Hp2MeshLighting"));
                        Vector4 tint=part switch {
                            "black"=>new(.147f,.133f,.14f,1),"hide"=>new(.285f,.179f,.098f,1),
                            "rubber"=>new(.087f,.072f,.065f,1),"oxblood"=>new(.30f,.132f,.092f,1),
                            "welt"=>new(.295f,.206f,.137f,1),"brass"=>new(.8f,.56f,.21f,1),
                            "stocking"=>new(.23f,.198f,.205f,1),_=>throw new ArgumentException(part)
                        };
                        m.SetVector("_StudioTint",tint);
                        m.SetFloat("_HallGloss",part=="brass"?.85f:part=="rubber"?.07f:.52f);
                        if(part is "black" or "oxblood" or "hide" or "brass")
                            m.SetFloat("_LeatherShine",part=="hide"?.09f:.2f);
                    }
                    m.SetFloat("_Cull",0);
                    m.name="Faculty/"+part;
                    owned.Add(m);slots[i]=m;
                }
                owner.Slots=slots;
            }

            internal void Release()
            {
                foreach(var item in owned)UnityEngine.Object.Destroy(item);
            }

            internal static void PreserveHair(Asset owner,ref Vector3[] positions,ref Vector3[] normals,
                ref Vector2[] uv,ref Vector2[] tones,ref BoneWeight[] skin,List<int[]> faces)
            {
                if(!SnapeHair.Applies(owner.Mesh.name))return;
                var tris=new[]{new List<int>()};
                int start=positions.Length;
                var weights=SnapeHair.Append(owner.Mesh.name,owner.Model,ref positions,ref uv,tris);
                if(weights==null)return;
                Array.Resize(ref skin,positions.Length);
                Array.Resize(ref normals,positions.Length);
                Array.Resize(ref tones,positions.Length);
                for(int i=0;i<weights.Count;i++)skin[start+i]=new BoneWeight{boneIndex0=weights[i].boneIndex,weight0=1};
                var ids=tris[0];
                for(int j=0;j<ids.Count;j+=3)
                {
                    int a=ids[j],b=ids[j+1],c=ids[j+2];
                    var n=Vector3.Cross(positions[b]-positions[a],positions[c]-positions[a]);
                    normals[a]+=n;normals[b]+=n;normals[c]+=n;
                }
                for(int j=start;j<positions.Length;j++)normals[j]=normals[j].normalized;
                ids.AddRange(faces[0]);faces[0]=ids.ToArray();
            }
        }
    }
}
