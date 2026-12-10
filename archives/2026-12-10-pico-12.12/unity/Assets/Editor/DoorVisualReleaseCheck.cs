using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

public static class DoorVisualReleaseCheck
{
    public static string Out=Environment.GetEnvironmentVariable("SUZUME_CHECK_OUTPUT")??"D:/Codex输出/铃芽之旅/检查记录/固定门框双验证_1.19.0_20261203";
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly List<string> checks=new List<string>(),observations=new List<string>();
    static void Check(bool pass,string name){if(!pass)throw new Exception(name);checks.Add("PASS "+name);}
    static Vector3[] Opening()=>new[]{new Vector3(.054f,-.12f,0),new Vector3(-.054f,-.12f,0),new Vector3(.054f,.12f,0),new Vector3(-.054f,.12f,0)};
    public static DoorCameraFrame Fixture(float angle,float cameraX=0,bool leaf=true)
    {
        var f=new DoorCameraFrame{width=1280,height=960,fx=900,fy=900,cx=640,cy=480,cameraToWorld=Matrix4x4.TRS(new Vector3(cameraX,0,.6f),Quaternion.Euler(0,180,0),Vector3.one),time=10,poseCorrected=true,gray=Enumerable.Repeat((byte)85,1280*960).ToArray()};
        var corners=Opening();var p=new Vector2[4];for(int i=0;i<4;i++)DoorLeafImageCheck.Project(f,corners[i],out p[i]);
        void Line(Vector2 a,Vector2 b,byte c,int width)
        {
            int count=(int)Vector2.Distance(a,b)*2;
            for(int i=0;i<=count;i++){var q=Vector2.Lerp(a,b,i/(float)Math.Max(1,count));int x=(int)q.x,y=(int)q.y;for(int dx=-width;dx<=width;dx++)for(int dy=-width;dy<=width;dy++)if(x+dx>=0&&x+dx<f.width&&y+dy>=0&&y+dy<f.height)f.gray[(y+dy)*f.width+x+dx]=c;}
        }
        Line(p[0],p[1],0,2);Line(p[1],p[3],0,2);Line(p[3],p[2],0,2);Line(p[2],p[0],0,2);
        if(leaf)
        {
            var v=PhysicalDoorLeafGeometry.Vertices(corners,angle,true,true,0,0);for(int i=0;i<4;i++)DoorLeafImageCheck.Project(f,v[i],out p[i]);
            int[] ring={0,1,3,2};int minX=Mathf.Max(0,(int)p.Min(q=>q.x)),maxX=Mathf.Min(f.width-1,(int)p.Max(q=>q.x));
            int minY=Mathf.Max(0,(int)p.Min(q=>q.y)),maxY=Mathf.Min(f.height-1,(int)p.Max(q=>q.y));
            for(int y=minY;y<=maxY;y++)for(int x=minX;x<=maxX;x++)
            {
                bool plus=false,minus=false;var point=new Vector2(x+.5f,y+.5f);
                for(int k=0;k<4;k++){var a=p[ring[k]];var edge=p[ring[(k+1)%4]]-a;var d=point-a;float cross=edge.x*d.y-edge.y*d.x;plus|=cross>0;minus|=cross<0;}
                if(!(plus&&minus))f.gray[y*f.width+x]=220;
            }
        }
        return f;
    }
    static void Save(DoorCameraFrame f,string name)
    {
        var t=new Texture2D(f.width,f.height,TextureFormat.RGB24,false);var data=new Color32[f.gray.Length];
        for(int y=0;y<f.height;y++)for(int x=0;x<f.width;x++){byte g=f.gray[y*f.width+x];data[(f.height-1-y)*f.width+x]=new Color32(g,g,g,255);}
        t.SetPixels32(data);t.Apply();File.WriteAllBytes(Out+"/"+name,t.EncodeToPNG());UnityEngine.Object.DestroyImmediate(t);
    }
    static void ImageChecks()
    {
        var inputs=new[]{(20f,0f),(40f,0f),(60f,0f),(80f,.04f),(100f,.04f)};
        foreach(var pair in inputs)
        {
            var f=Fixture(pair.Item1,pair.Item2);var r=DoorLeafImageCheck.Analyze(f,Opening(),true,true);
            observations.Add(JsonUtility.ToJson(r));File.WriteAllLines(Out+"/图像核验结果.jsonl",observations);
            Save(f,"合成测试_"+pair.Item1+"度.png");
            Check(r.accepted&&Math.Abs(r.angle-pair.Item1)<=4,"independent angle from image "+pair+" => "+r.angle+" "+r.gate+" score="+r.score+" runner="+r.runner);
        }
        var empty=Fixture(0,0,false);Check(!DoorLeafImageCheck.Analyze(empty,Opening(),true,true).accepted,"static frame alone is not a verified leaf");
        var flat=Fixture(40);Array.Clear(flat.gray,0,flat.gray.Length);Check(!DoorLeafImageCheck.Analyze(flat,Opening(),true,true).accepted,"blank image rejected");
        var wrong=Opening();for(int i=0;i<4;i++)wrong[i]+=new Vector3(.04f,.03f,0);Check(!DoorLeafImageCheck.Analyze(Fixture(40),wrong,true,true).accepted,"misaligned fixed frame rejected");
        Check(!DoorVisualVerification.CornersMatch(Opening(),wrong),"delayed frame cannot validate moved placement");
    }
    static void FusionChecks()
    {
        var go=new GameObject("VerificationOffline");var v=go.AddComponent<DoorVisualVerification>();
        v.Evidence.SetContext("TEST",1,1,true,true,0,0);
        for(int i=0;i<9;i++)v.Evidence.ObservePosition(9.5f+i*.1f,1500);
        v.Evidence.SubmitVision(9.6f,40,true,"matched",9.65f);v.Evidence.SubmitVision(9.7f,40,true,"matched",9.75f);
        Check(v.AngleAt(10,out var angle)&&Math.Abs(angle-40)<.001f,"compare position at camera timestamp using independent visual reference");
        var accept=typeof(DoorVisualVerification).GetMethod("AcceptObservation",Hidden);var r=new DoorLeafImageCheck.Result{accepted=true,angle=40,time=10,gate="matched"};
        accept.Invoke(v,new object[]{r,10.1f});Check(!v.Verified(10.1f),"one frame cannot confirm");
        accept.Invoke(v,new object[]{r,10.2f});Check(!v.Verified(10.2f),"repeated frame cannot count twice");
        r.time=10.05f;accept.Invoke(v,new object[]{r,10.2f});Check(v.Verified(10.2f),"two distinct consistent image observations confirm");
        r.time=10.1f;r.angle=60;accept.Invoke(v,new object[]{r,10.2f});Check(v.State=="disagree"&&!v.Verified(10.2f),"angle/image disagreement blocks VR");
        r.time=10.15f;r.angle=40;accept.Invoke(v,new object[]{r,11f});Check(v.State=="image_stale","expired image does not validate new motion");
        Check(!v.AngleAt(10.8f,out _),"missing angle history is not extrapolated");
        UnityEngine.Object.DestroyImmediate(go);
    }
    static void RenderChecks()
    {
        var root=new GameObject("CachedWorld");var child=GameObject.CreatePrimitive(PrimitiveType.Quad);child.transform.SetParent(root.transform);
        var mat=new Material(Shader.Find("Suzume/PortalTarget"));child.GetComponent<Renderer>().sharedMaterial=mat;
        var timer=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<1000;i++)MaterialMapper.UpdatePortalTargetParams(root,true,new Vector4(0,0,1,0),true,1,1,1);timer.Stop();
        var cached=root.GetComponent<PortalMaterialParameters>();Check(cached.UpdateCount==1,"1000 unchanged frames write materials once");
        MaterialMapper.UpdatePortalTargetParams(root,true,new Vector4(0,0,1,0),true,2,1,1);Check(cached.UpdateCount==2&&mat.GetFloat("_LightMultiplier")==2,"changed render parameters still update");
        observations.Add("cached_1000_calls_ms="+timer.Elapsed.TotalMilliseconds);UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(mat);
        var doorState=new GameObject("CachedDoorState").AddComponent<PortalDoorMaterialParameters>();var plane=Vector4.zero;
        Check(doorState.ShouldApply(PortalConfig.FrameMode.Reference,false,plane,false,false),"door material state applies on first update");
        bool unchangedStateSkipped=true;
        for(int index=0;index<1000;index++)unchangedStateSkipped&=!doorState.ShouldApply(PortalConfig.FrameMode.Reference,false,plane,false,false);
        Check(doorState.UpdateCount==1,"unchanged door material state avoids repeated writes");
        Check(unchangedStateSkipped,"1000 unchanged door material states are skipped");
        plane.x=.25f;Check(doorState.ShouldApply(PortalConfig.FrameMode.Reference,false,plane,false,false)&&doorState.UpdateCount==2,"changed door clip plane updates material state");
        doorState.Invalidate();
        Check(doorState.ShouldApply(PortalConfig.FrameMode.Reference,false,plane,false,false)&&doorState.UpdateCount==3,"invalidated door material state is reapplied");
        UnityEngine.Object.DestroyImmediate(doorState.gameObject);
        var marker=new GameObject("LockedMarker").AddComponent<DoorCornerMarker>();
        var mode=typeof(DoorCornerMarker).GetField("_mode",Hidden);mode.SetValue(marker,Enum.Parse(mode.FieldType,"Browse"));
        Check(!marker.CanRunGuided&&marker.PlacementTrackingValid,"confirmed frame does not run positioning inference");
        mode.SetValue(marker,Enum.Parse(mode.FieldType,"Guide"));Check(marker.CanRunGuided&&!marker.PlacementTrackingValid,"new recognition invalidates visual verification");
        UnityEngine.Object.DestroyImmediate(marker.gameObject);
    }
    public static void Run()
    {
        Directory.CreateDirectory(Out);EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        ImageChecks();FusionChecks();RenderChecks();ControlReliabilityCheck.Run();
        File.WriteAllLines(Out+"/视觉与渲染回归检查.txt",checks);File.WriteAllLines(Out+"/图像核验结果.jsonl",observations);Debug.Log("[DoorVisualReleaseCheck] PASS "+checks.Count+"; synthetic/offline tests, no physical accuracy claim");
    }
    public static void RunAndBuild(){Run();BuildPicoApk.BuildSeparateTrial();}
}
