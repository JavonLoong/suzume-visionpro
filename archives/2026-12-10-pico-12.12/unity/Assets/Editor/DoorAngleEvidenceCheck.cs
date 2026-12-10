using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor.SceneManagement;

// Synthetic protocol/timing tests only; deliberately not physical angle accuracy evidence.
public static class DoorAngleEvidenceCheck
{
    public static string Out
    {
        get
        {
            string env=Environment.GetEnvironmentVariable("SUZUME_CHECK_OUTPUT");
            return string.IsNullOrEmpty(env)?"Builds/door-angle-evidence-check/":env;
        }
    }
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
        Check(e.PositionAt(10.25f,out var extPos)&&Math.Abs(extPos-1250)<.5f,"bounded short extrapolation within 0.20s succeeds");
        Check(!e.PositionAt(10.45f,out _)&&!e.PositionAt(9.75f,out _),"no extrapolation beyond 0.20s bound");
        Check(!e.ObservePosition(10.2f,1301)&&!e.ObservePosition(9.5f,1500),"duplicate and out-of-order replies rejected");
        Check(!e.ObservePosition(float.NaN,1500)&&!e.ObservePosition(11,400),"invalid timestamp and position rejected");
        var gap=New();gap.ObservePosition(10,1500);gap.ObservePosition(11,1400);
        Check(!gap.PositionAt(10.5f,out _),"long feedback gaps (>0.8s) are not bridged");

        var visualOnly=New();Image(visualOnly,10,35);
        Check(!visualOnly.IndependentAngle(10.01f,out _,out _),"one visual frame cannot drive the physical leaf");
        Image(visualOnly,10.1f,35);
        Check(visualOnly.IndependentAngle(10.11f,out var visualAngle,out var visualTime)&&Math.Abs(visualAngle-35)<.001&&Math.Abs(visualTime-10.1f)<.001,"two fresh visual frames provide an independent door angle");
        Check(visualOnly.IndependentAngle(11.55f,out _,out _)&&!visualOnly.IndependentAngle(11.65f,out _,out _),"independent visual angle honors 1.5s freshness window");
        int visualGeneration=visualOnly.Generation;visualOnly.InvalidateVision("tracking_lost");
        Check(visualOnly.Generation==visualGeneration+1&&!visualOnly.IndependentAngle(10.12f,out _,out _),"tracking loss invalidates prior visual frames and in-flight work");
        Image(visualOnly,10.2f,50);Check(!visualOnly.IndependentAngle(10.21f,out _,out _),"visual angle is reacquired after tracking loss");
        Image(visualOnly,10.3f,50);Check(visualOnly.IndependentAngle(10.31f,out visualAngle,out _)&&Math.Abs(visualAngle-50)<.001,"reacquired door angle uses only new frames");
        Check(!visualOnly.SubmitVision(10.4f,50,true,"matched",10.35f),"future image timestamps are rejected");

        var wait=New();wait.ObservePosition(10,1500);Image(wait,10.35f,40);
        Check(wait.State=="angle_history"&&!wait.HasReference,"image beyond 0.20s bound waits for following position sample");
        wait.ObservePosition(10.5f,1500);wait.Process(10.51f);Check(wait.State=="aligning","pending image resolves only with real bracketing reply");
        Image(wait,10.5f,40);Check(wait.HasReference&&!wait.Verified(10.51f),"two images align reference but are not independent verification");

        var expire=New();expire.ObservePosition(10,1500);Image(expire,10.35f,40);
        expire.Process(11.5f);Check(expire.State=="angle_history","waiting image stays alive inside 1.8s vision window");
        expire.Process(12.2f);Check(expire.State=="image_stale"&&!expire.HasReference,"waiting images expire after 1.8s without invented data");

