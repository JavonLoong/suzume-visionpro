using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

public static class VisualStoryTrialCheck
{
    const string Out="D:/suzume-story-flow-20261203/renders";
    static readonly List<string> checks=new List<string>();
    static void Check(bool value,string message){if(!value)throw new Exception("Story check: "+message);checks.Add("PASS "+message);}
    public static void BuildChecked(){Run();VisualWorldPanelTrialCheck.Run();BuildPicoApk.BuildSeparateTrial();}
    public static void Run()
    {
        Directory.CreateDirectory(Out);AssetDatabase.Refresh();checks.Clear();
        var metrics=new List<string>{"line,chapter,active_renderers,active_triangles"};
        foreach(string name in new[]{"Suzume/HistoryBaked","Suzume/MemorySurface","Suzume/ScannedSurface"})
        {var shader=Shader.Find(name);Check(shader!=null&&!ShaderUtil.ShaderHasError(shader),"scene shader compiles "+name);}
        foreach(string label in new[]{"GatePlaque","ClassroomChalk"}){var texture=Resources.Load<Texture2D>("HistoryRemaster/"+label);Check(texture!=null&&texture.width>=1000,"historical sign keeps independent readable texture "+label);}
        var state=new PortalStoryState();state.Begin();Check(!state.Advance(true),"cannot skip an unseen chapter");
        for(int i=0;i<300;i++){state.Tick(.1f,false,true);state.Tick(.1f,true,false);}Check(state.VisibleSeconds==0,"closed door or focus loss never advances story");
        state.TogglePause();for(int i=0;i<300;i++)state.Tick(.1f,true,true);Check(state.VisibleSeconds==0,"manual pause freezes chapter");state.TogglePause();
        state.Tick(float.NaN,true,true);state.Tick(float.PositiveInfinity,true,true);Check(state.VisibleSeconds==0,"invalid frame time rejected");
        for(int chapter=1;chapter<=4;chapter++){for(int i=0;i<350;i++)state.Tick(.1f,true,true);Check(state.CanAdvance,"chapter interaction becomes available "+chapter);Check(!state.Advance(false),"closed door cannot accept story action");Check(state.Advance(true),"chapter advances "+chapter);}
        Check(state.Complete&&!state.Advance(true),"completion cannot overrun");state.Begin();Check(state.Chapter==1&&state.VisibleSeconds==0,"replay starts cleanly");state.Stop();Check(!state.Active,"stop clears story");
        state.Begin();state.SetNarrationDuration(60);for(int i=0;i<350;i++)state.Tick(.1f,true,true);Check(!state.CanAdvance,"cannot skip the end of the narration");
        state.Select(PortalStoryLine.TsinghuaHistory);Check(!state.Active&&state.AssetKey=="history","switching lines resets progress rather than blending two stories");state.Begin();Check(state.Chapter==1,"history begins at its own first chapter");
        foreach(string line in new[]{"suzume","history"})for(int i=1;i<=4;i++){var a=Resources.Load<AudioClip>("Story/"+line+"_voice"+i);Check(a!=null&&a.length>15,"Chinese narrated chapter "+line+" "+i);checks.Add("INFO narration "+line+" "+i+" duration="+a.length.ToString("F1")+"s");}
        // UI regression is owned by the parallel tracking fix; this check covers scene rendering.
        EditorSceneManager.OpenScene("Assets/Scenes/SuzumePortal.unity");
        var p=Object.FindObjectOfType<PortalManager>();p.BuildPortal();p.portalHeight=2.1f;p.portalWidth=PortalConfig.BaseDoorWidth;p.portalPosition=Vector3.zero;p.portalYaw=0;p.useFullRotation=false;p.SetWorldCorners(null);p.calibrationHidden=false;p.physicalOpeningOnly=true;p.fullMeadowView=false;p.UpdatePortalState();
        float oldLight=p.lightMultiplier;bool oldCharacter=p.showCharacter;
        var world=p.transform.Find("DreamWorld");var worldVisibility=new Dictionary<Transform,bool>();foreach(Transform child in world)worldVisibility[child]=child.gameObject.activeSelf;
        var director=new GameObject("StoryOfflineCheck").AddComponent<PortalStoryDirector>();
        var camera=Camera.main;camera.nearClipPlane=.01f;camera.farClipPlane=1000;camera.allowHDR=false;camera.allowMSAA=false;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;
        foreach(PortalStoryLine line in new[]{PortalStoryLine.Suzume,PortalStoryLine.TsinghuaHistory})
        foreach(int chapter in new[]{1,2,3,4})
        {
            var scenery=director.Preview(p,line,chapter);string key=director.Story.AssetKey;scenery.SetChapter(line,chapter,18);scenery.ApplyPortal(p);
            foreach(Transform child in world)Check(!child.gameObject.activeSelf,"story suppresses duplicate legacy scenery "+key+chapter+"/"+child.name);
            Check(scenery.MeshCount<120,"bounded story render objects including inactive chapter assets "+key+" "+chapter+" count="+scenery.MeshCount);
            bool hist=line==PortalStoryLine.TsinghuaHistory;
            long triangles=0;int activeRenderers=0;
            foreach(var r in scenery.GetComponentsInChildren<MeshRenderer>())
            {if(!r.gameObject.activeInHierarchy)continue;activeRenderers++;var mesh=r.GetComponent<MeshFilter>().sharedMesh;for(int sub=0;sub<mesh.subMeshCount;sub++)triangles+=(long)mesh.GetIndexCount(sub)/3;}
            metrics.Add(key+","+chapter+","+activeRenderers+","+triangles);
            Check(activeRenderers<100&&triangles<(hist?500000:280000),"active scene geometry budget "+key+chapter+" objects="+activeRenderers+" triangles="+triangles);
            Check(scenery.transform.Find("MovieMemory").gameObject.activeSelf==!hist&&scenery.transform.Find("TsinghuaHistory").gameObject.activeSelf==hist,"two story worlds are mutually exclusive "+key+chapter);
            if(hist){var campus=scenery.transform.Find("TsinghuaHistory/HistoricalEnvironment/HistoricalCampusSchematic");Check(campus.gameObject.activeInHierarchy==(chapter!=3),"no Beijing campus in the Kunming chapter");Check(campus.Find("University1928AndReturn1946").gameObject.activeInHierarchy==(chapter==2||chapter==4),"auditorium excluded from 1911 and Kunming");}
            if(hist)
            {
                var notebook=scenery.transform.Find("TsinghuaHistory/HistoricalEnvironment/TravellingNotebook");var pages=notebook.GetComponent<MeshFilter>().sharedMesh;
                Check(pages.vertexCount>60&&pages.bounds.size.y>.015f,"notebook has curved pages and physical thickness");
                var litter=scenery.transform.Find("TsinghuaHistory/HistoricalEnvironment/HistoricalCampusSchematic/ScannedCampusPlanting/AutumnLeafLitter");
                Check(litter.gameObject.activeInHierarchy==(chapter==4),"autumn litter only appears in return chapter");
            }
            else
            {
                var water=scenery.transform.Find("MovieMemory/SuzumeMemoryEnvironment/ReflectingWater").GetComponent<Renderer>();
                Check(water.sharedMaterial.GetTexture("_PoolFloor")!=null,"shallow water has source floor texture");
                Check(StoryGroundDetail.GroundHeight(0,-4)==0&&StoryGroundDetail.GroundHeight(7,-12)>.1f,"terrain rises outside the pool while route stays level");
            }
            foreach(var r in scenery.GetComponentsInChildren<Renderer>(true))Check(r.sharedMaterial.GetFloat("_StencilComp")==3&&r.sharedMaterial.GetFloat("_UseClipPlane")==1,"story geometry keeps aperture clipping "+r.name);
            camera.transform.position=new Vector3(0,1.05f,3);camera.transform.LookAt(new Vector3(0,1.05f,0));camera.fieldOfView=45;camera.aspect=.8f;
            var img=Shot(camera,800,1000);File.WriteAllBytes(Out+"/"+key+"_chapter"+chapter+"_aperture.png",img.EncodeToPNG());
            var bl=camera.WorldToViewportPoint(new Vector3(-PortalConfig.BaseDoorWidth/2,0,0));var tr=camera.WorldToViewportPoint(new Vector3(PortalConfig.BaseDoorWidth/2,2.1f,0));
            float lo=Mathf.Min(bl.x,tr.x)*800-3,hi=Mathf.Max(bl.x,tr.x)*800+3,down=Mathf.Min(bl.y,tr.y)*1000-3,up=Mathf.Max(bl.y,tr.y)*1000+3;
            var pixels=img.GetPixels32();int outside=0,inside=0;for(int y=0;y<1000;y++)for(int x=0;x<800;x++)if(pixels[y*800+x].a>16){if(x<lo||x>hi||y<down||y>up)outside++;else inside++;}
            Check(outside==0&&inside>1000,"rendered chapter stays inside opening "+chapter+" outside="+outside);Object.DestroyImmediate(img);
            CheckRealLeaf(camera,key,chapter);
            p.physicalOpeningOnly=false;p.fullMeadowView=true;p.UpdatePortalState();scenery.PreviewFull();
            camera.transform.position=hist?new Vector3(0,chapter==3?1.65f:2.4f,chapter==3?1.7f:5.5f):new Vector3(0,1.35f,2.3f);
            camera.transform.LookAt(hist?new Vector3(0,chapter==3?1.6f:1.9f,-9):new Vector3(0,.9f,-4));camera.fieldOfView=hist?45:36;camera.aspect=1.6f;
            img=Shot(camera,1600,1000);File.WriteAllBytes(Out+"/"+key+"_chapter"+chapter+"_overview.png",img.EncodeToPNG());Object.DestroyImmediate(img);
            if(chapter==1)
            {
                camera.transform.position=hist?new Vector3(2.5f,1.65f,1.8f):new Vector3(.85f,.88f,-.05f);
                camera.transform.LookAt(hist?new Vector3(0,1.8f,-7.5f):new Vector3(.12f,.65f,-1.7f));camera.fieldOfView=hist?55:52;
                img=Shot(camera,1600,1000);File.WriteAllBytes(Out+"/"+key+"_detail.png",img.EncodeToPNG());Object.DestroyImmediate(img);
                if(hist)
                {
                    camera.transform.position=new Vector3(-.96f,1.23f,-.52f);camera.transform.LookAt(new Vector3(-1.1f,.76f,-1.01f));camera.fieldOfView=52;
                    img=Shot(camera,1200,750);File.WriteAllBytes(Out+"/history_notebook.png",img.EncodeToPNG());Object.DestroyImmediate(img);
                }
            }
            p.physicalOpeningOnly=true;p.fullMeadowView=false;p.UpdatePortalState();
        }
        director.End();Check(Mathf.Abs(p.lightMultiplier-oldLight)<.00001f&&p.showCharacter==oldCharacter,"exit restores original lighting and character");
        foreach(var kv in worldVisibility)Check(kv.Key.gameObject.activeSelf==kv.Value,"exit restores legacy world visibility "+kv.Key.name);
        Check(p.physicalOpeningOnly&&!p.fullMeadowView,"story never leaves app in full VR");
        Object.DestroyImmediate(director.gameObject);
        File.WriteAllLines(Out+"/checks.txt",checks);File.WriteAllLines(Out+"/scene_metrics.csv",metrics);Debug.Log("[VisualStoryTrialCheck] ALL CHECKS PASSED "+checks.Count);
    }
    static Texture2D Shot(Camera cam,int width,int height)
    {
        var rt=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32);rt.Create();cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
        var t=new Texture2D(width,height,TextureFormat.RGBA32,false);t.ReadPixels(new Rect(0,0,width,height),0,0);t.Apply();cam.targetTexture=null;RenderTexture.active=null;rt.Release();Object.DestroyImmediate(rt);return t;
    }
    static void CheckRealLeaf(Camera camera,string key,int chapter)
    {
        float half=PortalConfig.BaseDoorWidth/2;
        var corners=new[]{new Vector3(half,0,0),new Vector3(-half,0,0),new Vector3(half,2.1f,0),new Vector3(-half,2.1f,0)};
        var material=new Material(Shader.Find("Suzume/PhysicalDoorLeafMask"));material.SetFloat("_StencilPass",0);material.SetFloat("_DepthTest",4);
        var mesh=new Mesh();var go=new GameObject("StoryDoorDepthCheck");go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=material;
        int previous=-1;
        foreach(float angle in new[]{0f,60f,90f})
        {
            mesh.Clear();mesh.vertices=PhysicalDoorLeafGeometry.Vertices(corners,angle,true,true,.003f,.002f);mesh.triangles=PhysicalDoorLeafGeometry.Triangles;mesh.RecalculateBounds();
            var shot=Shot(camera,400,500);int visible=0;foreach(var pixel in shot.GetPixels32())if(pixel.a>127)visible++;
            if(angle==0)Check(visible==0,"closed real door fully hides "+key+chapter);
            else Check(visible>previous&&visible>1000,"opening real door reveals more story "+key+chapter+" angle="+angle);
            if(chapter==2)File.WriteAllBytes(Out+"/"+key+"_door"+angle+".png",shot.EncodeToPNG());
            previous=visible;Object.DestroyImmediate(shot);
        }
        material.SetFloat("_StencilPass",2);material.SetFloat("_DepthTest",8);mesh.vertices=PhysicalDoorLeafGeometry.Vertices(corners,0,true,true,.003f,.002f);mesh.RecalculateBounds();
        var fallback=Shot(camera,400,500);int fallbackVisible=0;foreach(var px in fallback.GetPixels32())if(px.a>127)fallbackVisible++;Check(fallbackVisible==0,"lost feedback hides story "+key+chapter);Object.DestroyImmediate(fallback);
        Object.DestroyImmediate(go);Object.DestroyImmediate(mesh);Object.DestroyImmediate(material);
    }
}
