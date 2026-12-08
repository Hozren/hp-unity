using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class AragogSmallSpiders
    {
        [Serializable] internal sealed class Small
        {
            public Vector3 position;
            public string group, placed, visual;
            public float speed,scale,hideAt;
            public bool dead;
            [NonSerialized] public Transform body;
            [NonSerialized] public CharacterModel model;
        }
        private sealed class Marker
        {
            public ActorProperties data, spawner;
            public float next;
        }
        private readonly Transform root;
        private readonly CharacterController player;
        private readonly List<Small> spiders=new List<Small>();
        private readonly List<Marker> markers=new List<Marker>();
        private readonly UnrealPackage models;
        private readonly PackageExport mesh;
        private int additional;
        internal AragogSmallSpiders(UnrealPackage map,UnrealPackage game,Transform root,CharacterController player)
        {
            this.root=root; this.player=player;
            models=UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(game.Path),"HPModels.u"));
            new ClassModelCatalog(game,models).TryFind("SpiderSmall",out mesh);
            if(mesh==null) return;
            var spawners=new List<ActorProperties>();
            foreach(var a in LevelActors.InLevel(map))
            {
                string type=map.ClassName(a);
                if(type!="SpiderSmall" && type!="SpiderMarker" && type!="SpiderSpawner") continue;
                var p=ActorProperties.Read(map,a);
                if(type=="SpiderMarker" && p.SmallSpiderCount>0) markers.Add(new Marker{data=p,next=p.SpiderCheckTime});
                if(type=="SpiderSpawner" && p.SpiderVariants!=null) spawners.Add(p);
                if(type=="SpiderSmall")
                {
                    var placed=root.Find(a.Name);
                    if(placed) Create(new Small{position=placed.position,placed=a.Name,group=p.SpiderGroup,speed=105*.0254f,scale=placed.localScale.x});
                }
            }
            foreach(var m in markers)
                foreach(var s in spawners)
                    if(m.spawner==null || Vector3.Distance(s.Position,m.data.Position)<Vector3.Distance(m.spawner.Position,m.data.Position)) m.spawner=s;
        }
        private void Create(Small s)
        {
            s.body=string.IsNullOrEmpty(s.placed)?new GameObject("SpiderSmall").transform:root.Find(s.placed);
            if(!s.body) return;
            s.body.SetParent(root,false);
            s.body.position=s.position;s.body.localScale=Vector3.one*s.scale;s.body.gameObject.SetActive(true);
            s.model=s.body.GetComponentInChildren<CharacterModel>(true);
            if(!s.model) s.model=CharacterModel.Create(models,mesh,s.body);
            if (string.IsNullOrEmpty(s.visual)) s.model.PlaySequence(s.dead?"Idle":"Walk",true);
            else s.model.RestoreCheckpoint(s.visual);
            spiders.Add(s);
        }
        internal void Increase(int amount) => additional+=amount;
        internal void Advance()
        {
            foreach(var m in markers)
            {
                m.next-=Time.deltaTime;
                if(m.next>0 || m.spawner==null) continue;
                m.next=m.data.SpiderCheckTime;
                int present=spiders.FindAll(s=>s.group==m.data.SpiderGroup).Count;
                for(int i=present;i<m.data.SmallSpiderCount+additional;i++)
                {
                    var variants=m.spawner.SpiderVariants;
                    var row=variants[UnityEngine.Random.Range(0,variants.Length)];
                    if(row==null||row.Length<40) continue;
                    Create(new Small{group=m.data.SpiderGroup,position=m.spawner.Position,scale=BitConverter.ToSingle(row,row.Length-16),
                        speed=BitConverter.ToSingle(row,4)*.0254f});
                }
            }
            for(int i=spiders.Count-1;i>=0;i--)
            {
                var s=spiders[i];
                if(s.dead)
                {
                    s.hideAt-=Time.deltaTime;
                    if(s.hideAt<=0) { Hide(s);spiders.RemoveAt(i); }
                    continue;
                }
                var delta=Vector3.ProjectOnPlane(player.transform.position-s.body.position,Vector3.up);
                if(delta.magnitude>350*.0254f) continue;
                if(delta.magnitude<player.radius+.25f && player.velocity.sqrMagnitude>.02f)
                { s.dead=true;s.hideAt=.5f;s.model.PlaySequence("Idle",true);continue; }
                if(delta.sqrMagnitude<.15f) continue;
                s.body.rotation=Quaternion.LookRotation(delta);
                s.body.position+=delta.normalized*Mathf.Min(delta.magnitude,s.speed*Time.deltaTime);
            }
        }
        private static void Hide(Small s)
        {
            if(!s.body) return;
            if(string.IsNullOrEmpty(s.placed)) UnityEngine.Object.Destroy(s.body.gameObject);
            else s.body.gameObject.SetActive(false);
        }
        internal List<Small> Capture()
        {
            foreach (var s in spiders)
            {
                s.position=s.body.position;
                s.visual = string.IsNullOrEmpty(s.placed) ? s.model.CaptureVisualState() : null;
            }
            return spiders;
        }
        internal void Restore(List<Small> snapshot,int extras)
        {
            Clear();additional=extras;
            if(snapshot!=null) foreach(var s in snapshot) Create(s);
        }
        internal void Clear()
        {
            foreach(var s in spiders) Hide(s);
            spiders.Clear();
        }
    }
}
