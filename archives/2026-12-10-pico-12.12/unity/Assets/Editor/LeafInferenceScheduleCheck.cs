using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Unity.Barracuda;

// Offline scheduling measurements. These are not a rendered frame rate measurement.
public static class LeafInferenceScheduleCheck
{
    static float[] Floats(string path){byte[] b=File.ReadAllBytes(path);var a=new float[b.Length/4];Buffer.BlockCopy(b,0,a,0,b.Length);return a;}
    public static void Run()
    {
        string dir=Environment.GetEnvironmentVariable("SUZUME_LEAF_CHECK_OUTPUT");
        if(string.IsNullOrEmpty(dir))throw new Exception("output path required");
        var manifest=JsonUtility.FromJson<LeafCandidateInferenceCheck.Manifest>(File.ReadAllText(Path.Combine(dir,"输入清单.json")));
        var seen=new HashSet<string>();var records=new List<string>{"kind,schedule_step,operation_label,blocking_ms"};
        var summary=new List<string>{"Desktop CPU schedule profile; no XR rendering; not PICO FPS."};
        bool previous=Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously;
        try
        {
            Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=true;
            foreach(var c in manifest.cases)
            {
                if(!seen.Add(c.kind))continue;
                string name=c.kind=="global"?"global_leaf":c.kind=="local"?"leaf_final":c.kind=="fast_local"?"leaf_local_fast":"global_leaf_"+c.kind.Replace("_global","");
                var asset=AssetDatabase.LoadAssetAtPath<NNModel>("Assets/Editor/LeafCandidateModels/"+name+".onnx");
                if(asset==null)throw new Exception("missing model "+name);
                var model=ModelLoader.Load(asset);
                using(var worker=WorkerFactory.CreateWorker(WorkerFactory.Type.CSharpBurst,model))
                using(var input=new Tensor(1,c.height,c.width,5,Floats(Path.Combine(dir,c.input))))
                {
                    worker.Execute(input);worker.PeekOutput().ToReadOnlyArray();
                    var total=Stopwatch.StartNew();var schedule=worker.StartManualSchedule(input);int step=0;bool more=true;double worst=0;
                    while(more)
                    {
                        var watch=Stopwatch.StartNew();more=schedule.MoveNext();Unity.Jobs.JobHandle.ScheduleBatchedJobs();watch.Stop();
                        string label=step<model.layers.Count?model.layers[step].type+":"+model.layers[step].name:"end";
                        records.Add(c.kind+","+step+",\""+label.Replace("\"","\"\"")+"\","+watch.Elapsed.TotalMilliseconds.ToString("R"));
                        worst=Math.Max(worst,watch.Elapsed.TotalMilliseconds);step++;
                    }
                    var output=worker.PeekOutput();double readbackWorst=0;int polls=0;
                    while(true)
                    {
                        var watch=Stopwatch.StartNew();bool ready=output.PrepareCacheForAccess(blocking:false);watch.Stop();
                        readbackWorst=Math.Max(readbackWorst,watch.Elapsed.TotalMilliseconds);polls++;
                        if(ready)break;
                        if(total.Elapsed.TotalSeconds>30)throw new Exception("inference timeout");
                        System.Threading.Thread.Sleep(1);
                    }
                    var actual=output.ToReadOnlyArray();total.Stop();var expected=Floats(Path.Combine(dir,c.expected));double error=0;
                    if(actual.Length!=expected.Length)throw new Exception("shape mismatch");
                    for(int i=0;i<actual.Length;i++){if(float.IsNaN(actual[i])||float.IsInfinity(actual[i]))throw new Exception("nonfinite");error=Math.Max(error,Math.Abs(actual[i]-expected[i]));}
                    if(error>.005)throw new Exception("schedule numerical mismatch "+error);
                    summary.Add(c.kind+": total_ms="+total.Elapsed.TotalMilliseconds.ToString("R")+"; maximum_schedule_step_ms="+worst.ToString("R")+"; maximum_readback_poll_ms="+readbackWorst.ToString("R")+"; polls="+polls+"; max_logit_error="+error.ToString("R"));
                }
            }
        }
        finally{Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=previous;}
        File.WriteAllLines(Path.Combine(dir,"Unity分步骤耗时.csv"),records);File.WriteAllLines(Path.Combine(dir,"Unity调度耗时.txt"),summary);
    }
}
