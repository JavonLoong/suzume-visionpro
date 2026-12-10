using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Unity.Barracuda;
public static class LeafCandidateInferenceCheck
{
    static WorkerFactory.Type backend=WorkerFactory.Type.CSharpBurst;
    public static void RunDesktopGpu()
    {
        if(!SystemInfo.supportsComputeShaders)throw new Exception("Compute shaders unavailable; no GPU result recorded.");
        var previous=backend;
        try{backend=WorkerFactory.Type.ComputePrecompiled;Run();}
        finally{backend=previous;}
    }
    public static void RunWithScheduleProfile(){RunSynchronousBurst();LeafInferenceScheduleCheck.Run();}
    [Serializable] public class Case{public string name,kind,input,expected,source;public int width,height;}
    [Serializable] public class Manifest{public Case[] cases;}
    static float[] ReadFloats(string file){var b=File.ReadAllBytes(file);var a=new float[b.Length/4];Buffer.BlockCopy(b,0,a,0,b.Length);return a;}
    public static void RunSynchronousBurst()
    {
        bool previous=Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously;
        try
        {
            Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=true;
            Run();
        }
        finally{Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=previous;}
    }
    public static void Run()
    {
        string dir=Environment.GetEnvironmentVariable("SUZUME_LEAF_CHECK_OUTPUT");if(string.IsNullOrEmpty(dir))throw new Exception("output directory required");
        var list=JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(dir,"输入清单.json")));
        var records=new List<string>{"case,kind,source,max_logit_error,mean_logit_error,max_probability_error,corner_peak_pixel_change,inference_ms"};
        int checkedCases=0;bool passed=true;var stopwatch=new Stopwatch();
        foreach(string kind in new[]{"global","local","lite_global","compact_global","fast_global","pico_global","fast_local"})
        {
            bool hasCases=false;foreach(var c in list.cases)if(c.kind==kind)hasCases=true;
            if(!hasCases)continue;
            string modelName=kind=="global"?"global_leaf":kind=="local"?"leaf_final":kind=="fast_local"?"leaf_local_fast":"global_leaf_"+kind.Replace("_global","");
            string path="Assets/Editor/LeafCandidateModels/"+modelName+".onnx";
            var asset=AssetDatabase.LoadAssetAtPath<NNModel>(path);if(asset==null)throw new Exception("model import failed "+path);
            using(var worker=WorkerFactory.CreateWorker(backend,ModelLoader.Load(asset)))
            {
                bool warmed=false;
                foreach(var c in list.cases)if(c.kind==kind)
                {
                    var input=ReadFloats(Path.Combine(dir,c.input));var expected=ReadFloats(Path.Combine(dir,c.expected));
                    using(var tensor=new Tensor(1,c.height,c.width,5,input))
                    {
                        if(!warmed){worker.Execute(tensor);worker.PeekOutput().ToReadOnlyArray();warmed=true;}
                        stopwatch.Restart();worker.Execute(tensor);var output=worker.PeekOutput();var actual=output.ToReadOnlyArray();stopwatch.Stop();
                        if(actual.Length!=expected.Length)throw new Exception("shape mismatch "+c.name+" "+output.shape);
                        double maximum=0,mean=0,maxProbability=0;int peakChanges=0;
                        for(int i=0;i<actual.Length;i++)
                        {
                            if(float.IsNaN(actual[i])||float.IsInfinity(actual[i]))throw new Exception("nonfinite output "+c.name);
                            double d=Math.Abs(actual[i]-expected[i]);maximum=Math.Max(maximum,d);mean+=d;
                            double p=1/(1+Math.Exp(-actual[i])),q=1/(1+Math.Exp(-expected[i]));maxProbability=Math.Max(maxProbability,Math.Abs(p-q));
                        }
                        for(int ch=0;ch<4;ch++)
                        {
                            int pa=ch,pe=ch;for(int i=ch;i<actual.Length;i+=5){if(actual[i]>actual[pa])pa=i;if(expected[i]>expected[pe])pe=i;}
                            if(pa!=pe)peakChanges++;
                        }
                        mean/=actual.Length;passed&=maximum<.005&&maxProbability<.001&&peakChanges==0;
                        records.Add(c.name+","+kind+","+c.source+","+maximum.ToString("R")+","+mean.ToString("R")+","+maxProbability.ToString("R")+","+peakChanges+","+stopwatch.Elapsed.TotalMilliseconds.ToString("R"));
                        checkedCases++;UnityEngine.Debug.Log("[LeafCandidateInferenceCheck] "+c.name+" max_error="+maximum+" ms="+stopwatch.Elapsed.TotalMilliseconds);
                    }
                }
            }
        }
        File.WriteAllLines(Path.Combine(dir,"Unity模型输出核对.csv"),records);
        File.WriteAllText(Path.Combine(dir,"Unity模型迁移结论.txt"),"numerical_parity_pass="+passed.ToString().ToLowerInvariant()+"\ncases="+checkedCases+"\nbackend="+backend+"\ngraphics_api="+SystemInfo.graphicsDeviceType+"\ngraphics_device="+SystemInfo.graphicsDeviceName+"\nburst_enabled="+Unity.Burst.BurstCompiler.IsEnabled+"\nburst_compile_synchronously="+Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously+"\nmodels_in_editor_only=true\nruntime_activated=false\nphysical_accuracy_verified=false\npico_performance_verified=false\n");
        if(!passed)throw new Exception("Candidate neural inference differs from training reference; do not activate.");
        UnityEngine.Debug.Log("[LeafCandidateInferenceCheck] PASS "+checkedCases+" real-image/negative inputs, numerical comparison only.");
    }
}
