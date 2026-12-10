using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor.SceneManagement;

// Synthetic protocol/timing tests only; deliberately not physical angle accuracy evidence.
public static class DoorAngleEvidenceCheck
{
    public static string Out=>Environment.GetEnvironmentVariable("SUZUME_CHECK_OUTPUT")??"D:/Codex输出/铃芽之旅/检查记录/视觉角度独立基准_20261204";
    static readonly List<string> results=new List<string>();
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);results.Add("PASS "+name);}
    static DoorAngleEvidence New(int mode=1)
    {var e=new DoorAngleEvidence();e.SetContext("BOARD",mode,7,true,true,0,0);return e;}
    static void Image(DoorAngleEvidence e,float t,float angle)
    {e.SubmitVision(t,angle,true,"matched",t+.01f);}
    static DoorAngleEvidence Aligned(int mode=1)
    {
        var e=New(mode);
        for(int i=0;i<7;i++)e.ObservePosition(10+i*.1f,1500);
        Image(e,10,40);Image(e,10.1f,40);return e;
    }
    public static void CoreChecks()
    {
        var e=New();Check(!e.CurrentAngle(10,out _,out _),"no fabricated zero before evidence");
        e.ObservePosition(10,1500);e.ObservePosition(10.2f,1300);
        Check(e.PositionAt(10.1f,out var pos)&&Math.Abs(pos-1400)<.01f,"interpolate only bracketing actual position replies");
        Check(!e.PositionAt(10.21f,out _)&&!e.PositionAt(9.99f,out _),"no old-value padding or extrapolation");
        Check(!e.ObservePosition(10.2f,1301)&&!e.ObservePosition(9.5f,1500),"duplicate and out-of-order replies rejected");
        Check(!e.ObservePosition(float.NaN,1500)&&!e.ObservePosition(11,400),"invalid timestamp and position rejected");
        var gap=New();gap.ObservePosition(10,1500);gap.ObservePosition(11,1400);
        Check(!gap.PositionAt(10.5f,out _),"long feedback gaps are not bridged");
        var visualOnly=New();Image(visualOnly,10,35);
        Check(!visualOnly.IndependentAngle(10.01f,out _,out _),"one visual frame cannot drive the physical leaf");
        Image(visualOnly,10.1f,35);
        Check(visualOnly.IndependentAngle(10.11f,out var visualAngle,out var visualTime)&&Math.Abs(visualAngle-35)<.001&&Math.Abs(visualTime-10.1f)<.001,"two fresh visual frames provide an independent door angle");
        int visualGeneration=visualOnly.Generation;visualOnly.InvalidateVision("tracking_lost");
        Check(visualOnly.Generation==visualGeneration+1&&!visualOnly.IndependentAngle(10.12f,out _,out _),"tracking loss invalidates prior visual frames and in-flight work");
        Image(visualOnly,10.2f,50);Check(!visualOnly.IndependentAngle(10.21f,out _,out _),"visual angle is reacquired after tracking loss");
        Image(visualOnly,10.3f,50);Check(visualOnly.IndependentAngle(10.31f,out visualAngle,out _)&&Math.Abs(visualAngle-50)<.001,"reacquired door angle uses only new frames");
        Check(!visualOnly.SubmitVision(10.4f,50,true,"matched",10.35f),"future image timestamps are rejected");
        var wait=New();wait.ObservePosition(10,1500);Image(wait,10.1f,40);
        Check(wait.State=="angle_history"&&!wait.HasReference,"image waits for following position sample");
        wait.ObservePosition(10.2f,1500);wait.Process(10.21f);Check(wait.State=="aligning","pending image resolves only with real bracketing reply");
        Image(wait,10.2f,40);Check(wait.HasReference&&!wait.Verified(10.21f),"two images align reference but are not independent verification");
        var expire=New();expire.ObservePosition(10,1500);Image(expire,10.1f,40);expire.Process(10.8f);
        Check(expire.State=="image_stale"&&!expire.HasReference,"waiting images expire without invented data");
        e=Aligned();Check(e.HasReference&&!e.Verified(10.2f),"alignment observations do not also verify themselves");
        Image(e,10.2f,40);Check(!e.Verified(10.21f),"first independent check not yet verified");
        Check(!e.SubmitVision(10.2f,40,true,"matched",10.22f)&&!e.Verified(10.22f),"duplicate image not counted twice");
        Image(e,10.3f,40);Check(e.Verified(10.31f),"two subsequent independent observations verify");
        Check(e.CurrentAngle(10.7f,out var a,out var time)&&Math.Abs(a-40)<.001&&Math.Abs(time-10.6f)<.001,"current value retains actual sample time");
        Check(!e.CurrentAngle(10.9f,out _,out _)&&!e.CurrentAngle(10.5f,out _,out _),"stale and future feedback not current measurements");
        Image(e,10.4f,60);Check(e.State=="disagree"&&!e.Verified(10.41f),"conflicting image invalidates visual agreement");
        Check(e.AngleAt(10.4f,out a)&&Math.Abs(a-40)<.001,"contradiction does not silently shift reference");
        Check(!e.CurrentAngle(10.7f,out _,out _),"disputed reference cannot output an available angle");
        e.SubmitVision(10.5f,40,false,"leaf_not_found",10.51f);Check(e.State=="leaf_not_found"&&!e.Verified(10.51f),"missing leaf is not reported verified");
        Check(!e.CurrentAngle(10.7f,out _,out _),"occlusion does not erase earlier disagreement");
        e=Aligned();Image(e,10.2f,40);Image(e,10.3f,40);e.SubmitVision(10.5f,40,false,"leaf_not_found",10.51f);
        Check(e.CurrentAngle(10.7f,out _,out _),"measured position remains separately available during visual loss");
        e.SubmitVision(10.6f,float.NaN,true,"matched",10.61f);Check(e.State=="invalid_visual_angle","nonfinite visual angle rejected");
        foreach(int mode in new[]{1,2,3,4})
        {
            var m=Aligned(mode);int delta=(mode==1||mode==3)?-100:100;m.ObservePosition(10.7f,1500+delta);
            float expected=40+(mode<3?13.5f:9f);
            Check(m.CurrentAngle(10.71f,out a,out _)&&Math.Abs(a-expected)<.001,"counterclockwise nominal mapping mode "+mode);
        }
        foreach(int mode in new[]{0,5,6,7,8})
        {var m=New(mode);Check(!m.ObservePosition(10,1500),"constant/unsupported position mode rejected "+mode);Image(m,10,40);Check(!m.HasReference&&!m.CurrentAngle(10.1f,out _,out _),"unsupported mode cannot fabricate angle "+mode);}
        e=Aligned();int generation=e.Generation;
        Check(!e.SetContext("board",1,7,true,true,0,0)&&e.HasReference&&e.Generation==generation,"same measurement context preserves visual reference");
        Check(e.SetContext("OTHER",1,7,true,true,0,0)&&!e.HasReference,"new board discards visual reference");
        e=Aligned();e.SetContext("BOARD",2,7,true,true,0,0);Check(!e.HasReference,"new mode discards visual reference");
        e=Aligned();e.SetContext("BOARD",1,8,true,true,0,0);Check(!e.HasReference,"new world placement discards visual reference");
        e=Aligned();e.SetContext("BOARD",1,7,false,true,0,0);Check(!e.HasReference,"new hinge geometry discards visual reference");
        e=Aligned();e.SetContext("",0,7,true,true,0,0);Check(!e.HasReference,"disconnect discards visual reference");
        e=Aligned();e.ObservePosition(10.7f,500);Check(e.CurrentAngle(10.71f,out a,out _)&&a>120,"measurement is not clamped to rendering range");
    }
    public static void RuntimeChecks()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var go=new GameObject("ReadOnlyAngleRuntime");var link=go.AddComponent<PicoDoorBleLink>();
        typeof(PicoDoorBleLink).GetMethod("Awake",Hidden).Invoke(link,null);
        typeof(PicoDoorBleLink).GetProperty("IsServo").SetValue(link,true);typeof(PicoDoorBleLink).GetProperty("DeviceAddress").SetValue(link,"BOARD");
        var sent=new List<string>();string last="";link.Servo.Transmit+=s=>{sent.Add(s);last=s;};
        void Reply(string value){link.Servo.Feed(last.Split('|')[0]+"|OK|"+value+"\n",Time.unscaledTime);}
        link.Servo.Connected(Time.unscaledTime);Reply("ServoDesk2");Reply("1");Reply("1500");
        var physical=new GameObject("ReadOnlyOcclusion").AddComponent<PhysicalDoorOcclusion>();
        if(PhysicalDoorOcclusion.Instance!=physical)typeof(PhysicalDoorOcclusion).GetMethod("Awake",Hidden).Invoke(physical,null);
        var vision=new GameObject("ReadOnlyVision").AddComponent<DoorVisualVerification>();
        typeof(DoorVisualVerification).GetMethod("Awake",Hidden).Invoke(vision,null);
        vision.Evidence.SetContext("BOARD",1,7,true,true,0,0);vision.Evidence.ObservePosition(10,1500);vision.Evidence.ObservePosition(10.1f,1500);Image(vision.Evidence,10,40);Image(vision.Evidence,10.1f,40);
        var before=JsonUtility.ToJson(physical.Settings);int commands=sent.Count;
        Check(physical.CaptureSimpleBaseline(false),"current-zero UI still succeeds");
        Check(link.Servo.HasSessionZero&&link.Servo.ZeroPosition==1500,"control zero still records current position");
        Check(JsonUtility.ToJson(physical.Settings)==before,"current-zero UI never teaches physical closed pose");
        Check(vision.Evidence.AngleAt(10.1f,out var a)&&Math.Abs(a-40)<.001,"control re-zero leaves visual angle unchanged");
        Check(sent.Count==commands,"visual alignment and UI zero issue no movement commands");
        UnityEngine.Object.DestroyImmediate(vision.gameObject);UnityEngine.Object.DestroyImmediate(physical.gameObject);UnityEngine.Object.DestroyImmediate(go);
    }
    public static void Run()
    {
        results.Clear();Directory.CreateDirectory(Out);CoreChecks();RuntimeChecks();
        File.WriteAllLines(Path.Combine(Out,"独立基准自动检查.txt"),results);
        Debug.Log("[DoorAngleEvidenceCheck] PASS "+results.Count+". Synthetic/offline; no measured physical accuracy claim.");
    }
    public static void RunRegression()
    {
        Run();
        DoorVisualReleaseCheck.Out=Path.Combine(Out,"图像与渲染回归");Directory.CreateDirectory(DoorVisualReleaseCheck.Out);
        foreach(string method in new[]{"ImageChecks","FusionChecks","RenderChecks"})
            typeof(DoorVisualReleaseCheck).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        var checks=(List<string>)typeof(DoorVisualReleaseCheck).GetField("checks",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
        File.WriteAllLines(Path.Combine(DoorVisualReleaseCheck.Out,"回归检查.txt"),checks);
        Environment.SetEnvironmentVariable("SUZUME_CONTROL_CHECK_OUTPUT",Path.Combine(Out,"控制回归"));FreeDoorControlCheck.Run();
        Debug.Log("[DoorAngleEvidenceCheck] ALL REGRESSIONS PASSED; image/render checks="+checks.Count);
    }
}
