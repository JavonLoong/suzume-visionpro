using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Unity.Barracuda;
using Debug=UnityEngine.Debug;

// Explicit read-only benchmark. No camera capture, placement change or motor call.
// External fixtures let the same known inputs be checked on the headset later.
public sealed class LeafBackendProbe:MonoBehaviour
{
    public const string IntentKey="com.suzume.LEAF_BACKEND_PROBE";
    [Serializable] public class Case{public string name,kind,input,expected,source;public int width,height;}
    [Serializable] public class Manifest{public Case[] cases;}
    [Serializable] public class Result
    {public string name,kind,backend;public double wallMs,maxScheduleSliceMs,maxLogitError,maxProbabilityError;public int peakChanges;public bool passed;}
    [Serializable] public class Report
    {public string appVersion,device,graphicsApi,error;public bool allPassed,physicalAccuracyMeasured=false,renderFpsMeasured=false,motorCommandsSent=false;public List<Result> results;}

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using(var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using(var activity=unity.GetStatic<AndroidJavaObject>("currentActivity"))
            using(var intent=activity.Call<AndroidJavaObject>("getIntent"))
            {
                bool requested=intent.Call<bool>("getBooleanExtra",IntentKey,false);
                if(!requested)return;
                intent.Call("removeExtra",IntentKey);
                var go=new GameObject("LeafReadOnlyBackendProbe");DontDestroyOnLoad(go);go.AddComponent<LeafBackendProbe>();
            }
        }
        catch(Exception e){Debug.LogError("[LeafBackendProbe] startup failed: "+e.Message);}
#endif
    }
    IEnumerator Start()
    {
        string root=Path.Combine(Application.persistentDataPath,"leaf-backend-fixtures");
        var results=new List<Result>();string error=null;
        foreach(var backend in new[]{WorkerFactory.Type.CSharpBurst,WorkerFactory.Type.ComputePrecompiled})
        {
            var routine=Run(root,backend,results);
            try
            {
                while(true)
                {
                    bool more=false;
                    try{more=routine.MoveNext();}catch(Exception e){error=e.ToString();}
                    if(error!=null||!more)break;
                    yield return null;
                }
            }
            finally{(routine as IDisposable)?.Dispose();}
            if(error!=null)break;
        }
        string reportPath=Path.Combine(Application.persistentDataPath,"leaf-backend-probe-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+".json");
        File.WriteAllText(reportPath,JsonUtility.ToJson(MakeReport(results,error),true));
        Debug.Log("[LeafBackendProbe] COMPLETE report="+reportPath+" cases="+results.Count+" error="+(error??"none")+" motorCommands=false");
        Destroy(gameObject);
    }
    public static Report MakeReport(List<Result> results,string error=null)
    {
        bool passed=error==null&&results.Count>0;foreach(var r in results)passed&=r.passed;
        return new Report{appVersion=Application.version,device=SystemInfo.deviceModel,graphicsApi=SystemInfo.graphicsDeviceType.ToString(),error=error,allPassed=passed,results=results};
    }
    static float[] Floats(string root,string name,int expectedLength)
    {
        if(string.IsNullOrEmpty(name)||Path.GetFileName(name)!=name||!name.EndsWith(".f32",StringComparison.Ordinal))throw new Exception("invalid fixture name");
        string path=Path.Combine(root,name);if(new FileInfo(path).Length!=expectedLength*4L)throw new Exception("fixture size mismatch "+name);
        var bytes=File.ReadAllBytes(path);var values=new float[expectedLength];Buffer.BlockCopy(bytes,0,values,0,bytes.Length);return values;
    }
    public static IEnumerator Run(string root,WorkerFactory.Type backend,List<Result> results)
    {
        if(backend==WorkerFactory.Type.ComputePrecompiled&&!SystemInfo.supportsComputeShaders)throw new Exception("GPU compute unavailable");
        var manifest=JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(root,"manifest.json")));
        if(manifest?.cases==null||manifest.cases.Length==0||manifest.cases.Length>64)throw new Exception("invalid fixture manifest");
        foreach(var c in manifest.cases)
            if(!((c.kind=="global"&&c.width==384&&c.height==216)||(c.kind=="local"&&(c.width==192||c.width==320)&&c.height==c.width)))throw new Exception("unsupported fixture shape or kind");
        foreach(string kind in new[]{"global","local"})
        {
            bool warmed=false;string modelPath=Path.Combine(root,kind+".nn");
            if(new FileInfo(modelPath).Length>8*1024*1024)throw new Exception("model too large");
            using(var worker=WorkerFactory.CreateWorker(backend,ModelLoader.Load(modelPath)))
            foreach(var c in manifest.cases)if(c.kind==kind)
            {
                var data=Floats(root,c.input,c.width*c.height*5);var expected=Floats(root,c.expected,c.width*c.height*5);
                int repeats=warmed?1:2;
                for(int pass=0;pass<repeats;pass++)
                using(var tensor=new Tensor(1,c.height,c.width,5,data))
                {
                    var total=Stopwatch.StartNew();var schedule=worker.StartManualSchedule(tensor);bool more=true;double maximumSlice=0;
                    while(more)
                    {
                        var slice=Stopwatch.StartNew();
                        do{more=schedule.MoveNext();}while(more&&slice.Elapsed.TotalMilliseconds<1.5);
                        Unity.Jobs.JobHandle.ScheduleBatchedJobs();slice.Stop();maximumSlice=Math.Max(maximumSlice,slice.Elapsed.TotalMilliseconds);
                        if(more)yield return null;
                        if(total.Elapsed.TotalSeconds>30)throw new Exception("model scheduling timeout");
                    }
                    var output=worker.PeekOutput();
                    while(!output.PrepareCacheForAccess(blocking:false))
                    {if(total.Elapsed.TotalSeconds>30)throw new Exception("model readback timeout");yield return null;}
                    var actual=output.ToReadOnlyArray();total.Stop();
                    if(actual.Length!=expected.Length)throw new Exception("output shape mismatch");
                    var result=new Result{name=c.name,kind=kind,backend=backend.ToString(),wallMs=total.Elapsed.TotalMilliseconds,maxScheduleSliceMs=maximumSlice};
                    for(int i=0;i<actual.Length;i++)
                    {
                        if(float.IsNaN(actual[i])||float.IsInfinity(actual[i]))throw new Exception("nonfinite output");
                        result.maxLogitError=Math.Max(result.maxLogitError,Math.Abs(actual[i]-expected[i]));
                        result.maxProbabilityError=Math.Max(result.maxProbabilityError,Math.Abs(1/(1+Math.Exp(-actual[i]))-1/(1+Math.Exp(-expected[i]))));
                    }
                    for(int ch=0;ch<4;ch++){int a=ch,b=ch;for(int i=ch;i<actual.Length;i+=5){if(actual[i]>actual[a])a=i;if(expected[i]>expected[b])b=i;}if(a!=b)result.peakChanges++;}
                    result.passed=result.maxLogitError<.005&&result.maxProbabilityError<.001&&result.peakChanges==0;
                    if(repeats==1||pass==1){results.Add(result);Debug.Log("[LeafBackendProbe] "+JsonUtility.ToJson(result));}
                }
                warmed=true;
            }
        }
    }
}
