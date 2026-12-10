using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Unity.Barracuda;
using Stopwatch=System.Diagnostics.Stopwatch;

// Research-only tensor probe. Asset lives in Editor and is excluded from player builds.
public static class DoorBoundaryRound28Check
{
    [Serializable] public class Case { public string name,input,expected; }
    [Serializable] public class Manifest { public string model_asset,model_sha256; public Case[] cases; }
    [Serializable] public class Row { public string name,variant; public double milliseconds,maximumSliceMilliseconds; public float maxError,meanError; public int values,scheduleSlices,round; }
    [Serializable] public class Report { public string backend="CSharpBurst",scope="Desktop Unity reference tensors only; not PICO FPS or whole application"; public int layers; public List<Row> rows=new List<Row>(); }
    static float[] Floats(string p) { var b=File.ReadAllBytes(p);var a=new float[b.Length/4];Buffer.BlockCopy(b,0,a,0,b.Length);return a; }
    static void Write(string p,float[] a) { var b=new byte[a.Length*4];Buffer.BlockCopy(a,0,b,0,b.Length);File.WriteAllBytes(p,b); }
    public static void Benchmark(){BenchmarkImpl(true);}
    public static void BenchmarkBlocking(){BenchmarkImpl(false);}
    static void BenchmarkImpl(bool polling)
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND28_OUTPUT");var manifest=JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(root,"运行参考.json")));
        var a=ModelLoader.Load(AssetDatabase.LoadAssetAtPath<NNModel>(manifest.model_asset));
        var b=ModelLoader.Load(AssetDatabase.LoadAssetAtPath<NNModel>("Assets/Editor/DoorBoundaryResearch/edge_phase_batch4.onnx"));
        var report=new Report{scope=polling?"Alternating same-process warmed desktop Unity network timings; requested 1ms sleep polling, actual Windows timer resolution may be coarser. Not PICO frames or application latency.":"Blocking readback used only for isolated desktop network benchmark, not application execution. Alternating same-process warmed runs."};
        using(var wa=WorkerFactory.CreateWorker(WorkerFactory.Type.CSharpBurst,a))using(var wb=WorkerFactory.CreateWorker(WorkerFactory.Type.CSharpBurst,b))
        {
            var inputs=new float[manifest.cases.Length][];for(int i=0;i<inputs.Length;i++)inputs[i]=Floats(manifest.cases[i].input);
            for(int i=0;i<8;i++)foreach(var w in new[]{wa,wb})using(var t=new Tensor(4,64,96,6,inputs[i])){w.Execute(t);w.PeekOutput().ToReadOnlyArray();}
            for(int round=0;round<4;round++)for(int j=0;j<inputs.Length;j++)
            {
                int i=round%2==0?j:inputs.Length-1-j;
                for(int order=0;order<2;order++)
                {
                    bool phase=(i+round+order)%2==1;var w=phase?wb:wa;var row=new Row{name=manifest.cases[i].name,variant=phase?"phase":"original",round=round};
                    using(var t=new Tensor(4,64,96,6,inputs[i]))
                    {
                        var total=Stopwatch.StartNew();var schedule=w.StartManualSchedule(t);bool more=true;
                        while(more)
                        {
                            var slice=Stopwatch.StartNew();do{more=schedule.MoveNext();}while(more&&slice.Elapsed.TotalMilliseconds<1.5);
                            Unity.Jobs.JobHandle.ScheduleBatchedJobs();row.maximumSliceMilliseconds=Math.Max(row.maximumSliceMilliseconds,slice.Elapsed.TotalMilliseconds);row.scheduleSlices++;
                        }
                        var output=w.PeekOutput();bool ready=!polling;
                        while(!ready)
                        {
                            var slice=Stopwatch.StartNew();ready=output.PrepareCacheForAccess(blocking:false);row.maximumSliceMilliseconds=Math.Max(row.maximumSliceMilliseconds,slice.Elapsed.TotalMilliseconds);
                            if(!ready)System.Threading.Thread.Sleep(1);
                            if(total.Elapsed.TotalSeconds>5)throw new TimeoutException("probe readback timeout");
                        }
                        var read=Stopwatch.StartNew();output.ToReadOnlyArray();row.maximumSliceMilliseconds=Math.Max(row.maximumSliceMilliseconds,read.Elapsed.TotalMilliseconds);row.milliseconds=total.Elapsed.TotalMilliseconds;
                    }
                    report.rows.Add(row);
                }
            }
        }
        File.WriteAllText(Path.Combine(root,polling?"交替计时与非阻塞取回.json":"交替纯网络计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Boundary28] BENCHMARK COMPLETE "+report.rows.Count+" polling="+polling);
    }
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND28_OUTPUT");if(string.IsNullOrEmpty(root))throw new Exception("round28 output required");
        var manifest=JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(root,"运行参考.json")));
        bool phase=Environment.GetEnvironmentVariable("SUZUME_ROUND28_PHASE")=="1";string tag=phase?"等价改写_":"";
        var asset=AssetDatabase.LoadAssetAtPath<NNModel>(phase?"Assets/Editor/DoorBoundaryResearch/edge_phase_batch4.onnx":manifest.model_asset);if(asset==null)throw new Exception("research model missing/import failed");
        var model=ModelLoader.Load(asset);var report=new Report{layers=model.layers.Count};string output=Path.Combine(root,tag+"Unity网络输出");Directory.CreateDirectory(output);
        using(var worker=WorkerFactory.CreateWorker(WorkerFactory.Type.CSharpBurst,model))
        {
            for(int warm=0;warm<4;warm++)using(var t=new Tensor(4,64,96,6,Floats(manifest.cases[warm].input))) { worker.Execute(t);worker.PeekOutput().ToReadOnlyArray(); }
            foreach(var f in manifest.cases)
            {
                var row=new Row{name=f.name};var input=Floats(f.input);var expected=Floats(f.expected);
                using(var t=new Tensor(4,64,96,6,input))
                {
                    var watch=Stopwatch.StartNew();var schedule=worker.StartManualSchedule(t);bool more=true;
                    while(more)
                    {
                        var slice=Stopwatch.StartNew();do { more=schedule.MoveNext(); } while(more&&slice.Elapsed.TotalMilliseconds<1.5);
                        Unity.Jobs.JobHandle.ScheduleBatchedJobs();row.maximumSliceMilliseconds=Math.Max(row.maximumSliceMilliseconds,slice.Elapsed.TotalMilliseconds);row.scheduleSlices++;
                        // Probe pumps synchronously; real application frame intervals are not simulated.
                    }
                    var tensor=worker.PeekOutput();var sliceRead=Stopwatch.StartNew();var values=tensor.ToReadOnlyArray();row.milliseconds=watch.Elapsed.TotalMilliseconds;
                    row.maximumSliceMilliseconds=Math.Max(row.maximumSliceMilliseconds,sliceRead.Elapsed.TotalMilliseconds);
                    if(tensor.shape.batch!=4||tensor.shape.height!=64||tensor.shape.width!=96||tensor.shape.channels!=2||values.Length!=expected.Length)throw new Exception("shape mismatch "+tensor.shape);
                    row.values=values.Length;double sum=0;
                    for(int i=0;i<values.Length;i++) { if(float.IsNaN(values[i])||float.IsInfinity(values[i]))throw new Exception("nonfinite output");float d=Math.Abs(values[i]-expected[i]);row.maxError=Math.Max(row.maxError,d);sum+=d; }row.meanError=(float)(sum/values.Length);
                    Write(Path.Combine(output,f.name+".f32"),values);
                }
                report.rows.Add(row);Debug.Log("[Boundary28] "+row.name+" error="+row.maxError+" ms="+row.milliseconds+" slice="+row.maximumSliceMilliseconds);
            }
        }
        File.WriteAllText(Path.Combine(root,tag+"Unity网络核验.json"),JsonUtility.ToJson(report,true));Debug.Log("[Boundary28] COMPLETE "+report.rows.Count);
    }
}
