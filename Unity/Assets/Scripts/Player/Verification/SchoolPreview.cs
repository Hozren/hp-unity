using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Hp2.Models;
using Hp2.Packages;
using Hp2.Actors;

namespace Hp2.Player
{
    // Opt-in player verification, with original class defaults and isolated camera.
    internal static class SchoolPreview
    {
        internal static IEnumerator Render(string folder,string output)
        {
            Directory.CreateDirectory(output);
            UnrealPackage Read(string f)=>UnrealPackage.Open(Path.Combine(folder,"System",f+".u"));
            var game=Read("hgame");
            var models=Read("HPModels");
            var props=Read("HProps");
            var defaults=new PlacedModelDefaults(game,props,models,Read("Engine"));
            var catalog=new ClassModelCatalog(game,models);
            var root=new GameObject("School preview");
            var wardrobe=root.AddComponent<WorldCharacterModels>();
            var cam=root.AddComponent<Camera>();
            cam.enabled=false;
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=new Color(.41f,.46f,.51f);
            cam.orthographic=true;
            cam.nearClipPlane=.01f;
            cam.farClipPlane=50;
            var rt=new RenderTexture(384,480,24);
            cam.targetTexture=rt;
            var pixels=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var jobs=new List<(string label,PackageExport mesh)>();
            foreach(var e in game.Exports)
            {
                if(game.ClassName(e)!="Class" || !catalog.TryFind(e.Name,out var mesh))continue;
                if(!Resources.Load<TextAsset>("School/"+mesh.Name))continue;
                jobs.Add((e.Name,mesh));
                seen.Add(mesh.Name);
            }
            foreach(var e in models.Exports)
                if(models.ClassName(e)=="SkeletalMesh" && !seen.Contains(e.Name) && Resources.Load<TextAsset>("School/"+e.Name))
                    jobs.Add((e.Name,e));
            var bake=new Mesh();
            bool review=Environment.GetCommandLineArgs().Contains("--cast-review");
            bool original=Environment.GetCommandLineArgs().Contains("--cast-original");
            bool fitting=Environment.GetCommandLineArgs().Contains("--fit-audit");
            if(fitting)
            {
                jobs=jobs.GroupBy(j=>j.mesh.Name).Select(g=>g.First()).ToList();
                jobs.Add(("Harry",models.Exports.First(e=>e.Name.Equals("skharryMesh",StringComparison.OrdinalIgnoreCase))));
            }
            if(review)
                foreach(var e in models.Exports)
                    if(models.ClassName(e)=="SkeletalMesh" && Resources.Load<TextAsset>("Faculty/"+e.Name))
                        jobs.Add((e.Name,e));
            int failures=0;
            foreach(var job in jobs)
            {
                var actor=new GameObject(job.label);
                try
                {
                    var model=CharacterModel.Create(models,job.mesh,actor.transform);
                    wardrobe.DressModel(model,defaults.Get("HGame",job.label),new ActorProperties());
                    var skin=model.Renderer;
                    if(fitting && job.label=="Harry")model.WearStudio();
                    else if(fitting && model.StudentHouse<0)
                    {
                        actor.SetActive(false);
                        UnityEngine.Object.Destroy(actor);
                        continue;
                    }
                    if((!original && !model.SchoolFitted && !fitting) || skin.bones.Length!=skin.sharedMesh.bindposes.Length)
                        throw new InvalidDataException(job.label);
                    var slots=skin.sharedMaterials;
                    var text=string.Join(",",slots.Select(s=>s?s.name:"null"));
                    var clip=model.HasSequence("Idle")?"Idle":model.HasSequence("Idle1")?"Idle1":null;
                    if(clip!=null)model.PlaySequence(clip,true);
                    skin.updateWhenOffscreen=true;
                    skin.BakeMesh(bake,false);
                    var center=skin.transform.TransformPoint(bake.bounds.center);
                    var local=Vector3.Scale(bake.bounds.size,skin.transform.lossyScale);
                    float span=Mathf.Max(Mathf.Abs(local.y),Mathf.Abs(local.x)*1.25f,Mathf.Abs(local.z));
                    if(!float.IsFinite(span)||span<.01f)throw new InvalidDataException("Bad size");
                    cam.orthographicSize=span*.59f;
                    var light=new MaterialPropertyBlock();
                    light.SetVector("_ZoneAmbient",new Vector4(.77f,.75f,.73f,.65f));
                    light.SetVectorArray("_SourcePosition",new[]{new Vector4(center.x+2,center.y+4,center.z+3,15),Vector4.zero,Vector4.zero});
                    light.SetVectorArray("_SourceColor",new[]{new Vector4(.48f,.46f,.42f,.1f),Vector4.zero,Vector4.zero});
                    skin.SetPropertyBlock(light);
                    bool infirmary=job.mesh.Name.Equals("skHermioneInfimaryMesh",StringComparison.OrdinalIgnoreCase);
                    void Shot(int side)
                    {
                        var axis=new Vector3(.13f,.075f,side==0 || side>=12?1:-1);
                        if(fitting)axis=side>=100?new Vector3(side%2==0?.05f:.58f,.04f,-1):new Vector3(side==32?.68f:.07f,-.11f,1);
                        if(review && side>=20)axis=side==21?new Vector3(.86f,.1f,.52f):side==22?new Vector3(-.27f,.24f,-1):new Vector3(.08f,.045f,1);
                        if(review && infirmary && side>=20)axis.y=.68f;
                        var direction=skin.transform.TransformDirection(axis);
                        cam.transform.position=center+direction*8;
                        cam.transform.LookAt(center,skin.transform.up);
                        cam.Render();
                        RenderTexture.active=rt;
                        pixels.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                        pixels.Apply();
                        RenderTexture.active=null;
                        File.WriteAllBytes(Path.Combine(output,job.label+"-"+side+".png"),pixels.EncodeToPNG());
                    }
                    if(fitting)
                    {
                        var pose=new GameObject("Fit sample");
                        pose.transform.SetParent(skin.transform,false);
                        var filter=pose.AddComponent<MeshFilter>();
                        var still=pose.AddComponent<MeshRenderer>();
                        still.sharedMaterials=slots;
                        still.SetPropertyBlock(light);
                        skin.enabled=false;
                        var head=skin.bones.First(t=>t.name.EndsWith(" Head",StringComparison.OrdinalIgnoreCase));
                        var neck=skin.bones.First(t=>t.name.EndsWith(" Neck",StringComparison.OrdinalIgnoreCase));
                        var origin=center;
                        center=neck.position+skin.transform.up*span*.033f;
                        cam.orthographicSize=span*.125f;
                        var rest=head.localRotation;
                        for(int i=0;i<3;i++)
                        {
                            head.localRotation=rest;
                            head.Rotate(skin.transform.right,i==0?0:-29,Space.World);
                            skin.BakeMesh(bake,false);
                            filter.sharedMesh=bake;
                            Shot(30+i);
                        }
                        head.localRotation=rest;
                        center=origin;
                        cam.orthographicSize=span*.59f;
                        var restPoints=skin.sharedMesh.vertices;
                        var back=new Mesh();
                        back.vertices=restPoints;
                        back.uv=skin.sharedMesh.uv;
                        back.uv2=skin.sharedMesh.uv2;
                        back.subMeshCount=slots.Length;
                        for(int s=0;s<slots.Length;s++)
                        {
                            if(!slots[s] || !(slots[s].name=="School/wool" || slots[s].name.StartsWith("School/trim") || slots[s].name=="school16_wool.jpg"))continue;
                            var tris=skin.sharedMesh.GetTriangles(s);
                            var selected=new List<int>();
                            for(int j=0;j<tris.Length;j+=3)
                            {
                                var p=(restPoints[tris[j]]+restPoints[tris[j+1]]+restPoints[tris[j+2]])/3;
                                if(p.z>=-.04f || p.y>.88f)continue;
                                selected.Add(tris[j]);selected.Add(tris[j+1]);selected.Add(tris[j+2]);
                            }
                            back.SetTriangles(selected,s);
                        }
                        int samples=0;
                        foreach(string gait in new[]{"Walk","Run"})
                        {
                            if(gait=="Run" && !model.HasSequence(gait))continue;
                            if(!model.PlaySequence(gait,true))throw new InvalidDataException("Missing "+gait);
                            for(int i=0;i<16;i++)
                            {
                                model.SeekNormalizedPhase(i/16f);
                                skin.BakeMesh(bake,false);
                                filter.sharedMesh=bake;
                                int id=(gait=="Walk"?100:200)+2*i;
                                Shot(id);
                                Shot(id+1);
                                back.vertices=bake.vertices;
                                back.normals=bake.normals;
                                back.RecalculateBounds();
                                filter.sharedMesh=back;
                                Shot(id+200);Shot(id+201);
                                samples++;
                            }
                        }
                        UnityEngine.Object.Destroy(back);
                        Debug.Log($"FIT {job.label} {job.mesh.Name} {samples}");
                        actor.SetActive(false);
                        UnityEngine.Object.Destroy(actor);
                        continue;
                    }
                    Shot(0);
                    Shot(1);
                    if(review)
                    {
                        var head=skin.bones.FirstOrDefault(b=>b && b.name.EndsWith(" Head",StringComparison.OrdinalIgnoreCase));
                        float h=Mathf.Abs(local.y);
                        center=head?head.position+skin.transform.up*h*.067f:center+skin.transform.up*h*.395f;
                        cam.orthographicSize=h*.184f;
                        if(infirmary)
                        {
                            center=skin.transform.TransformPoint(new Vector3(-1.21f,1.15f,0));
                            cam.orthographicSize=h*.27f;
                        }
                        Shot(20);Shot(21);Shot(22);
                        Debug.Log($"PORTRAIT {job.label} {job.mesh.Name} {original}");
                        actor.SetActive(false);
                        UnityEngine.Object.Destroy(actor);
                        continue;
                    }
                    string motion=model.PreviewMotion();
                    bool walk=motion=="Walk";
                    if(motion!=null && model.PlaySequence(motion,true))
                    {
                        // Camera.Render can reuse a skinned pose for the entire frame.
                        // Draw each CPU sample directly in the original renderer's space.
                        var pose=new GameObject("Motion sample");
                        pose.transform.SetParent(skin.transform,false);
                        var filter=pose.AddComponent<MeshFilter>();
                        var still=pose.AddComponent<MeshRenderer>();
                        still.sharedMaterials=slots;
                        still.SetPropertyBlock(light);
                        skin.enabled=false;
                        skin.BakeMesh(bake,false);
                        filter.sharedMesh=bake;
                        var a=bake.vertices;
                        Shot(2);
                        model.SeekNormalizedPhase(.37f);
                        skin.BakeMesh(bake,false);
                        var b=bake.vertices;
                        Shot(3);
                        if(slots.Any(m=>m && m.name=="School/skirt"))
                        {
                            int skirt=Array.FindIndex(slots,m=>m && m.name=="School/skirt");
                            var panel=skin.sharedMesh.GetTriangles(skirt);
                            foreach(string gait in new[]{"Walk","Run"})
                            {
                                if(!model.PlaySequence(gait,true))throw new InvalidDataException("Missing "+gait);
                                Vector3[] first=null;
                                float range=0;
                                for(int frame=0;frame<4;frame++)
                                {
                                    model.SeekNormalizedPhase(.08f+.25f*frame);
                                    skin.BakeMesh(bake,false);
                                    var now=bake.vertices;
                                    first??=now;
                                    foreach(int v in panel)range=Mathf.Max(range,(now[v]-first[v]).magnitude);
                                    Shot((gait=="Walk"?4:8)+frame);
                                    Shot((gait=="Walk"?12:16)+frame);
                                }
                                Debug.Log($"PLEATS {job.label} {gait} {range}");
                                if(!float.IsFinite(range)||range<.01f)throw new InvalidDataException("Static skirt");
                            }
                        }
                        float displacement=0;
                        for(int i=0;i<b.Length;i++) displacement=Math.Max(displacement,(a[i]-b[i]).magnitude);
                        Debug.Log($"MOTION {job.label} {motion} {displacement}");
                        if(!float.IsFinite(displacement) || (walk && displacement<.001f)) throw new InvalidDataException("No movement");
                    }
                    Debug.Log($"SCHOOL {job.label} {job.mesh.Name} {model.StudentHouse} {skin.sharedMesh.vertexCount} {walk} {text}");
                }
                catch(Exception ex){Debug.LogError("SCHOOL FAIL "+job.label+" "+ex);failures++;}
                actor.SetActive(false);
                UnityEngine.Object.Destroy(actor);
                yield return null;
            }
            Debug.Log($"SCHOOL END count={jobs.Count} errors={failures}");
            Application.Quit(failures==0?0:1);
        }
    }
}
