using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Unity.Barracuda;

// Real Barracuda CPU execution in headless Editor. No headset, servo, or rendered FPS.
public static class DoorAsyncFreshnessCheck
{
    [Serializable] public class Row {public string name;public bool passed;public double maximumStepMs,totalMs;public int steps;}
    [Serializable] public class Report {public string scope="Headless desktop Unity with real CSharpBurst models; not PICO FPS.";public List<Row> checks=new List<Row>();}
    static Report report=new Report();
    static void Check(string name,bool ok,Row run=null)
    {
        var r=run??new Row();r.name=name;r.passed=ok;report.checks.Add(r);
        if(!ok)throw new Exception("Failed: "+name);
    }
    static Row Drain(IEnumerator root)
    {
        var stack=new Stack<IEnumerator>();stack.Push(root);var all=Stopwatch.StartNew();var r=new Row();
        while(stack.Count>0)
        {
            if(all.Elapsed.TotalSeconds>60)throw new TimeoutException("coroutine did not drain");
            var e=stack.Peek();var step=Stopwatch.StartNew();bool more=e.MoveNext();step.Stop();
            r.maximumStepMs=Math.Max(r.maximumStepMs,step.Elapsed.TotalMilliseconds);r.steps++;
            if(!more){(stack.Pop() as IDisposable)?.Dispose();continue;}
            if(e.Current is IEnumerator nested)stack.Push(nested);else System.Threading.Thread.Sleep(1);
        }
        r.totalMs=all.Elapsed.TotalMilliseconds;return r;
    }
    static Vector2[] Points()=>new[]{new Vector2(240,100),new Vector2(380,105),new Vector2(245,380),new Vector2(375,385)};
    static bool Same(Vector2[] a,Vector2[] b){for(int i=0;i<4;i++)if(Vector2.Distance(a[i],b[i])>.001f)return false;return true;}
    static bool Same(float[] a,float[] b){for(int i=0;i<4;i++)if(float.IsNaN(a[i])||Mathf.Abs(a[i]-b[i])>.0001f)return false;return true;}
    static bool Untouched(float[] scores){foreach(var x in scores)if(x!=-99)return false;return true;}
    static float[] Scores()=>new[]{-99f,-99f,-99f,-99f};
    public static void Run()
    {
        string dest=Environment.GetEnvironmentVariable("SUZUME_ASYNC_CHECK_OUTPUT");
        if(string.IsNullOrEmpty(dest))throw new Exception("output directory required");
        bool old=Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously;
        Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=true;
        try
        {
            var f=new DoorCameraFrame{width=640,height=480,gray=new byte[640*480],time=1};
            for(int y=0;y<480;y++)for(int x=0;x<640;x++)f.gray[y*640+x]=(byte)((x*3+y*5+(x*y)%31)%256);
            using(var refiner=DoorCornerRefiner.Create())
            {
                if(refiner==null)throw new Exception("corner model unavailable");
                var expected=new Vector2[4];var expectedScores=new float[4];
                bool expectedOk=refiner.TryRefine(f,Points(),expected,expectedScores); // Warm-up and independent synchronous reference.
                var actual=new Vector2[4];var scores=Scores();int callbacks=0;bool accepted=true;int validityCalls=0;
                var run=Drain(refiner.RefineAsync(f,Points(),actual,scores,x=>{accepted=x;callbacks++;},()=>false));
                Check("refiner_invalid_at_start_no_decode",!accepted&&callbacks==1&&!refiner.IsRunning&&Untouched(scores),run);
                callbacks=0;validityCalls=0;scores=Scores();
                run=Drain(refiner.RefineAsync(f,Points(),actual,scores,x=>{accepted=x;callbacks++;},()=>++validityCalls<2));
                Check("refiner_cancel_after_sampling_no_decode",!accepted&&callbacks==1&&!refiner.IsRunning&&Untouched(scores),run);
                callbacks=0;validityCalls=0;scores=Scores();
                run=Drain(refiner.RefineAsync(f,Points(),actual,scores,x=>{accepted=x;callbacks++;},()=>++validityCalls!=4));
                Check("refiner_inflight_cancel_stays_cancelled_after_validity_returns",!accepted&&callbacks==1&&!refiner.IsRunning&&Untouched(scores)&&validityCalls>=4,run);
                callbacks=0;scores=Scores();
                run=Drain(refiner.RefineAsync(f,Points(),actual,scores,x=>{accepted=x;callbacks++;},()=>true));
                Check("refiner_recovers_and_matches_sync_corners_and_scores",accepted==expectedOk&&callbacks==1&&!refiner.IsRunning&&Same(actual,expected)&&Same(scores,expectedScores),run);
            }
            using(var detector=BarracudaDoorDetector.Create(WorkerFactory.Type.CSharpBurst))
            {
                if(detector==null)throw new Exception("detector model unavailable");
                var region=new Rect(0,0,640,480);var expected=new Vector2[4];var expectedScores=new float[4];
                bool expectedOk=detector.TryDetectGuided(f,region,expected,expectedScores);detector.Reset();
                var actual=new Vector2[4];var scores=Scores();int callbacks=0,validityCalls=0;bool accepted=true;
                var run=Drain(detector.DetectGuidedAsync(f,region,actual,scores,x=>{accepted=x;callbacks++;},()=>++validityCalls<3));
                Check("detector_cancel_after_sampling_skips_inference",!accepted&&callbacks==1&&detector.LastPasses==0&&!detector.IsRunning&&Untouched(scores),run);
                detector.Reset();callbacks=0;validityCalls=0;scores=Scores();
                run=Drain(detector.DetectGuidedAsync(f,region,actual,scores,x=>{accepted=x;callbacks++;},()=>++validityCalls!=4));
                Check("detector_inflight_cancel_drains_without_decode_or_second_pass",!accepted&&callbacks==1&&detector.LastPasses==1&&!detector.IsRunning&&Untouched(scores),run);
                detector.Reset();callbacks=0;validityCalls=0;scores=Scores();
                run=Drain(detector.DetectGuidedAsync(f,region,actual,scores,x=>{accepted=x;callbacks++;},()=>{if(++validityCalls==4)detector.Reset();return true;}));
                Check("detector_reset_invalidates_inflight_generation",!accepted&&callbacks==1&&detector.LastPasses==1&&!detector.IsRunning&&Untouched(scores),run);
                detector.Reset();callbacks=0;scores=Scores();
                run=Drain(detector.DetectGuidedAsync(f,region,actual,scores,x=>{accepted=x;callbacks++;},()=>true));
                Check("detector_recovers_and_matches_sync_corners_and_scores",accepted==expectedOk&&callbacks==1&&!detector.IsRunning&&Same(actual,expected)&&Same(scores,expectedScores),run);
            }
        }
        finally
        {
            Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=old;
            File.WriteAllText(Path.Combine(dest,"Unity真实模型异步检查.json"),JsonUtility.ToJson(report,true));
        }
    }
}