        e=Aligned();Check(e.HasReference&&!e.Verified(10.2f),"alignment observations do not also verify themselves");
        Image(e,10.2f,40);Check(!e.Verified(10.21f),"first independent check not yet verified");
        Check(!e.SubmitVision(10.2f,40,true,"matched",10.22f)&&!e.Verified(10.22f),"duplicate image not counted twice");
        Image(e,10.3f,40);Check(e.Verified(10.31f),"two subsequent independent observations verify");
        Check(e.Verified(12.05f)&&!e.Verified(12.15f),"verification honors relaxed 1.8s freshness window");
        Check(e.CurrentAngle(10.7f,out var a,out var time)&&Math.Abs(a-40)<.001&&Math.Abs(time-10.6f)<.001,"current value retains actual sample time");
        Check(e.CurrentAngle(11.75f,out _,out _),"servo angle stays fresh inside relaxed 1.2s window");
        Check(!e.CurrentAngle(11.85f,out _,out _)&&!e.CurrentAngle(10.5f,out _,out _),"stale (>1.2s) and future feedback not current measurements");

        Image(e,10.4f,60);Check(e.State=="disagree"&&!e.Verified(10.41f)&&e.ConsecutiveDisputeCount==1,"conflicting image invalidates visual agreement and counts large dispute");
        Check(e.AngleAt(10.4f,out a)&&Math.Abs(a-40)<.001,"contradiction does not silently shift reference");
        Check(!e.CurrentAngle(10.7f,out _,out _),"disputed reference cannot output via CurrentAngle");
        Check(e.TryAlignedAngleIgnoringDispute(10.7f,out var unionServo,out _)&&Math.Abs(unionServo-40)<.001,"dispute union helper still provides servo angle");
        e.SubmitVision(10.5f,40,false,"leaf_not_found",10.51f);Check(e.State=="leaf_not_found"&&!e.Verified(10.51f),"missing leaf is not reported verified");
        Check(!e.CurrentAngle(10.7f,out _,out _),"occlusion does not erase earlier disagreement");

        e=Aligned();Image(e,10.2f,40);Image(e,10.3f,40);e.SubmitVision(10.5f,40,false,"leaf_not_found",10.51f);
        Check(e.CurrentAngle(10.7f,out _,out _),"measured position remains separately available during visual loss");
        e.SubmitVision(10.6f,float.NaN,true,"matched",10.61f);Check(e.State=="invalid_visual_angle","nonfinite visual angle rejected");

        // Calibrated angle channel + quasi-stationary bias tracking (moving sweep must not contaminate bias).
        var cal=New();
        Check(!cal.ObserveCalibratedAngle(float.NaN,40f)&&!cal.ObserveCalibratedAngle(1f,200f),"invalid calibrated angle rejected");
        for(int i=0;i<=20;i++)
        {
            float t=10f+i*.05f;
            float sweep=i*1.0f; // 20 deg/s moving sweep
            Check(cal.ObserveCalibratedAngle(t,sweep),"moving calibrated angle recorded");
            cal.ObservePosition(t,1500-Mathf.RoundToInt(sweep*2000f/270f));
            if(i>=10&&i%2==0)Image(cal,t,sweep+3.5f);
        }
        Check(Math.Abs(cal.BiasDegrees)<1e-4f,"fast sweep does not contaminate quasi-stationary bias");

        var stat=New();
        for(int i=0;i<=15;i++)
        {
            float t=20f+i*.1f;
            stat.ObserveCalibratedAngle(t,40f);
            stat.ObservePosition(t,1500);
            Image(stat,t,44f);
        }
        Check(stat.BiasDegrees>2.5f&&stat.BiasDegrees<=4.1f,"quasi-stationary calibrated door learns positive bias toward +4 deg");
        Check(stat.TryCalibratedServoAngle(22.6f,out var fusedCal,out var fusedTime)&&Math.Abs(fusedTime-21.5f)<.001f&&Math.Abs(fusedCal-(40f+stat.BiasDegrees))<.01f,"calibrated servo angle applies learned bias within 1.2s window");
        Check(!stat.TryCalibratedServoAngle(22.8f,out _,out _),"calibrated servo angle expires after 1.2s");
        Check(stat.HasReference&&stat.BiasDegrees>2f,"aligned calibrated channel holds positive bias before reset");
        stat.ResetCalibratedChannel();
        Check(stat.HasReference&&Math.Abs(stat.BiasDegrees)<1e-4f&&!stat.TryCalibratedServoAngle(21.6f,out _,out _),"ResetCalibratedChannel clears BiasDegrees and calibrated history while preserving visual reference");
        stat.ObserveCalibratedAngle(21.7f,0f);
        Check(stat.TryCalibratedServoAngle(21.75f,out var postResetCal,out _)&&Math.Abs(postResetCal)<1e-4f,"post-reset calibrated servo angle carries zero stale bias");

