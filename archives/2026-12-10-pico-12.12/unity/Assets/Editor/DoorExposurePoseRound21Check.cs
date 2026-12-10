using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

public static class DoorExposurePoseRound21Check
{
    [Serializable] sealed class Report { public List<string> passed=new List<string>(); public bool headsetTested=false; public float largestMatrixError,unpairedFixtureErrorMm; public string limitations="Deterministic desktop fixtures and native ABI checks, not headset accuracy/FPS."; }
    static Report report;
    static void Check(bool ok,string text){if(!ok)throw new Exception(text);report.passed.Add(text);}
    sealed class Fake : IDoorExposurePoseRuntime
    {
        public long now=2592000000000000L,captured=2591999960000000L,lastXr,advanceOnLocate;
        public ulong flags=15,lastSpace; public int calls; public bool clock=true,conversion=true,location=true;
        public Pose pose=new Pose(new Vector3(.12f,1.6f,-.31f),Quaternion.Euler(8,18,-2));
        public bool MonotonicNow(out long ns){ns=now;return clock;}
        public bool CaptureToMonotonic(long time,out long ns){lastXr=time;ns=captured;return conversion;}
        public bool Locate(long time,ulong space,out Pose p,out ulong f){calls++;lastXr=time;lastSpace=space;p=pose;f=flags;now+=advanceOnLocate;return location;}
    }
    static Matrix4x4 Origin=>Matrix4x4.TRS(new Vector3(12,.8f,-3),Quaternion.Euler(0,147,0),Vector3.one);
    static Matrix4x4 Extrinsic=>Matrix4x4.TRS(new Vector3(-.03f,.01f,.04f),Quaternion.Euler(0,1,0),Vector3.one);
    const long XrTime=1234567890123456;
    static float Error(Matrix4x4 a,Matrix4x4 b){float e=0;for(int i=0;i<16;i++)e=Mathf.Max(e,Mathf.Abs(a[i]-b[i]));return e;}
    static Matrix4x4 Expected(Pose p){var flip=Matrix4x4.Scale(new Vector3(1,1,-1));return Origin*flip*Matrix4x4.TRS(p.position,p.rotation,Vector3.one)*flip*Extrinsic;}
    static bool Resolve(DoorExposurePoseResolver r,DoorExposurePoseSample s,out string reason)
        =>r.Resolve(s,XrTime,Origin,Extrinsic,out _,out _,out _,out reason);
    static void Fault(Action<Fake> change,string expected)
    {
        var n=new Fake();var r=new DoorExposurePoseResolver(n);r.Start(7);var s=r.Sample(Origin,100);change(n);
        Check(!Resolve(r,s,out string reason)&&reason==expected,expected);
    }
    static void MainChecks()
    {
        var n=new Fake();var r=new DoorExposurePoseResolver(n);r.Start(7);var s=r.Sample(Origin,100);
        Check(r.Resolve(s,XrTime,Origin,Extrinsic,out var actual,out float t,out float age,out var why),"valid exposure pose resolves");
        Check(n.lastXr==XrTime&&n.lastSpace==7,"locate uses original XrTime and current app space");
        float error=Error(actual,Expected(n.pose));report.largestMatrixError=error;
        Check(error<.00001f,"world origin, eye pose and converted camera extrinsics compose correctly");
        Check(Mathf.Abs(t-99.96f)<.00001f&&Mathf.Abs(age-.04f)<.000001f,"30-day uptime preserves 40 ms exposure age");
        var later=n.pose;later.position+=new Vector3(.04f,0,0);later.rotation*=Quaternion.Euler(0,12,0);
        report.unpairedFixtureErrorMm=Vector3.Distance(Expected(later).GetColumn(3),actual.GetColumn(3))*1000;
        Check(report.unpairedFixtureErrorMm>25,"test fixture exposes stale-head-pose position error");
        n.now+=30000000;
        Check(r.Resolve(s,XrTime,Origin,Extrinsic,out actual,out t,out age,out why)&&Error(actual,Expected(n.pose))<.00001f&&Mathf.Abs(age-.07f)<.000001f,"delayed copy changes age, not capture pose");
        n.captured=n.now+1000000;
        Check(Resolve(r,s,out why),"1 ms clock rounding tolerance");
        n.captured=n.now+3000000;
        Check(!Resolve(r,s,out why)&&why=="capture_time_out_of_range","future frame rejected");
        Fault(x=>x.captured=x.now-251000000,"capture_time_out_of_range");
        Fault(x=>x.advanceOnLocate=220000000,"capture_expired_during_lookup");
        Fault(x=>x.conversion=false,"capture_clock_conversion_failed");
        Fault(x=>x.clock=false,"monotonic_clock_invalid");
        Fault(x=>x.now-=10000000,"monotonic_clock_invalid");
        Fault(x=>x.location=false,"capture_pose_lookup_failed");
        for(ulong flags=0;flags<16;flags++)
        {
            var f=new Fake{flags=flags};var q=new DoorExposurePoseResolver(f);q.Start(7);
            Check(Resolve(q,q.Sample(Origin,100),out why)==(flags==15),"location flags "+flags+" require tracked position and orientation");
        }
        Fault(x=>x.pose.rotation=new Quaternion(),"capture_pose_invalid");
        Fault(x=>x.pose.rotation=new Quaternion(float.NaN,0,0,1),"capture_pose_invalid");
        Fault(x=>x.pose.position=new Vector3(float.PositiveInfinity,0,0),"capture_pose_invalid");
        n=new Fake();r=new DoorExposurePoseResolver(n);r.Start(7);s=r.Sample(Origin,100);
        Check(!r.Resolve(s,0,Origin,Extrinsic,out _,out _,out _,out _),"zero XrTime rejected");
        Check(!r.Resolve(s,XrTime,Origin,Matrix4x4.Scale(Vector3.one*2),out _,out _,out _,out _),"scaled extrinsics rejected");
        Check(!r.Sample(Matrix4x4.Scale(new Vector3(-1,1,1)),100).valid,"mirrored origin rejected");
        Check(!r.Sample(Origin,float.NaN).valid,"invalid Unity timestamp rejected");
        var moved=Origin;moved[0,3]+=.01f;
        Check(!r.Resolve(s,XrTime,moved,Extrinsic,out _,out _,out _,out why)&&why=="tracking_context_changed","moving world origin cancels old sample");
        r.ContextChanged(7);Check(!Resolve(r,s,out why),"same space handle recenter invalidates sample");
        s=r.Sample(Origin,100);r.ContextChanged(8);Check(!Resolve(r,s,out why),"changed app space invalidates sample");
        s=r.Sample(Origin,100);r.Stop();r.Start(8);Check(!Resolve(r,s,out why),"session restart invalidates sample");
        s=r.Sample(Origin,100);var other=new DoorExposurePoseResolver(n);other.Start(8);Check(!Resolve(other,s,out why),"new instance rejects prior instance sample");
        var task=Task.Run(()=>{try{r.Sample(Origin,100);return false;}catch(InvalidOperationException){return true;}});task.Wait();
        Check(task.Result,"XR pose calls rejected on worker thread");
        r.Stop();Check(!r.Sample(Origin,100).valid,"stopped session unavailable");
        r.Start(0);Check(!r.Sample(Origin,100).valid,"zero app space unavailable");
        n.clock=false;r.Start(8);Check(!r.Sample(Origin,100).valid,"missing monotonic clock leaves sample unavailable");
        long value;Check(DoorExposurePoseFeature.TryNanoseconds(new DoorExposurePoseFeature.Timespec{seconds=2592000,nanoseconds=123456789},out value)&&value==2592000123456789L,"timespec converts without rounding");
        Check(!DoorExposurePoseFeature.TryNanoseconds(new DoorExposurePoseFeature.Timespec{seconds=long.MaxValue,nanoseconds=1},out _),"timespec overflow rejected");
        Check(!DoorExposurePoseFeature.TryNanoseconds(new DoorExposurePoseFeature.Timespec{seconds=1,nanoseconds=1000000000},out _),"unnormalized timespec rejected");
        var random=new System.Random(21);float maximum=0;
        for(int i=0;i<1000;i++)
        {
            n=new Fake{pose=new Pose(new Vector3((float)random.NextDouble(),1.6f,(float)random.NextDouble()),Quaternion.Euler((float)random.NextDouble()*360,(float)random.NextDouble()*360,(float)random.NextDouble()*360))};
            r=new DoorExposurePoseResolver(n);r.Start(7);s=r.Sample(Origin,100);
            if(!r.Resolve(s,XrTime,Origin,Extrinsic,out actual,out _,out _,out _))throw new Exception("random pose rejected");
            maximum=Mathf.Max(maximum,Error(actual,Expected(n.pose)));
        }
        report.largestMatrixError=Mathf.Max(report.largestMatrixError,maximum);Check(maximum<.00001f,"1000 seeded rotations match independent reflection-matrix calculation");
        var meta=DoorTrainingCapture.Describe(new DoorCameraFrame{width=1,height=1,rgba=new byte[4],cameraToWorld=Matrix4x4.identity,poseCorrected=true,nativeCaptureTime=XrTime,capturePoseStatus="openxr_capture_pose_paired",captureAge=.04f},"door","test","offline");
        Check(meta.nativeCaptureTime==XrTime&&meta.capturePoseStatus=="openxr_capture_pose_paired"&&meta.poseCorrected,"training metadata preserves pose provenance and exposure timestamp");
    }

