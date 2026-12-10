using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

public static class PortalStoryTrialCheck
{
    const string Out="D:/tsinghua-rebuild-20261203";
    static readonly List<string> checks=new List<string>();
    static void Check(bool value,string message){if(!value)throw new Exception("Story check: "+message);checks.Add("PASS "+message);}
    public static void BuildChecked(){Run();BuildPicoApk.BuildSeparateTrial();}
    public static void Run()
    {
        Directory.CreateDirectory(Out);AssetDatabase.Refresh();checks.Clear();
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
        Directory.CreateDirectory("D:/suzume-settings-panel-20261202");SettingsPanelTrialCheck.RunPanel();Check(true,"existing setting, input and four-corner regressions pass");
        EditorSceneManager.OpenScene("Assets/Scenes/SuzumePortal.unity");
        var p=Object.FindObjectOfType<PortalManager>();p.BuildPortal();p.portalHeight=2.1f;p.portalWidth=PortalConfig.BaseDoorWidth;p.portalPosition=Vector3.zero;p.portalYaw=0;p.useFullRotation=false;p.SetWorldCorners(null);p.calibrationHidden=false;p.physicalOpeningOnly=true;p.fullMeadowView=false;p.UpdatePortalState();
        float oldLight=p.lightMultiplier;bool oldCharacter=p.showCharacter;
        var director=new GameObject("StoryOfflineCheck").AddComponent<PortalStoryDirector>();
        var camera=Camera.main;camera.nearClipPlane=.01f;camera.farClipPlane=1000;camera.allowHDR=false;camera.allowMSAA=false;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;
        foreach(PortalStoryLine line in new[]{PortalStoryLine.Suzume,PortalStoryLine.TsinghuaHistory})
        foreach(int chapter in new[]{1,2,3,4})
        {
            var scenery=director.Preview(p,line,chapter);string key=director.Story.AssetKey;
            Check(scenery.MeshCount<48,"bounded additional draw objects "+key+" "+chapter+" count="+scenery.MeshCount);
            bool hist=line==PortalStoryLine.TsinghuaHistory;
            Check(scenery.transform.Find("MovieMemory").gameObject.activeSelf==!hist&&scenery.transform.Find("TsinghuaHistory").gameObject.activeSelf==hist,"two story worlds are mutually exclusive "+key+chapter);
            if(hist){var campus=scenery.transform.Find("TsinghuaHistory/HistoricalEnvironment/HistoricalCampusSchematic");Check(campus.gameObject.activeInHierarchy==(chapter!=3),"no Beijing campus in the Kunming chapter");Check(campus.Find("University1928AndReturn1946").gameObject.activeInHierarchy==(chapter==2||chapter==4),"auditorium excluded from 1911 and Kunming");}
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
            p.physicalOpeningOnly=true;p.fullMeadowView=false;p.UpdatePortalState();
        }
        director.End();Check(Mathf.Abs(p.lightMultiplier-oldLight)<.00001f&&p.showCharacter==oldCharacter,"exit restores original lighting and character");
        Check(p.physicalOpeningOnly&&!p.fullMeadowView,"story never leaves app in full VR");
        var panel=new GameObject("StoryPanelCheck").AddComponent<PortalSettingsPanel>();typeof(PortalSettingsPanel).GetMethod("Awake",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(panel,null);panel.Initialize(camera);panel.SetOpen(true);
        var gaze=new Ray(camera.transform.position,camera.transform.forward);Check(panel.Dispatch("storySuzume",gaze)&&panel.Page==7,"Suzume entry in existing floating panel");Check(PortalStoryDirector.Instance.Story.AssetKey=="suzume","Suzume selector chooses movie story");
        Check(panel.Dispatch("storyChoose",gaze)&&panel.Page==3,"choose another story returns to the scene tab");
        camera.fieldOfView=65;camera.aspect=1.4f;var ui=Shot(camera,1680,1200);File.WriteAllBytes(Out+"/story_selection.png",ui.EncodeToPNG());Object.DestroyImmediate(ui);
        Check(panel.Dispatch("storyHistory",gaze)&&panel.Page==7,"history entry in existing floating panel");Check(PortalStoryDirector.Instance.Story.AssetKey=="history","history selector chooses historical line");
        Check(!panel.Can("storyStart"),"cannot start story without a confirmed placement");
        foreach(Transform child in panel.transform.Find("FloatingSettings"))if(child.gameObject.activeSelf&&child.name.StartsWith("story"))
        {var r=child.GetComponent<Renderer>();Check(r==null||r.sharedMaterial.mainTexture!=null,"story button has Chinese texture "+child.name);object[] args={new Ray(camera.transform.position,(child.position-camera.transform.position).normalized),Vector3.zero};var hit=(string)typeof(PortalSettingsPanel).GetMethod("Hit",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(panel,args);Check(hit==child.name,"story button ray hit "+child.name);}
        ui=Shot(camera,1680,1200);File.WriteAllBytes(Out+"/story_panel.png",ui.EncodeToPNG());Object.DestroyImmediate(ui);Object.DestroyImmediate(panel.gameObject);Object.DestroyImmediate(director.gameObject);
        File.WriteAllLines(Out+"/checks.txt",checks);Debug.Log("[PortalStoryTrialCheck] ALL CHECKS PASSED "+checks.Count);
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
