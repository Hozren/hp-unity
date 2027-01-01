using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hp2.Models
{
    public sealed partial class CharacterModel
    {
        private StudioSkin studio;
        private sealed class StudioSkin : IDisposable
        {
            public readonly Mesh mesh = new Mesh { name="HarryStudio V12" };
            public readonly List<Material> slots = new List<Material>();
            private readonly Dictionary<string,Texture2D> images = new Dictionary<string,Texture2D>();

            public void Read(BinaryReader r, Transform[] bones, Mesh original)
            {
                var rig=StudioBuffer.ReadRig(r,Array.ConvertAll(bones,b=>b.name));
                int count=r.ReadInt32();
                var pos=new Vector3[count];
                var normals=new Vector3[count];
                var uv=new Vector2[count];
                var tone=new Vector2[count];
                var weights=new BoneWeight[count];
                for(int i=0;i<count;i++)
                {
                    pos[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    normals[i]=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle());
                    weights[i]=new BoneWeight {
                        boneIndex0=rig[r.ReadByte()],boneIndex1=rig[r.ReadByte()],
                        boneIndex2=rig[r.ReadByte()],boneIndex3=rig[r.ReadByte()],
                        weight0=r.ReadSingle(),weight1=r.ReadSingle(),weight2=r.ReadSingle(),weight3=r.ReadSingle()
                    };
                    tone[i].x=r.ReadSingle()-1;
                }
                if(count>65535) mesh.indexFormat=IndexFormat.UInt32;
                mesh.vertices=pos;
                mesh.normals=normals;
                mesh.uv=uv;
                mesh.uv2=tone;
                mesh.bindposes=original.bindposes;
                mesh.boneWeights=weights;
                int parts=r.ReadInt32();
                mesh.subMeshCount=parts;
                var shader=Resources.Load<Shader>("Hp2MeshLighting");
                int triangles=0;
                for(int i=0;i<parts;i++)
                {
                    var name=r.ReadString();
                    var mat=new Material(shader){name=name};
                    slots.Add(mat);
                    mat.SetVector("_StudioTint",new Vector4(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),1));
                    mat.SetFloat("_StudioCloth",1);
                    // HallGeometry encodes metallic surfaces as .65 + gloss.
                    float finish=name switch
                    {
                        "metal"=>1.36f, "leather"=>.57f,
                        "glass"=>.82f, "Gryffindor_gold.png"=>.17f,
                        "skins.skharrytex2.png"=>.065f, "knitted_fleece_diff_2k.jpg"=>.045f,
                        "skins.skharrytex1.png"=>.045f, "skins.skharrytex0.png"=>.055f,
                        "school16_wool.jpg"=>.025f, "poly_wool_herringbone_diff_2k.jpg"=>.075f, _=>.10f
                    };
                    mat.SetFloat("_HallGloss",finish);
                    if(name=="Gryffindor_gold.png")
                    {
                        mat.SetFloat("_Masked",1);
                        mat.SetFloat("_Cutoff",.5f);
                    }
                    if(name=="glass")
                    {
                        mat.SetFloat("_ActorOpacity",.09f);
                        mat.SetFloat("_StudioLens",1);
                        mat.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);
                        mat.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
                        mat.SetFloat("_ZWrite",0);
                        mat.renderQueue=(int)RenderQueue.Transparent;
                    }
                    int[] indices=new int[r.ReadInt32()];
                    for(int j=0;j<indices.Length;j++) indices[j]=r.ReadInt32();
                    triangles+=indices.Length/3;
                    mesh.SetTriangles(indices,i,false);
                }
                mesh.RecalculateBounds();
                var palette=new Texture2D(64,1,TextureFormat.RGB24,false){filterMode=FilterMode.Point};
                images.Add("solid",palette);
                palette.LoadRawTextureData(r.ReadBytes(192));
                palette.Apply(false,true);
                int n=r.ReadInt32();
                for(int i=0;i<n;i++)
                {
                    string name=r.ReadString();
                    var tex=new Texture2D(2,2,TextureFormat.RGBA32,true){name=name,filterMode=FilterMode.Trilinear};
                    images.Add(name,tex);
                    if(!tex.LoadImage(r.ReadBytes(r.ReadInt32()),true)) throw new InvalidDataException(name);
                    if(name=="Gryffindor_gold.png") tex.wrapMode=TextureWrapMode.Clamp;
                }
                foreach(var mat in slots) mat.mainTexture=images[mat.name.Contains(".")?mat.name:"solid"];
                string version=images.ContainsKey("school16_wool.jpg")?"V16":images.ContainsKey("skins.skharrytex1.png")?"V15":"V14";
                Debug.Log($"HarryStudio {version} vertices={count} triangles={triangles} bones={rig.Length} hood=down");
            }

            public void Dispose()
            {
                foreach(var mat in slots) UnityEngine.Object.Destroy(mat);
                foreach(var tex in images.Values) UnityEngine.Object.Destroy(tex);
                UnityEngine.Object.Destroy(mesh);
            }
        }

        internal void WearStudio()
        {
            if(!asset.Mesh.name.Equals("skharryMesh",StringComparison.OrdinalIgnoreCase) ||
               Array.IndexOf(Environment.GetCommandLineArgs(),"-classicHarry")>=0) return;
            if(asset.Studio==null)
            {
                var data=Resources.Load<TextAsset>("HarryStudio");
                if(!data) return;
                var loaded=new StudioSkin();
                try
                {
                    using var reader=new BinaryReader(new MemoryStream(data.bytes,false));
                    loaded.Read(reader,Bones,asset.Mesh);
                    asset.Studio=loaded;
                }
                catch(Exception error)
                {
                    loaded.Dispose();
                    Debug.LogException(error);
                    return;
                }
                finally { Resources.UnloadAsset(data); }
            }
            studio=asset.Studio;
            Renderer.sharedMesh=studio.mesh;
            Renderer.localBounds=studio.mesh.bounds;
            Renderer.SetSharedMaterials(studio.slots);
            PrepareTrain();
        }
    }
}
