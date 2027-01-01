using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using Hp2.Models;
using Hp2.Packages;

namespace Hp2.Player
{
    // A standalone wardrobe room. Never loads a save or advances the campaign.
    internal sealed class FacultyRoom : MonoBehaviour
    {
        static readonly string[] Keys="ProfMcGonagall ProfSnape ProfDumbledore ProfLockhart Hagrid Filch ProfSprout ProfFlitwick madamepomfrey LuciousMalfoy dumbledore".Split(' ');
        static readonly string[] Labels={"Макгонагалл","Снейп","Дамблдор","Локхарт","Хагрид","Филч","Стебль","Флитвик","Помфри","Люциус Малфой","Дамблдор · вторая модель"};
        readonly CharacterModel[] cast=new CharacterModel[11];
        readonly Vector3[] home=new Vector3[11];
        readonly float[] heights=new float[11];
        readonly string[] rest=new string[11];
        Camera cam;
        int index=-1;
        float yaw,pitch,distance;
        Vector3 target;
        bool labels=true,moving;
        string output;
        Material wood,brass,wall,baseMat;
        Material Finish(float r,float g,float b)
        {
            var m=new Material(Resources.Load<Shader>("FacultyRoom"));
            m.SetVector("_StudioTint",new Vector4(r,g,b,1));

            return m;
        }
        GameObject Shape(PrimitiveType type,Vector3 p,Vector3 size,Material mat)
        {
            var obj=GameObject.CreatePrimitive(type);
            obj.transform.position=p;
            obj.transform.localScale=size;
            obj.GetComponent<Renderer>().sharedMaterial=mat;
            Destroy(obj.GetComponent<Collider>());
            return obj;
        }
        void Box(float x,float y,float z,float w,float h,float d,Material m)=>
            Shape(PrimitiveType.Cube,new Vector3(x,y,z),new Vector3(w,h,d),m);
        void Room()
        {
            wood=Finish(.215f,.135f,.092f);brass=Finish(.71f,.525f,.28f);
            wall=Finish(.108f,.193f,.196f);baseMat=Finish(.09f,.072f,.063f);
            Box(0,-.09f,3,40,.16f,40,wood);
            Box(0,4,-6,40,12,.2f,wall);
            Box(0,4,16,40,12,.2f,wall);
            foreach(float side in new[]{-1f,1f})
            {
                Box(side*12,4,5,.2f,12,22,wall);
                Box(side*11.85f,1,5,.1f,2,22,wood);
                Box(side*11.8f,2,5,.1f,.035f,22,brass);
            }
            Box(0,1,-5.85f,40,2,.1f,baseMat);
            Box(0,2,-5.78f,40,.038f,.1f,brass);
            Box(0,5.45f,-5.78f,40,.06f,.1f,brass);
            for(int i=-12;i<=12;i++)
            {
                float x=i*1.72f;
                Box(x,2.7f,-5.75f,.062f,5.45f,.08f,wood);
                Box(x,3.73f,-5.69f,.012f,3.1f,.02f,brass);
                Box(x,0,3,.012f,.008f,40,baseMat);
                Box(0,0,x,40,.008f,.012f,baseMat);
            }
            Box(0,.78f,-2.84f,11,1.56f,2.8f,baseMat);
            Box(0,1.565f,-2.84f,11,.035f,2.82f,brass);
            Box(0,1.59f,-2.84f,11,.04f,2.82f,wood);
            Box(0,.09f,-1.43f,11,.058f,.05f,wood);
            for(int j=-2;j<=2;j++)
            {
                Box(j*2.16f,.78f,-1.43f,2.08f,1.27f,.045f,wood);
                Box(j*2.16f,.78f,-1.396f,1.99f,1.18f,.037f,baseMat);
            }
            Box(0,.012f,.78f,11,.02f,2.6f,brass);
            Box(0,.036f,.78f,11,.03f,2.6f,baseMat);
        }
        void LightModel(int i)
        {
            var b=new MaterialPropertyBlock();
            Vector3 p=cast[i].transform.parent.position;
            Vector4 Lamp(float x,float y,float z)=>new(p.x+x,p.y+y,p.z+z,12);
            b.SetVector("_ZoneAmbient",new Vector4(.52f,.51f,.54f,.55f));
            b.SetVectorArray("_SourcePosition",new[]{Lamp(2,4,3),Lamp(-3,2,2),Lamp(-1,4,-2)});
            b.SetVectorArray("_SourceColor",new[]{new Vector4(.61f,.54f,.46f,.2f),new Vector4(.27f,.32f,.4f,.2f),new Vector4(.5f,.43f,.36f,.2f)});
            cast[i].Renderer.SetPropertyBlock(b);
        }
        public void Open(string folder,string qa)
        {
            output=qa;
            if(qa!=null)Directory.CreateDirectory(qa);
            cam=GetComponent<Camera>();
            cam.backgroundColor=new Color(.11f,.17f,.18f);
            cam.nearClipPlane=.025f;
            cam.fieldOfView=34;
            Room();
            var models=UnrealPackage.Open(Path.Combine(folder,"System","HPModels.u"));
            var shadow=Finish(.038f,.029f,.023f);
            for(int i=0;i<cast.Length;i++)
            {
                var e=models.Exports.Single(x=>x.Name=="sk"+Keys[i]+"Mesh");
                var anchor=new GameObject(Keys[i]).transform;
                var c=cast[i]=CharacterModel.Create(models,e,anchor);
                c.transform.localRotation=Quaternion.identity;
                c.transform.localPosition=Vector3.zero;
                c.transform.localScale=Vector3.one;
                c.Renderer.updateWhenOffscreen=true;
                rest[i]=new[]{"Idle","Idle1","Stand","Breath","Wait"}.FirstOrDefault(c.HasSequence)??c.PreviewMotion();
                if(rest[i]!=null)c.PlaySequence(rest[i],true);
                var mesh=new Mesh();
                c.Renderer.BakeMesh(mesh,false);
                heights[i]=mesh.bounds.size.y;
                var verts=mesh.vertices;
                int sole=Array.FindIndex(c.Renderer.sharedMaterials,m=>m.name=="Faculty/rubber");
                float low=sole<0?mesh.bounds.min.y:mesh.GetTriangles(sole).Min(j=>verts[j].y);
                c.transform.localPosition=new Vector3(0,-low,0);
                Destroy(mesh);
                home[i]=new Vector3((2-i%5)*2.16f,i<5?1.615f:.054f,i<5?-2.63f:.78f);
                Shape(PrimitiveType.Cylinder,Vector3.up*.004f,new Vector3(i==4?1.5f:.94f,.003f,.66f),shadow).transform.SetParent(anchor,true);
                var slots=c.Renderer.sharedMaterials;
                string materials=string.Join(",",slots.Select(m=>m.name+"@"+m.mainTexture?.width));
                Debug.Log($"FACULTY {Keys[i]} {c.Renderer.sharedMesh.vertexCount} {rest[i]} {materials}");
            }
            View(-1);
            Debug.Log("FACULTY READY");
            if(qa!=null)StartCoroutine(Capture());
        }
        Mesh dressed,isolated;
        void ShoesOnly(bool enabled)
        {
            if(isolated)
            {
                cast[index].Renderer.sharedMesh=dressed;
                Destroy(isolated);
                isolated=null;
            }
            if(!enabled)return;
            var r=cast[index].Renderer;
            dressed=r.sharedMesh;
            isolated=Instantiate(dressed);
            var slots=r.sharedMaterials;
            for(int i=0;i<slots.Length;i++)
                if(slots[i].name is not ("Faculty/rubber" or "Faculty/welt" or "Faculty/black" or "Faculty/hide" or "Faculty/oxblood" or "Faculty/stocking" or "Faculty/brass"))
                    isolated.SetTriangles(Array.Empty<int>(),i,false);
            r.sharedMesh=isolated;
            target=new Vector3(0,.254f,5.65f);
            distance=Keys[index]=="Hagrid"?2.08f:1.46f;
            pitch=12;yaw=65;Position();
        }
        void View(int id)
        {
            ShoesOnly(false);
            index=id;
            for(int i=0;i<cast.Length;i++)
            {
                var anchor=cast[i].transform.parent;
                anchor.gameObject.SetActive(id<0?i<10:i==id);
                anchor.position=id<0?home[i]:new Vector3(0,.012f,5.65f);
                LightModel(i);
            }
            yaw=0;
            pitch=id<0?13:4;
            target=id<0?new Vector3(0,2.17f,-.65f):new Vector3(0,.012f+heights[id]*.49f,5.65f);
            distance=id<0?Mathf.Max(11.4f,19f/cam.aspect):heights[id]*2.06f;
            Position();
        }
        void Position()
        {
            cam.transform.position=target+Quaternion.Euler(-pitch,yaw,0)*Vector3.forward*distance;
            cam.transform.LookAt(target);
        }
        void Portrait(float angle)
        {
            target=cast[index].Bones.First(b=>b.name.Equals("bip01 Head",System.StringComparison.OrdinalIgnoreCase)).position+Vector3.up*.15f;
            distance=Keys[index]=="Hagrid"?1.99f:1.19f;
            yaw=angle;pitch=8;Position();
        }
        void Hand(string side)
        {
            Transform Bone(string n)=>cast[index].Bones.First(b=>b.name=="bip01 "+side+" "+n);
            Vector3 wrist=Bone("Hand").position;
            target=Bone("Finger1").position;
            distance=Mathf.Clamp(Vector3.Distance(wrist,target)*4.9f,.58f,1.45f);
            yaw=side=="L"?-24:24;
            pitch=9;
            Position();
        }
        void Update()
        {
            if(output!=null||!cast[10])return;
            if(Input.GetKeyDown(KeyCode.Escape)){if(index<0)Application.Quit();else View(-1);}
            if(Input.GetKeyDown(KeyCode.Tab)||Input.GetKeyDown(KeyCode.RightArrow))View((index+1)%cast.Length);
            if(Input.GetKeyDown(KeyCode.LeftArrow))View(index<=0?10:index-1);
            if(Input.GetKeyDown(KeyCode.Home))View(-1);
            if(index>=0 && Input.GetKeyDown(KeyCode.K))ShoesOnly(!isolated);
            if(index>=0 && (Input.GetKeyDown(KeyCode.P)||Input.GetKeyDown(KeyCode.G)||Input.GetKeyDown(KeyCode.J)||Input.GetKeyDown(KeyCode.F)))ShoesOnly(false);
            if(index>=0 && Input.GetKeyDown(KeyCode.P))Portrait(18);
            if(index>=0 && Input.GetKeyDown(KeyCode.G))Hand("L");
            if(index>=0 && Input.GetKeyDown(KeyCode.J))Hand("R");
            if(index>=0 && Input.GetKeyDown(KeyCode.F))
            {
                target.y=.012f+heights[index]*.092f;
                distance=heights[index]*.53f;
                pitch=15;yaw=32;
            }
            if(Input.GetKeyDown(KeyCode.H))labels=!labels;
            if(Input.GetKeyDown(KeyCode.Space))
            {
                moving=!moving;
                for(int i=0;i<cast.Length;i++)
                {
                    var clip=moving?cast[i].PreviewMotion():rest[i];
                    if(clip!=null)cast[i].PlaySequence(clip,true);
                }
            }
            if(Input.GetMouseButton(1))
            {
                yaw+=Input.GetAxis("Mouse X")*4;
                pitch=Mathf.Clamp(pitch-Input.GetAxis("Mouse Y")*3,-12,65);
            }
            if(Input.GetMouseButton(2))target-=cam.transform.right*Input.GetAxis("Mouse X")*.08f+cam.transform.up*Input.GetAxis("Mouse Y")*.08f;
            distance=Mathf.Clamp(distance*Mathf.Exp(-Input.mouseScrollDelta.y*.15f),.4f,24);
            float step=Time.unscaledDeltaTime*2.8f;
            if(Input.GetKey(KeyCode.W))target+=cam.transform.forward*step;
            if(Input.GetKey(KeyCode.S))target-=cam.transform.forward*step;
            if(Input.GetKey(KeyCode.A))target-=cam.transform.right*step;
            if(Input.GetKey(KeyCode.D))target+=cam.transform.right*step;
            if(Input.GetKey(KeyCode.Q))target-=Vector3.up*step;
            if(Input.GetKey(KeyCode.E))target+=Vector3.up*step;
            Position();
        }
        void OnGUI()
        {
            if(!labels||!cast[10])return;
            var style=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontSize=Mathf.Clamp(Screen.height/49,13,23)};
            style.normal.textColor=new Color(.96f,.855f,.64f);
            if(index<0)
                for(int i=0;i<10;i++)
                {
                    var p=cam.WorldToScreenPoint(home[i]+(i<5?Vector3.up*(heights[i]+.25f):Vector3.forward*.84f));
                    if(p.z<=0)continue;
                    var rect=new Rect(p.x-78,Screen.height-p.y-(i<5?16:5),156,28);
                    if(GUI.Button(rect,Labels[i],style))View(i);
                }
            else GUI.Label(new Rect(0,12,Screen.width,36),Labels[index],style);
            style.fontSize=Mathf.Clamp(Screen.width/94,11,17);
            GUI.Box(new Rect(0,Screen.height-38,Screen.width,38),"");
            GUI.Label(new Rect(0,Screen.height-38,Screen.width,38),"Tab / ← →   Персонаж     •     Home   Все     •     ПКМ   Поворот     •     Колесо   Зум     •     WASD   Камера     •     P   Волосы   •   G/J   Кисти     •     F/K   Обувь     •     Пробел   Шаг     •     H   Подписи",style);
        }
        IEnumerator Capture()
        {
            yield return new WaitForEndOfFrame();
            void Shot(string name)
            {
                var img=ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(output,name+".png"),img.EncodeToPNG());
                Destroy(img);
            }
            Shot("room");
            labels=false;
            for(int i=0;i<cast.Length;i++)
            {
                View(i);
                yield return new WaitForEndOfFrame();
                Shot(Keys[i]);
                yaw=160;Position();
                yield return new WaitForEndOfFrame();
                Shot(Keys[i]+"-back");
                var full=target;
                target.y=.012f+heights[i]*.092f;
                distance=heights[i]*.53f;
                pitch=15;yaw=32;Position();
                yield return new WaitForEndOfFrame();
                Shot(Keys[i]+"-shoes");
                ShoesOnly(true);
                yield return new WaitForEndOfFrame();
                Shot(Keys[i]+"-sole");
                ShoesOnly(false);
                foreach(string side in new[]{"L","R"})
                {
                    Hand(side);
                    yield return new WaitForEndOfFrame();
                    Shot(Keys[i]+"-hand"+side);
                }
                Portrait(18);
                yield return new WaitForEndOfFrame();
                Shot(Keys[i]+"-hair");
                Portrait(155);
                yield return new WaitForEndOfFrame();
                Shot(Keys[i]+"-nape");
                target=full;distance=heights[i]*2.06f;pitch=4;
                var motion=cast[i].PreviewMotion();
                if(motion==null)continue;
                cast[i].PlaySequence(motion,true);
                for(int frame=0;frame<2;frame++)
                {
                    yaw=22;Position();
                    cast[i].SeekNormalizedPhase(.05f+frame*.42f);
                    yield return new WaitForEndOfFrame();
                    Shot(Keys[i]+"-"+frame);
                }
                Debug.Log("FACULTY MOTION "+Keys[i]+" "+motion);
            }
            Debug.Log("FACULTY END");
            Application.Quit();
        }
    }
}
