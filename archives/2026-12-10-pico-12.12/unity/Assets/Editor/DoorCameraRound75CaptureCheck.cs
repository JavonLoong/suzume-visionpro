using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using UnityEngine;
using Unity.XR.PXR;
public static class DoorCameraRound75NativeFixture
{
    public struct Data{public uint width,height,stride,pixelStride,bufferSize;public IntPtr buffer;}
    public static Data data;public static int acquireCalls,getCalls,releaseCalls;public static bool acquireFailure,getFailure;
    public static void Reset(){acquireCalls=getCalls=releaseCalls=0;acquireFailure=getFailure=false;}
    public static PxrResult AcquireCameraImage(XrCameraIdPICO id,long last,out ulong image,out long captured){acquireCalls++;image=17;captured=456789;return acquireFailure?(PxrResult)(-1):PxrResult.SUCCESS;}
    public static PxrResult GetCameraImageData(XrCameraIdPICO id,ulong image,out Data value){getCalls++;value=data;return getFailure?(PxrResult)(-1):PxrResult.SUCCESS;}
    public static PxrResult ReleaseCameraImage(XrCameraIdPICO id,ulong image){releaseCalls++;return PxrResult.SUCCESS;}
}
public static class DoorCameraRound75CaptureCheck
{
    [Serializable] public class Report{public int validCases,rejectedCases;public long comparedBytes;public bool productionChanged=false,headsetTested=false,sourceOutsideConversionUnchanged=true;public List<DoorCameraRound75Check.Pair> timing=new List<DoorCameraRound75Check.Pair>();}
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    static void Bytes(byte[] a,byte[] b,Report r){Need((a==null)==(b==null),"array presence");if(a==null)return;Need(a.Length==b.Length,"length");for(int i=0;i<a.Length;i++)if(a[i]!=b[i])throw new Exception("pixel "+i);r.comparedBytes+=a.Length;}
    static void Compare(DoorCameraFrame a,DoorCameraFrame b,Report r)
    {
        Bytes(a.gray,b.gray,r);Bytes(a.rgba,b.rgba,r);var ag=a.gray;var ar=a.rgba;var bg=b.gray;var br=b.rgba;
        a.gray=a.rgba=b.gray=b.rgba=null;Need(JsonUtility.ToJson(a)==JsonUtility.ToJson(b),"frame metadata mismatch");a.gray=ag;a.rgba=ar;b.gray=bg;b.rgba=br;
        Need(a.exposure.Equals(b.exposure),"exposure metadata mismatch");
    }
    static void Configure(object o,bool capturing=true)
    {
        var type=o.GetType();var flags=BindingFlags.NonPublic|BindingFlags.Instance;type.GetField("_capturing",flags).SetValue(o,capturing);type.GetField("_headToCamera",flags).SetValue(o,Matrix4x4.TRS(new Vector3(.02f,0,.01f),Quaternion.Euler(1,2,3),Vector3.one));
        type.GetProperty("Width").SetValue(o,2048);type.GetProperty("Height").SetValue(o,1536);
        foreach(var n in new[]{"_fx","_fy","_cx","_cy"})type.GetField(n,flags).SetValue(o,520f);
    }
    static double Time(Action a){var w=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<8;i++)a();return w.Elapsed.TotalMilliseconds/8;}
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND75_OUTPUT");var report=new Report();var rng=new System.Random(7517);var old=new DoorCameraRound75OriginalCapture();var candidate=new DoorCameraRound75CandidateCapture();Configure(old);Configure(candidate);
        var sample=new DoorCameraPoseSample{time=12.75f,headToWorld=Matrix4x4.TRS(new Vector3(1,2,3),Quaternion.Euler(20,30,40),Vector3.one),exposure=new DoorExposurePoseSample{reason="fixture"}};
        try
        {
            for(int test=0;test<64;test++)
            {
                int w=rng.Next(1,129),h=rng.Next(1,103),step=3+test%6,stride=w*step+test%31;var input=new byte[stride*h];rng.NextBytes(input);IntPtr ptr=Marshal.AllocHGlobal(input.Length);
                try
                {
                    Marshal.Copy(input,0,ptr,input.Length);DoorCameraRound75NativeFixture.data=new DoorCameraRound75NativeFixture.Data{width=(uint)w,height=(uint)h,stride=(uint)stride,pixelStride=(uint)step,bufferSize=(uint)input.Length,buffer=ptr};
                    var a=new DoorCameraFrame();var b=new DoorCameraFrame();foreach(bool color in new[]{false,true,true,false})
                    {
                        DoorCameraRound75NativeFixture.Reset();Need(old.TryAcquire(sample,a,color),"original capture");Need(DoorCameraRound75NativeFixture.acquireCalls==1&&DoorCameraRound75NativeFixture.getCalls==1&&DoorCameraRound75NativeFixture.releaseCalls==1,"original release");
                        DoorCameraRound75NativeFixture.Reset();Need(candidate.TryAcquire(sample,b,color),"candidate capture");Need(DoorCameraRound75NativeFixture.acquireCalls==1&&DoorCameraRound75NativeFixture.getCalls==1&&DoorCameraRound75NativeFixture.releaseCalls==1,"candidate release");Compare(a,b,report);report.validCases++;
                    }
                }finally{Marshal.FreeHGlobal(ptr);}
            }
            for(int test=0;test<9;test++)
            {
                var data=new DoorCameraRound75NativeFixture.Data{width=4,height=4,stride=16,pixelStride=4,bufferSize=64,buffer=new IntPtr(1)};
                if(test==3)data.buffer=IntPtr.Zero;if(test==4)data.width=0;if(test==5)data.height=0;if(test==6)data.pixelStride=2;if(test==7)data.stride=15;if(test==8)data.bufferSize=63;DoorCameraRound75NativeFixture.data=data;Configure(old,test!=0);Configure(candidate,test!=0);
                var a=new DoorCameraFrame{capturePoseStatus="preserve"};var b=new DoorCameraFrame{capturePoseStatus="preserve"};
                DoorCameraRound75NativeFixture.Reset();DoorCameraRound75NativeFixture.acquireFailure=test==1;DoorCameraRound75NativeFixture.getFailure=test==2;bool oa=old.TryAcquire(sample,a,true);int ac=DoorCameraRound75NativeFixture.acquireCalls,gc=DoorCameraRound75NativeFixture.getCalls,rc=DoorCameraRound75NativeFixture.releaseCalls;
                DoorCameraRound75NativeFixture.Reset();DoorCameraRound75NativeFixture.acquireFailure=test==1;DoorCameraRound75NativeFixture.getFailure=test==2;bool cb=candidate.TryAcquire(sample,b,true);
                Need(!oa&&!cb&&ac==DoorCameraRound75NativeFixture.acquireCalls&&gc==DoorCameraRound75NativeFixture.getCalls&&rc==DoorCameraRound75NativeFixture.releaseCalls,"rejection/release "+test);Compare(a,b,report);report.rejectedCases++;
            }
            Configure(old);Configure(candidate);DoorCameraRound75NativeFixture.Reset();
            foreach(bool color in new[]{true,false})foreach(var spec in new[]{new[]{1024,768,4,0},new[]{2048,1536,4,0},new[]{2048,1536,4,64},new[]{2048,1536,3,17},new[]{2048,1536,8,64}})
            {
                int w=spec[0],h=spec[1],step=spec[2],stride=w*step+spec[3];var bytes=new byte[stride*h];rng.NextBytes(bytes);IntPtr ptr=Marshal.AllocHGlobal(bytes.Length);
                try
                {
                    Marshal.Copy(bytes,0,ptr,bytes.Length);DoorCameraRound75NativeFixture.data=new DoorCameraRound75NativeFixture.Data{width=(uint)w,height=(uint)h,stride=(uint)stride,pixelStride=(uint)step,bufferSize=(uint)bytes.Length,buffer=ptr};
                    var a=new DoorCameraFrame();var b=new DoorCameraFrame();Action oa=()=>{if(!old.TryAcquire(sample,a,color))throw new Exception("original benchmark capture");};Action ca=()=>{if(!candidate.TryAcquire(sample,b,color))throw new Exception("candidate benchmark capture");};for(int k=0;k<4;k++){oa();ca();}Compare(a,b,report);
                    var pair=new DoorCameraRound75Check.Pair{name=w+"x"+h+"_step"+step+"_padding"+spec[3]+"_"+(color?"color":"gray"),color=color,width=w,height=h,stride=stride,step=step};
                    for(int round=0;round<6;round++){if(round%2==0){pair.originalMs[round]=Time(oa);pair.candidateMs[round]=Time(ca);}else{pair.candidateMs[round]=Time(ca);pair.originalMs[round]=Time(oa);}}
                    report.timing.Add(pair);Debug.Log("[Capture75] timed "+pair.name);
                }finally{Marshal.FreeHGlobal(ptr);}
            }
        }
        finally{Configure(old,false);Configure(candidate,false);old.Dispose();candidate.Dispose();}
        File.WriteAllText(Path.Combine(root,"完整取图函数一致性与计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Capture75] PASS valid="+report.validCases+" rejected="+report.rejectedCases);
    }
}
