using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Hp2.Preview;
public sealed class LocalCastleSecondCeremony : MonoBehaviour {
 [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)] static void Boot(){if(Environment.GetCommandLineArgs().Contains("--walk-second-ceremony"))DontDestroyOnLoad(new GameObject("Ceremony input").AddComponent<LocalCastleSecondCeremony>());}
 MapPreview map;PreviewMovement move;string level;NavMeshDataInstance nav;Vector3[] corners;int at;string stage;float next, planAt;Vector3 last;float progress;string dir;
 void Update(){
 if(!map)map=UnityEngine.Object.FindFirstObjectByType<MapPreview>();if(!map)return;
 string name=Path.GetFileNameWithoutExtension(map.MapPath);if(name!=level){dir=Environment.GetEnvironmentVariable("FOOT_FOLDER");level=name;move=map.GetComponentInChildren<PreviewMovement>(true);corners=null;stage="";if(nav.valid)nav.Remove(); Debug.Log("RETURN INPUT MAP "+level+" state="+map.State.Current+" previous="+map.PreviousLevelAtLoad+" at="+(move?move.transform.position.ToString():"none"));if(name=="Grandstaircase_hub"){ScreenCapture.CaptureScreenshot(Path.Combine(dir,"Grandstaircase.png"));Invoke("Done",1);}}
 if(!move||level=="Grandstaircase_hub")return;
 if(Time.time>next){next=Time.time+3;Debug.Log("RETURN INPUT "+level+" "+move.transform.position.ToString("F2")+" control="+move.enabled+" goal="+stage+" next="+at+"/"+(corners==null?0:corners.Length)+" objective="+map.State.ObjectiveId);}
 if(!move.enabled)return;move.ReplayInput=true; Vector3 target;string dest;
 if(level=="Entryhall_hub"){
 bool before=map.State.Current=="GState095";if(before && map.State.ObjectiveId!="PC_Hry_GoToHPc1_01")return;
 dest=before?"ThirdCeremony":"GrandStaircaseDoor";target=before?new Vector3(-27.33f,.36f,-44.06f):new Vector3(-88.05f,9.13f,-17.79f);}
 else if(level=="BeanRewardRoom"){dest="beans";target=new Vector3(30,-19,-.88f);} else return;
 if(stage!=dest){corners=null;stage=dest;ScreenCapture.CaptureScreenshot(Path.Combine(dir,dest+".png"));}
 var pos=move.transform.position;if(corners==null||Time.time>planAt){
 if(!nav.valid){var sources=new List<NavMeshBuildSource>();foreach(var c in map.GetComponentsInChildren<MeshCollider>())if(c.enabled&&c.sharedMesh&&!c.isTrigger&&c.gameObject.layer!=2)sources.Add(new NavMeshBuildSource{shape=NavMeshBuildSourceShape.Mesh,sourceObject=c.sharedMesh,transform=c.transform.localToWorldMatrix,area=0});
 var cfg=NavMesh.GetSettingsByIndex(0);cfg.agentRadius=.42f;cfg.agentHeight=1.8f;cfg.agentClimb=.72f;cfg.agentSlope=52;cfg.overrideVoxelSize=true;cfg.voxelSize=.12f;
 var data=NavMeshBuilder.BuildNavMeshData(cfg,sources,new Bounds(Vector3.zero,new Vector3(320,180,360)),Vector3.zero,Quaternion.identity);nav=NavMesh.AddNavMeshData(data);}
 NavMeshHit from,to;var p=new NavMeshPath();if(!NavMesh.SamplePosition(pos,out from,4,-1)||!NavMesh.SamplePosition(target,out to,4,-1)||!NavMesh.CalculatePath(from.position,to.position,-1,p)){Debug.LogWarning("RETURN no path "+dest);enabled=false;return;}corners=p.corners;if(stage=="GrandStaircaseDoor" || stage=="ThirdCeremony")corners=corners.Concat(new[]{target}).ToArray();if(stage=="Quidditch" && p.status==NavMeshPathStatus.PathPartial)corners=corners.Concat(new[]{new Vector3(-.1f,1f,42.5f),target}).ToArray();at=corners.Length>1?1:0;planAt=Time.time+12;last=pos;progress=Time.time;Debug.Log("RETURN PATH "+dest+" "+p.status+" "+string.Join(" ",corners.Select(x=>x.ToString("F1")).ToArray()));}
 if(at>=corners.Length)return;var v=corners[at]-pos;v.y=0;if(v.magnitude<.28f){at++;return;}var local=move.transform.InverseTransformDirection(v.normalized);
 bool hop=false;if((pos-last).sqrMagnitude>.04){last=pos;progress=Time.time;}else if(Time.time-progress>.8f)hop=true;
 move.ApplyInput(new Vector2(local.x,local.z),hop,0,0,Mathf.Min(Time.deltaTime,.04f));
 }void Done(){Application.Quit();}
}