        // Moderate dispute (10 deg) vs sustained large dispute (>=3x >15 deg spanning >=0.45s) -> VisionOverride + decay on agreement, occlusion staleness, Process staleness, and InvalidateVision.
        var ov=Aligned();
        Image(ov,10.2f,50f);
        Check(ov.ReferenceDisputed&&ov.ConsecutiveDisputeCount==0&&ov.State=="disagree"&&!ov.VisionOverride(10.25f,out _,out _),"moderate 10 deg dispute stays union without incrementing override counter");
        Image(ov,10.3f,72f);
        Check(ov.ConsecutiveDisputeCount==1&&ov.State=="disagree"&&!ov.VisionOverride(10.35f,out _,out _),"1st large dispute does not enter VisionOverride");
        Image(ov,10.4f,72f);
        Check(ov.ConsecutiveDisputeCount==2&&ov.State=="disagree"&&!ov.VisionOverride(10.45f,out _,out _),"2nd large dispute stays conservative");
        Image(ov,10.5f,72f);
        Check(ov.ConsecutiveDisputeCount==3&&ov.State=="disagree"&&!ov.VisionOverride(10.55f,out _,out _),"3 rapid large disputes (<0.45s span) stay disagree without triggering VisionOverride");
        ov.ObservePosition(10.8f,1500);
        Image(ov,10.8f,72f);
        Check(ov.ConsecutiveDisputeCount==4&&ov.State=="vision_override"&&ov.VisionOverride(10.85f,out var ovAngle,out _)&&Math.Abs(ovAngle-72f)<.01f,"sustained large dispute (>=0.45s span) enters VisionOverride");
        ov.ObservePosition(10.9f,1500);
        Image(ov,10.9f,40f);
        Check(ov.ConsecutiveDisputeCount==0&&!ov.ReferenceDisputed&&!ov.VisionOverride(10.95f,out _,out _),"agreeing vision decays VisionOverride immediately");

        foreach(float t in new[]{11.0f,11.25f,11.5f})
        {
            ov.ObservePosition(t,1500);
            Image(ov,t,75f);
        }
        Check(ov.ConsecutiveDisputeCount==3&&ov.State=="vision_override"&&ov.VisionOverride(11.55f,out var reOvAngle,out _)&&Math.Abs(reOvAngle-75f)<.01f,"re-enters VisionOverride over >=0.45s span");
        ov.SubmitVision(12.5f,75f,false,"leaf_not_found",12.51f);
        Check(ov.State=="leaf_not_found"&&ov.ConsecutiveDisputeCount==3&&ov.ReferenceDisputed&&!ov.VisionOverride(12.51f,out _,out _),"short leaf_not_found (<1.8s) keeps dispute count while disabling override");
        ov.SubmitVision(13.4f,75f,false,"leaf_not_found",13.41f);
        Check(ov.State=="leaf_not_found"&&ov.ConsecutiveDisputeCount==0&&!ov.ReferenceDisputed&&!ov.VisionOverride(13.41f,out _,out _),"continuous leaf_not_found past 1.8s decays dispute count and ReferenceDisputed");
        ov.ObservePosition(13.5f,1500);
        Image(ov,13.5f,75f);
        Check(ov.ConsecutiveDisputeCount==1&&ov.State=="disagree"&&!ov.VisionOverride(13.55f,out _,out _),"single recovery frame after decayed occlusion cannot instantly override");

        foreach(float t in new[]{13.75f,14.0f})
        {
            ov.ObservePosition(t,1500);
            Image(ov,t,75f);
        }
        Check(ov.ConsecutiveDisputeCount==3&&ov.State=="vision_override"&&ov.VisionOverride(14.05f,out _,out _),"re-enters VisionOverride after 3 disputes spanning >=0.45s");
        ov.Process(15.9f); // 15.9 - 14.0 = 1.9s > 1.8s VisionProcessFreshSeconds
        Check(ov.State=="image_stale"&&ov.ConsecutiveDisputeCount==0&&!ov.ReferenceDisputed&&!ov.VisionOverride(15.9f,out _,out _),"stale vision (>1.8s) decays VisionOverride and resets dispute count");

