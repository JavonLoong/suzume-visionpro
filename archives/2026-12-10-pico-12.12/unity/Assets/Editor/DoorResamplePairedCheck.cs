using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Unity.Barracuda;

// Test-only baseline: the previous inherited ReferenceCPUOps resample with the
// SAME allocator, model and Burst implementation for every other operation.
public static class DoorResamplePairedCheck
{
    sealed class LegacyResampleOps:BurstCPUOps
    {
        readonly ReferenceCPUOps reference;
        public LegacyResampleOps(ITensorAllocator allocator):base(allocator){reference=new ReferenceCPUOps(allocator);}
        public override Tensor Resample2D(Tensor x,int[] size,bool bilinear)=>reference.Resample2D(x,size,bilinear);
    }
    struct Measurement{public float[] output;public double total,maxStep;}
    static float[] Floats(string path){var b=File.ReadAllBytes(path);var a=new float[b.Length/4];Buffer.BlockCopy(b,0,a,0,b.Length);return a;}
    static IWorker Create(Model model,bool old)
    {
        var worker=WorkerFactory.CreateWorker(WorkerFactory.Type.CSharpBurst,model);
        if(old)
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var vars=(IVars)typeof(GenericWorker).GetField("m_Vars",flags).GetValue(worker);
            var ops=new StatsOps(new LegacyResampleOps(vars.GetAllocator()));
            typeof(GenericWorker).GetField("m_Ops",flags).SetValue(worker,ops);
            typeof(GenericWorker).GetField("m_ModelCompiler",flags).SetValue(worker,ops);
        }
        return worker;
    }
    static Measurement Measure(IWorker worker,Tensor input)
    {
        var result=new Measurement();var total=Stopwatch.StartNew();var schedule=worker.StartManualSchedule(input);bool more=true;
        while(more){var sw=Stopwatch.StartNew();more=schedule.MoveNext();Unity.Jobs.JobHandle.ScheduleBatchedJobs();sw.Stop();result.maxStep=Math.Max(result.maxStep,sw.Elapsed.TotalMilliseconds);}
        var output=worker.PeekOutput();while(!output.PrepareCacheForAccess(blocking:false))
        {if(total.Elapsed.TotalSeconds>30)throw new Exception("timeout");System.Threading.Thread.Sleep(1);}
        result.output=(float[])output.ToReadOnlyArray().Clone();total.Stop();result.total=total.Elapsed.TotalMilliseconds;return result;
    }
    public static void Run()
    {
        string dir=Environment.GetEnvironmentVariable("SUZUME_LEAF_CHECK_OUTPUT");
        var list=JsonUtility.FromJson<LeafCandidateInferenceCheck.Manifest>(File.ReadAllText(Path.Combine(dir,"输入清单.json")));
        var rows=new List<string>{"case,kind,old_ms,new_ms,old_max_schedule_ms,new_max_schedule_ms,max_output_change,corner_peak_change"};
        int count=0;double worst=0;bool previous=Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously;
        try
        {
            Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=true;
            foreach(string kind in new[]{"global","local"})
            {
                var asset=AssetDatabase.LoadAssetAtPath<NNModel>("Assets/Editor/LeafCandidateModels/"+(kind=="global"?"global_leaf":"leaf_final")+".onnx");
                using(var old=Create(ModelLoader.Load(asset),true))using(var current=Create(ModelLoader.Load(asset),false))
                {
                    bool warm=false;
                    foreach(var c in list.cases)if(c.kind==kind)
                    using(var input=new Tensor(1,c.height,c.width,5,Floats(Path.Combine(dir,c.input))))
                    {
                        if(!warm){Measure(old,input);Measure(current,input);warm=true;}
                        Measurement a,b;if(count%2==0){a=Measure(old,input);b=Measure(current,input);}else{b=Measure(current,input);a=Measure(old,input);}
                        double error=0;int peaks=0;
                        for(int i=0;i<a.output.Length;i++)error=Math.Max(error,Math.Abs(a.output[i]-b.output[i]));
                        for(int ch=0;ch<4;ch++){int x=ch,y=ch;for(int i=ch;i<a.output.Length;i+=5){if(a.output[i]>a.output[x])x=i;if(b.output[i]>b.output[y])y=i;}if(x!=y)peaks++;}
                        if(error>.005||peaks!=0)throw new Exception("paired resample changed model output "+c.name);
                        rows.Add(c.name+","+kind+","+a.total.ToString("R")+","+b.total.ToString("R")+","+a.maxStep.ToString("R")+","+b.maxStep.ToString("R")+","+error.ToString("R")+","+peaks);
                        worst=Math.Max(worst,error);count++;
                    }
                }
            }
        }
        finally{Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=previous;}
        File.WriteAllLines(Path.Combine(dir,"同进程前后对照.csv"),rows);
        File.WriteAllText(Path.Combine(dir,"同进程对照结论.txt"),"pass=true\ncases="+count+"\nmax_output_change="+worst.ToString("R")+"\nmodel_weights_changed=false\nonly_resample_implementation_differs=true\npico_fps_measured=false\n");
        AsyncDoorTrialCheck.Run();
    }
}
