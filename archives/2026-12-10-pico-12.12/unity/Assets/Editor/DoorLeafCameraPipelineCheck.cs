using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

// Uses the production coroutine/model/decoder, not a second offline detector.
public static class DoorLeafCameraPipelineCheck
{
    [Serializable] public class Row {public string name,split;public DoorLeafCandidateMath.Candidate candidate;public double wallMs,maxSliceMs;public int passes;}
    [Serializable] public class Report {public List<Row> results=new List<Row>();public int contractChecks;public bool physicalAccuracyCertified=false,headsetFpsMeasured=false;}
    static void Assert(bool condition,string reason){if(!condition)throw new Exception(reason);}
    static void Drain(IEnumerator routine,Action yieldAction=null)
    {
        var stack=new Stack<IEnumerator>();stack.Push(routine);var watch=System.Diagnostics.Stopwatch.StartNew();
        try{while(stack.Count>0){if(watch.Elapsed.TotalSeconds>90)throw new TimeoutException("test timeout");var top=stack.Peek();if(!top.MoveNext()){(stack.Pop() as IDisposable)?.Dispose();continue;}if(top.Current is IEnumerator nested)stack.Push(nested);else{yieldAction?.Invoke();Thread.Sleep(1);}}}
        finally{while(stack.Count>0)(stack.Pop() as IDisposable)?.Dispose();}
    }
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_LEAF_RUNTIME_OUTPUT");if(string.IsNullOrEmpty(root))throw new Exception("output required");
        var manifest=JsonUtility.FromJson<DoorLeafRuntimeParityCheck.Manifest>(File.ReadAllText(Path.Combine(root,"manifest.json")));Assert(manifest?.cases?.Length>0,"no fixtures");
        var report=new Report();bool old=Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously;Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=true;
        try
        {
            var frame=new DoorCameraFrame{rgba=new byte[16],width=2,height=2,time=10};
            Assert(DoorLeafCameraBridge.FrameUsable(frame,true,10.1f),"fresh color accepted");
            Assert(!DoorLeafCameraBridge.FrameUsable(frame,false,10.1f),"old retained color must not masquerade as current capture");
            Assert(!DoorLeafCameraBridge.FrameUsable(frame,true,10.5f),"stale frame rejected");
            Assert(!DoorLeafCameraBridge.FrameUsable(frame,true,9.9f),"future frame rejected");
            frame.time=float.NaN;Assert(!DoorLeafCameraBridge.FrameUsable(frame,true,10),"NaN time rejected");frame.time=float.PositiveInfinity;Assert(!DoorLeafCameraBridge.FrameUsable(frame,true,10),"infinite time rejected");
            frame.time=10;frame.width=3;Assert(!DoorLeafCameraBridge.FrameUsable(frame,true,10),"image size mismatch rejected");
            Assert(!DoorLeafCameraBridge.FrameUsable(null,true,10),"missing image rejected");report.contractChecks+=8;
            using(var detector=DoorLeafCandidateDetector.Create())
            {
                foreach(var c in manifest.cases)
                {
                    byte[] rgba=File.ReadAllBytes(Path.Combine(root,c.rgba));DoorLeafCandidateMath.Candidate result=null;
                    Drain(detector.DetectAsync(rgba,c.width,c.height,x=>result=x,()=>true));Assert(result!=null&&!detector.IsRunning,"callback and release");
                    Assert(!result.precisionVerified&&!result.hingeIdentityVerified&&!result.usableAsAngleMeasurement&&result.role=="moving_leaf"&&result.cornerOrder=="TL_TR_BR_BL","role/certification boundary");
                    report.results.Add(new Row{name=c.name,split=c.split,candidate=result,wallMs=detector.LastMilliseconds,maxSliceMs=detector.MaximumSliceMilliseconds,passes=detector.LastPasses});
                    report.contractChecks+=2;Debug.Log("[LeafCameraPipeline] "+c.name+" available="+result.available+" wallMs="+detector.LastMilliseconds);
                }
                var first=manifest.cases[0];byte[] data=File.ReadAllBytes(Path.Combine(root,first.rgba));int callbacks=0;
                Drain(detector.DetectAsync(data,first.width,first.height,x=>callbacks++,()=>false));Assert(callbacks==0&&!detector.IsRunning,"cancel before work");report.contractChecks++;
                bool alive=true;Drain(detector.DetectAsync(data,first.width,first.height,x=>callbacks++,()=>alive),()=>alive=false);Assert(callbacks==0&&!detector.IsRunning,"cancel after yield");report.contractChecks++;
                alive=true;bool cancelledDuringSchedule=false;
                Drain(detector.DetectAsync(data,first.width,first.height,x=>callbacks++,()=>alive),()=>{if(detector.MaximumSliceMilliseconds>0){alive=false;cancelledDuringSchedule=true;}});
                Assert(cancelledDuringSchedule&&callbacks==0&&!detector.IsRunning,"cancel after native scheduling drains without callback");report.contractChecks++;
                alive=true;bool rejectedOnce=false;
                Drain(detector.DetectAsync(data,first.width,first.height,x=>callbacks++,()=>{if(detector.MaximumSliceMilliseconds>0&&!rejectedOnce){rejectedOnce=true;return false;}return true;}));
                Assert(rejectedOnce&&callbacks==0&&!detector.IsRunning,"cancel does not revive when predicate becomes true again");report.contractChecks++;
                bool failed=false;try{Drain(detector.DetectAsync(new byte[1],first.width,first.height,x=>callbacks++,()=>true));}catch{failed=true;}Assert(failed&&callbacks==0&&!detector.IsRunning,"invalid image releases ownership");report.contractChecks++;
                Drain(detector.DetectAsync(data,first.width,first.height,x=>callbacks++,()=>true));Assert(callbacks==1&&!detector.IsRunning,"recover after cancellation and invalid frame");report.contractChecks++;
            }
        }
        finally{Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=old;File.WriteAllText(Path.Combine(root,"Unity实际门板通道.json"),JsonUtility.ToJson(report,true));}
        Debug.Log("[LeafCameraPipeline] COMPLETE rows="+report.results.Count+" contractChecks="+report.contractChecks);
    }
}