    static readonly Dictionary<string,IntPtr> entrypoints=new Dictionary<string,IntPtr>();
    static readonly List<Delegate> roots=new List<Delegate>();
    static int GetProc(ulong instance,string name,out IntPtr p){entrypoints.TryGetValue(name,out p);return instance==123&&p!=IntPtr.Zero?0:-7;}
    static int Create(ulong session,ref DoorExposurePoseFeature.ReferenceSpaceInfo info,out ulong space){space=55;return 0;}
    static int Destroy(ulong space)=>0;
    static int Locate(ulong space,ulong app,long time,ref DoorExposurePoseFeature.SpaceLocation location)
    {if(space!=55||app!=7||time!=XrTime||location.type!=42)return -1;location.flags=15;location.orientationW=1;location.positionZ=-.3f;return 0;}
    static int Convert(ulong instance,long time,out DoorExposurePoseFeature.Timespec result)
    {result=new DoorExposurePoseFeature.Timespec{seconds=2592000,nanoseconds=987654321};return instance==123&&time==XrTime?0:-1;}
    static void AbiChecks()
    {
        Check(IntPtr.Size==8&&Marshal.SizeOf<DoorExposurePoseFeature.ReferenceSpaceInfo>()==48&&Marshal.SizeOf<DoorExposurePoseFeature.SpaceLocation>()==56&&Marshal.SizeOf<DoorExposurePoseFeature.Timespec>()==16,"managed ABI sizes 48/56/16 bytes");
        Check(Marshal.OffsetOf<DoorExposurePoseFeature.ReferenceSpaceInfo>("orientationX").ToInt32()==20&&Marshal.OffsetOf<DoorExposurePoseFeature.SpaceLocation>("flags").ToInt32()==16&&Marshal.OffsetOf<DoorExposurePoseFeature.SpaceLocation>("positionX").ToInt32()==40,"managed ABI field offsets");
        Type owner=typeof(DoorExposurePoseFeature);
        foreach(var row in new[]{new[]{"GetProc","GetProc","get"},new[]{"CreateSpace","Create","xrCreateReferenceSpace"},new[]{"DestroySpace","Destroy","xrDestroySpace"},new[]{"LocateSpace","Locate","xrLocateSpace"},new[]{"ConvertTime","Convert","xrConvertTimeToTimespecTimeKHR"}})
        {
            var d=Delegate.CreateDelegate(owner.GetNestedType(row[0],BindingFlags.NonPublic),typeof(DoorExposurePoseRound21Check).GetMethod(row[1],BindingFlags.Static|BindingFlags.NonPublic));roots.Add(d);entrypoints[row[2]]=Marshal.GetFunctionPointerForDelegate(d);
        }
        Type runtime=owner.GetNestedType("NativeRuntime",BindingFlags.NonPublic);
        var native=(IDoorExposurePoseRuntime)Activator.CreateInstance(runtime,BindingFlags.Instance|BindingFlags.Public,null,new object[]{(ulong)123,entrypoints["get"]},null);
        runtime.GetField("viewSpace").SetValue(native,(ulong)55);
        Check(native.CaptureToMonotonic(XrTime,out long time)&&time==2592000987654321L,"production native delegate clock dispatch");
        Check(native.Locate(XrTime,7,out var p,out var flags)&&flags==15&&Math.Abs(p.position.z+.3f)<.00001f,"production native delegate pose dispatch");
        Check(!native.Locate(XrTime,8,out _,out _),"native lookup failure propagates");
        entrypoints.Remove("xrLocateSpace");bool failed=false;try{Activator.CreateInstance(runtime,BindingFlags.Instance|BindingFlags.Public,null,new object[]{(ulong)123,entrypoints["get"]},null);}catch(TargetInvocationException){failed=true;}
        Check(failed,"missing native entrypoint fails optional feature initialization");
        GC.KeepAlive(roots);
    }
    static void IntegrationChecks()
    {
        var n=new Fake();var resolver=new DoorExposurePoseResolver(n);resolver.Start(7);
        var feature=ScriptableObject.CreateInstance<DoorExposurePoseFeature>();
        var current=typeof(DoorExposurePoseFeature).GetField("current",BindingFlags.Static|BindingFlags.NonPublic);
        var originField=typeof(HeadsetBootstrap).GetField("<Origin>k__BackingField",BindingFlags.Static|BindingFlags.NonPublic);
        object saved=current.GetValue(null),savedOrigin=originField.GetValue(null);
        var origin=new GameObject("曝光检查坐标原点");var head=new GameObject("曝光检查头部");head.transform.SetParent(origin.transform,false);
        origin.transform.SetPositionAndRotation(Origin.GetColumn(3),Origin.rotation);
        var camera=new PicoDoorCamera();
        try
        {
            typeof(DoorExposurePoseFeature).GetField("resolver",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(feature,resolver);
            typeof(DoorExposurePoseFeature).GetField("appSpace",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(feature,(ulong)7);
            current.SetValue(null,feature);originField.SetValue(null,origin.transform);
            var sample=camera.SamplePose(head.transform,100);
            var f=new DoorCameraFrame{nativeCaptureTime=XrTime,exposure=sample.exposure,cameraToWorld=Matrix4x4.identity,time=100,rgba=new byte[4],width=1,height=1};
            camera.CompleteFramePose(f);
            DoorExposurePoseResolver.TryUnityPose(n.pose,out var headPose);
            Check(f.poseCorrected&&Error(f.cameraToWorld,Origin*headPose)<.00001f,"actual camera completion applies exposure pose");
            Check(PicoDoorCamera.FrameContextCurrent(f),"actual camera frame reports current tracking context");
            origin.transform.position+=Vector3.right*.02f;
            Check(!PicoDoorCamera.FrameContextCurrent(f),"actual camera rejects origin motion after completion");
            origin.transform.position-=Vector3.right*.02f;
            DoorExposurePoseFeature.TrackingOriginChanged();
            Check(!PicoDoorCamera.FrameContextCurrent(f),"actual recenter callback invalidates completed frame");
            camera.CompleteFramePose(f);Check(!f.poseCorrected&&f.capturePoseStatus=="tracking_context_changed","repeated completion cannot reuse pre-recenter pose");
            var raw=f.rgba;current.SetValue(null,null);camera.CompleteFramePose(f);
            Check(!f.poseCorrected&&f.rgba==raw,"missing optional feature retains raw photo without certifying pose");
            current.SetValue(null,feature);head.transform.SetParent(null,true);
            Check(!camera.SamplePose(head.transform,100).exposure.valid,"unexpected head hierarchy is not silently reinterpreted");
            Check(PicoDoorCamera.FrameContextCurrent(new DoorCameraFrame()),"legacy Enterprise/replay context remains compatible");
        }
        finally
        {
            current.SetValue(null,saved);originField.SetValue(null,savedOrigin);
            UnityEngine.Object.DestroyImmediate(head);UnityEngine.Object.DestroyImmediate(origin);UnityEngine.Object.DestroyImmediate(feature);
        }
    }
    public static void Run()
    {
        report=new Report();MainChecks();AbiChecks();IntegrationChecks();
        string output=Environment.GetEnvironmentVariable("SUZUME_ROUND21_OUTPUT");if(string.IsNullOrEmpty(output))throw new Exception("round output required");Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output,"曝光位姿离线检查.json"),JsonUtility.ToJson(report,true));
        DoorLeafReferenceCheck.Run();DoorCaptureTimingCheck.Run();
        AssetDatabase.SaveAssets();Debug.Log("[DoorExposurePoseRound21] PASS "+report.passed.Count+" checks; hardware unverified");
    }
    public static void Regression()
    { Run(); DoorLeafReferenceCheck.Replay(); DoorAngleEvidenceCheck.RunRegression(); }
    public static void BuildTestPackage()
    {
        DoorLeafAssetReleaseCheck.Export();BuildPicoApk.BuildSeparateTrial();
        var settings=UnityEngine.XR.OpenXR.OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        var feature=settings.GetFeature<DoorExposurePoseFeature>();
        if(feature==null||!feature.enabled)throw new Exception("Exposure pose feature was not enabled in build settings");
        File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("SUZUME_ROUND21_OUTPUT"),"构建功能配置.txt"),"PASS: DoorExposurePoseFeature enabled; XR_KHR_convert_timespec_time optional. Passthrough and Enterprise fallback retained.\n");
    }
}