        ov.ObservePosition(16.0f,1500);
        Image(ov,16.0f,75f);
        Check(ov.ConsecutiveDisputeCount==1&&ov.ReferenceDisputed,"large dispute sets dispute count and ReferenceDisputed before invalidation");
        ov.InvalidateVision("tracking_lost");
        Check(ov.State=="tracking_lost"&&ov.ConsecutiveDisputeCount==0&&!ov.ReferenceDisputed&&!ov.VisionOverride(16.05f,out _,out _),"InvalidateVision clears ConsecutiveDisputeCount and ReferenceDisputed");

        // angle_history guard: 3 rapid disputes (<0.45s span) followed by an unbracketed later frame (>=0.45s later) must NOT trigger VisionOverride.
        var histOv=Aligned();
        Image(histOv,10.2f,72f);Image(histOv,10.3f,72f);Image(histOv,10.4f,72f);
        Check(histOv.ConsecutiveDisputeCount==3&&histOv.State=="disagree"&&!histOv.VisionOverride(10.45f,out _,out _),"3 rapid large disputes (<0.45s) stay disagree before unbracketed frame");
        Image(histOv,10.9f,72f);
        Check(histOv.State=="angle_history"&&histOv.ConsecutiveDisputeCount==3&&!histOv.VisionOverride(10.95f,out _,out _),"unbracketed angle_history frame >=0.45s later cannot trigger VisionOverride");

        // Silent-gap decay inside SubmitVision: >1.8s gap after 2 large disputes without intervening Process(...) resets count to 1 (not 3) and avoids VisionOverride.
        var gapOv=Aligned();
        Image(gapOv,10.2f,72f);Image(gapOv,10.5f,72f);
        Check(gapOv.ConsecutiveDisputeCount==2&&gapOv.State=="disagree"&&!gapOv.VisionOverride(10.55f,out _,out _),"2 large disputes recorded before >1.8s silent gap");
        gapOv.ObservePosition(12.5f,1500);
        Image(gapOv,12.5f,72f);
        Check(gapOv.ConsecutiveDisputeCount==1&&gapOv.State=="disagree"&&!gapOv.VisionOverride(12.55f,out _,out _),"silent gap >1.8s inside SubmitVision resets ConsecutiveDisputeCount to 1 without VisionOverride");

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
        const string zeroKey="SuzumePortal.MainDoor.Zero.V1.BOARD.1";
        bool hadZero=PlayerPrefs.HasKey(zeroKey);int savedZero=PlayerPrefs.GetInt(zeroKey,-1);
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
        try
        {
            vision.Evidence.SetContext("BOARD",1,7,true,true,0,0);vision.Evidence.ObservePosition(10,1500);vision.Evidence.ObservePosition(10.1f,1500);Image(vision.Evidence,10,40);Image(vision.Evidence,10.1f,40);
            var before=JsonUtility.ToJson(physical.Settings);int commands=sent.Count;
            Check(physical.CaptureSimpleBaseline(false),"current-zero UI still succeeds");
            Check(link.Servo.HasSessionZero&&link.Servo.ZeroPosition==1500,"control zero still records current position");
            Check(JsonUtility.ToJson(physical.Settings)==before,"current-zero UI never teaches physical closed pose");
            Check(vision.Evidence.AngleAt(10.1f,out var a)&&Math.Abs(a-40)<.001,"control re-zero leaves visual angle unchanged");
            Check(sent.Count==commands,"visual alignment and UI zero issue no movement commands");
        }
        finally
        {
            typeof(DoorVisualVerification).GetMethod("OnDestroy",Hidden)?.Invoke(vision,null);
            typeof(PhysicalDoorOcclusion).GetMethod("OnDestroy",Hidden)?.Invoke(physical,null);
            typeof(PicoDoorBleLink).GetMethod("OnDestroy",Hidden)?.Invoke(link,null);
            UnityEngine.Object.DestroyImmediate(vision.gameObject);UnityEngine.Object.DestroyImmediate(physical.gameObject);UnityEngine.Object.DestroyImmediate(go);
            if(hadZero)PlayerPrefs.SetInt(zeroKey,savedZero);else PlayerPrefs.DeleteKey(zeroKey);
            PlayerPrefs.Save();
        }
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
