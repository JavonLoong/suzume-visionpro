using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
public static class DoorCaptureTrialCheck
{
    const string Output="D:/suzume-capture-20261202";
    static void Require(bool ok,string why){if(!ok)throw new Exception(why);}
    public static void Build(){Run();BuildPicoApk.BuildSeparateTrial();}
    public static void Run()
    {
        Directory.CreateDirectory(Output);
        var frame=new DoorCameraFrame{width=2,height=2,rgba=new byte[]{255,0,0,255,0,255,0,255,0,0,255,255,255,255,255,255},gray=new byte[4],fx=10,fy=11,cx=1,cy=1,cameraToWorld=Matrix4x4.identity,captureAge=float.NaN};
        var meta=DoorTrainingCapture.Describe(frame,"door","test-session","1.13.7");
        Require(meta.annotationStatus=="unreviewed"&&!meta.containsUi&&meta.captureAgeSeconds==-1,"sample metadata overclaims annotation or pose");
        string json=JsonUtility.ToJson(meta,true),root=Output+"/storage-test-"+Guid.NewGuid().ToString("N");
        string path=Task.Run(()=>DoorTrainingCapture.WriteSample(root,meta.id,frame,json)).GetAwaiter().GetResult();
        var png=File.ReadAllBytes(Path.Combine(path,"image.png"));var tex=new Texture2D(2,2);
        Require(tex.LoadImage(png)&&tex.width==2&&tex.height==2,"PNG decode failed");
        Require(tex.GetPixel(0,1).r>.99f&&tex.GetPixel(0,1).b<.01f,"top-left red pixel flipped or recoloured");
        Require(tex.GetPixel(0,0).b>.99f&&tex.GetPixel(1,1).g>.99f,"PNG orientation or colour order incorrect");
        UnityEngine.Object.DestroyImmediate(tex);
        Directory.CreateDirectory(Path.Combine(root,"unfinished.tmp"));File.WriteAllText(Path.Combine(root,"unfinished.tmp","metadata.json"),"{}");
        Require(DoorTrainingCapture.FindSamples(root).Length==1,"partial sample leaked into album");
        bool duplicate=false;try{DoorTrainingCapture.WriteSample(root,meta.id,frame,json);}catch(IOException){duplicate=true;}
        Require(duplicate&&File.Exists(Path.Combine(path,"image.png")),"repeat save overwrote existing photo");
        bool malformed=false;try{DoorTrainingCapture.WriteSample(root,"../escape",frame,json);}catch(ArgumentException){malformed=true;}
        Require(malformed,"unsafe sample path accepted");
        bool failed=false;var broken=new DoorCameraFrame{width=2,height=2,rgba=new byte[3]};
        try{DoorTrainingCapture.WriteSample(root,"broken",broken,json);}catch(ArgumentException){failed=true;}
        Require(failed&&!Directory.Exists(Path.Combine(root,"broken.tmp")),"failed save left committed data");
        var restored=JsonUtility.FromJson<DoorTrainingCapture.Metadata>(File.ReadAllText(Path.Combine(path,"metadata.json")));
        Require(restored.width==2&&restored.cameraToWorld.Length==16&&restored.userTag=="door"&&restored.annotationStatus=="unreviewed","metadata reload failed");
        SettingsPanelTrialCheck.RunPanel();
        File.WriteAllText(Output+"/capture-check.txt","PASS: background PNG encode; exact RGBA colours and top-left row orientation; original resolution; sample metadata reload and unreviewed annotations; atomic bundle visibility; no overwrite; path rejection; partial-save cleanup; five-page UI ray hits; existing settings input, corner adjustment and persistence regression. Device photo capture still needs on-device verification.\n");
        Debug.Log("[DoorCaptureTrialCheck] ALL CHECKS PASSED");
    }
}
