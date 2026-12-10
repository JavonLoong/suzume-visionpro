using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object=UnityEngine.Object;

public static class StoryTransitionTrialCheck
{
    const string Out="D:/suzume-story-flow-20261203/transitions";
    static readonly List<string> checks=new List<string>();
    static void Check(bool condition,string name){if(!condition)throw new Exception(name);checks.Add("PASS "+name);}
    static object Call(object target,string name,params object[] args)=>target.GetType().GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(target,args);
    static Texture2D Shot(Camera cam,int width=900,int height=560)
    {
        var rt=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32);rt.Create();cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
        var t=new Texture2D(width,height,TextureFormat.RGBA32,false);t.ReadPixels(new Rect(0,0,width,height),0,0);t.Apply();cam.targetTexture=null;RenderTexture.active=null;rt.Release();Object.DestroyImmediate(rt);return t;
    }
    static void RenderStep(PortalStoryScenery scenery,PortalManager portal,PortalStoryLine line,int from,float progress)
    {
        scenery.SetChapter(line,progress<.38f?from:from+1,progress<.38f?60:0);
        scenery.SetTransition(line,from,60,progress,true);scenery.ApplyPortal(portal);scenery.PreviewFull();
    }
    public static void Run()
    {
        Directory.CreateDirectory(Out);checks.Clear();
        var transition=new PortalStoryTransition();Check(!transition.Begin(4,50,5),"completion never starts a phantom fifth scene");
        Check(transition.Begin(1,50,5),"first advance accepted");Check(!transition.Begin(1,50,5),"repeated advance cannot restart transition");
        transition.Tick(float.NaN,true);transition.Tick(float.PositiveInfinity,true);transition.Tick(-1,true);Check(transition.Elapsed==0,"invalid elapsed values rejected");
        for(int i=0;i<100;i++)transition.Tick(.1f,false);Check(transition.Elapsed==0,"closed view does not consume transition");
        int swaps=0;
        for(int i=0;i<200&&!transition.Finished;i++)
        {transition.Tick(.1f,true);if(transition.SwapDue){Check(PortalStoryTransition.VeilAt(transition.Progress)>.999f,"scene replacement occurs only under opaque mist");transition.MarkSwapped();swaps++;}}
        Check(swaps==1&&transition.Finished,"transition swaps exactly once and terminates");Check(PortalStoryTransition.VeilAt(0)==0&&PortalStoryTransition.VeilAt(1)==0,"veil has clean endpoints");
        EditorSceneManager.OpenScene("Assets/Scenes/SuzumePortal.unity");var p=Object.FindObjectOfType<PortalManager>();p.BuildPortal();
        p.portalHeight=2.1f;p.portalWidth=PortalConfig.BaseDoorWidth;p.portalPosition=Vector3.zero;p.portalYaw=0;p.useFullRotation=false;p.SetWorldCorners(null);p.calibrationHidden=false;p.physicalOpeningOnly=false;p.fullMeadowView=true;p.UpdatePortalState();
        var cam=Camera.main;cam.transform.position=new Vector3(0,1.65f,2.3f);cam.transform.LookAt(new Vector3(0,1.5f,-6));cam.fieldOfView=48;cam.aspect=900f/560;cam.nearClipPlane=.01f;cam.farClipPlane=1000;cam.allowHDR=false;cam.allowMSAA=false;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.clear;
        var director=new GameObject("TransitionCheck").AddComponent<PortalStoryDirector>();
        foreach(var line in new[]{PortalStoryLine.Suzume,PortalStoryLine.TsinghuaHistory})for(int from=1;from<=3;from++)
        {
            director.End();var scene=director.Preview(p,line,from);string key=director.Story.AssetKey;
            for(int i=0;i<800;i++)director.Story.Tick(.1f,true,true);
            var oldCamera=cam.transform.position;var oldRotation=cam.transform.rotation;
            Check((bool)Call(director,"AdvanceChapter",true),"director starts bridge "+key+from);
            Check(!(bool)Call(director,"AdvanceChapter",true),"director rejects double next "+key+from);
            for(int i=0;i<8;i++)Call(director,"TickFrame",.1f,true);
            float before=director.Transition.Elapsed,chapterTime=director.Story.VisibleSeconds;
            for(int i=0;i<40;i++)Call(director,"TickFrame",.1f,false);
            Check(director.Transition.Elapsed==before&&director.Story.VisibleSeconds==chapterTime,"door close freezes both clocks "+key+from);
            director.Story.TogglePause();for(int i=0;i<30;i++)Call(director,"TickFrame",.1f,true);director.Story.TogglePause();
            Check(director.Transition.Elapsed==before,"manual pause freezes bridge "+key+from);
            while(director.Transition.Active){Call(director,"TickFrame",.1f,true);if(director.Transition.Swapped)Check(director.Story.VisibleSeconds==0,"new chapter clock waits for reveal "+key+from);}
            Check(director.Story.Chapter==from+1&&director.Story.VisibleSeconds==0,"next chapter starts at zero after bridge "+key+from);
            Check(Vector3.Distance(oldCamera,cam.transform.position)==0&&Quaternion.Angle(oldRotation,cam.transform.rotation)<.001f,"transition never moves viewer "+key+from);
            var clip=Resources.Load<AudioClip>("Story/"+key+"_bridge_voice"+from);Check(clip!=null&&clip.length>2,"bridge voice exists "+key+from);
            RenderStep(scene,p,line,from,.3799f);var beforeImage=Shot(cam);
            RenderStep(scene,p,line,from,.3801f);var afterImage=Shot(cam);
            var a=beforeImage.GetPixels32();var b=afterImage.GetPixels32();int changed=0;
            for(int i=0;i<a.Length;i++)if(Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b)>6)changed++;
            Check(changed<a.Length*.002f,"hidden swap produces no visible scene flash "+key+from+" pixels="+changed);
            Object.DestroyImmediate(beforeImage);Object.DestroyImmediate(afterImage);
            foreach(float sample in new[]{0f,.22f,.38f,.68f,1f})
            {RenderStep(scene,p,line,from,sample);var t=Shot(cam);File.WriteAllBytes(Out+"/"+key+from+"_"+Mathf.RoundToInt(sample*100).ToString("00")+".png",t.EncodeToPNG());Object.DestroyImmediate(t);}
            // The caption and mist are still clipped by the actual physical-door stencil.
            p.fullMeadowView=false;p.physicalOpeningOnly=true;p.UpdatePortalState();scene.ApplyPortal(p);
            cam.transform.position=new Vector3(0,1.05f,3);cam.transform.LookAt(new Vector3(0,1.05f,0));cam.fieldOfView=45;cam.aspect=.8f;
            RenderClosedDoor(scene,p,cam,line,from);
            p.fullMeadowView=true;p.physicalOpeningOnly=false;p.UpdatePortalState();
            cam.transform.position=oldCamera;cam.transform.rotation=oldRotation;cam.fieldOfView=48;cam.aspect=900f/560;
            if(from==2)
            {
                string dir=Out+"/"+key+"_frames";Directory.CreateDirectory(dir);float seconds=Mathf.Max(5.6f,clip.length+.9f);int count=Mathf.CeilToInt(seconds*15);
                for(int i=0;i<=count;i++){RenderStep(scene,p,line,from,i/(float)count);var t=Shot(cam);File.WriteAllBytes(dir+"/"+i.ToString("0000")+".png",t.EncodeToPNG());Object.DestroyImmediate(t);}
            }
        }
        director.End();var last=director.Preview(p,PortalStoryLine.Suzume,4);for(int i=0;i<800;i++)director.Story.Tick(.1f,true,true);Call(director,"TickFrame",.01f,true);
        var leaf=last.transform.Find("MovieMemory/SuzumeMemoryEnvironment/DoorLeaf");var endRotation=leaf.localRotation;
        Check((bool)Call(director,"AdvanceChapter",true)&&director.Story.Complete,"final chapter completes");Check(Quaternion.Angle(endRotation,leaf.localRotation)<.001f,"completion preserves the closed virtual door");
        director.End();Check(!director.Transitioning&&!director.Active,"exit clears pending bridge");Object.DestroyImmediate(director.gameObject);
        File.WriteAllLines(Out+"/checks.txt",checks);Debug.Log("[StoryTransitionTrialCheck] PASS "+checks.Count);
    }
    static void RenderClosedDoor(PortalStoryScenery scene,PortalManager p,Camera cam,PortalStoryLine line,int from)
    {
        scene.SetChapter(line,from,60);scene.SetTransition(line,from,60,.38f,true);scene.ApplyPortal(p);
        var mat=new Material(Shader.Find("Suzume/PhysicalDoorLeafMask"));mat.SetFloat("_StencilPass",0);mat.SetFloat("_DepthTest",4);
        float half=PortalConfig.BaseDoorWidth/2;var corners=new[]{new Vector3(half,0,0),new Vector3(-half,0,0),new Vector3(half,2.1f,0),new Vector3(-half,2.1f,0)};
        var mesh=new Mesh();mesh.vertices=PhysicalDoorLeafGeometry.Vertices(corners,0,true,true,.003f,.002f);mesh.triangles=PhysicalDoorLeafGeometry.Triangles;mesh.RecalculateBounds();var go=new GameObject("ClosedTransitionDoor");go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=mat;
        var image=Shot(cam,400,500);int visible=0;foreach(var px in image.GetPixels32())if(px.a>16)visible++;
        Check(visible==0,"closed door hides transition caption and mist "+line+from);Object.DestroyImmediate(image);Object.DestroyImmediate(go);Object.DestroyImmediate(mesh);Object.DestroyImmediate(mat);
    }
}
