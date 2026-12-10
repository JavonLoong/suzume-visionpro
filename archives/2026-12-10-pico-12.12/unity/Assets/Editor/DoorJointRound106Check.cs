using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEditor;
using Unity.Barracuda;
using Unity.Jobs.LowLevel.Unsafe;
public static class DoorJointRound106Check
{
    [Serializable] public class Case {public string name,whole,local,expected;}
    [Serializable] public class Manifest {public string model_asset;public Case[] cases;}
    [Serializable] public class Row {public string name,outputShape;public double maxError,meanMs,minMs,maxMs;public double[] samples;}
    [Serializable] public class Report {public bool passed,productionChanged=false,headsetTested=false,includesInputPreparation=false;public int jobWorkers;public string error,scope="Desktop joint model only, completed CPU inference; not full recognition or headset FPS";public List<Row> rows=new List<Row>();}
    static float[] Floats(string root,string name,int count)
    {if(Path.GetFileName(name)!=name)throw new Exception("invalid input name");var bytes=File.ReadAllBytes(Path.Combine(root,name));if(bytes.Length!=count*4)throw new Exception("input size "+name);var data=new float[count];Buffer.BlockCopy(bytes,0,data,0,bytes.Length);return data;}
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND106_OUTPUT");string suffix=Environment.GetEnvironmentVariable("SUZUME_ROUND106_VARIANT")=="explicit"?"_explicit":"";var report=new Report{jobWorkers=JobsUtility.JobWorkerCount};
        try
        {
            var manifest=JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(root,"manifest"+suffix+".json")));if(report.jobWorkers!=2)throw new Exception("expected two job workers");
            var asset=AssetDatabase.LoadAssetAtPath<NNModel>(manifest.model_asset);if(asset==null)throw new Exception("candidate ONNX import failed");
            var model=ModelLoader.Load(asset);if(model.inputs.Count!=2)throw new Exception("two model inputs required");
            using(var worker=WorkerFactory.CreateWorker(WorkerFactory.Type.CSharpBurst,model))
            foreach(var c in manifest.cases)
            using(var whole=new Tensor(2,256,128,3,Floats(root,c.whole,2*256*128*3)))
            using(var local=new Tensor(8,64,64,3,Floats(root,c.local,8*64*64*3)))
            {
                var inputs=new Dictionary<string,Tensor>{{"whole_bgr",whole},{"corner_bgr",local}};var expected=Floats(root,c.expected,18);var row=new Row{name=c.name,samples=new double[30]};report.rows.Add(row);
                for(int pass=-4;pass<30;pass++)
                {
                    var watch=Stopwatch.StartNew();worker.Execute(inputs);var output=worker.PeekOutput();var actual=output.ToReadOnlyArray();watch.Stop();
                    if(pass==-4){var bytes=new byte[actual.Length*4];Buffer.BlockCopy(actual,0,bytes,0,bytes.Length);File.WriteAllBytes(Path.Combine(root,c.name+"_unity"+suffix+".f32"),bytes);}
                    if(actual.Length!=18)throw new Exception("output count "+actual.Length+" shape "+output.shape);row.outputShape=output.shape.ToString();
                    for(int i=0;i<actual.Length;i++){if(float.IsNaN(actual[i])||float.IsInfinity(actual[i]))throw new Exception("nonfinite output");row.maxError=Math.Max(row.maxError,Math.Abs(actual[i]-expected[i]));}
                    if(row.maxError>=.001)throw new Exception("model parity failed "+c.name+" error "+row.maxError);
                    if(pass>=0){double ms=watch.Elapsed.TotalMilliseconds;row.samples[pass]=ms;row.meanMs+=ms/30;row.minMs=pass==0?ms:Math.Min(row.minMs,ms);row.maxMs=Math.Max(row.maxMs,ms);}
                }
                UnityEngine.Debug.Log("[Round106] "+JsonUtility.ToJson(row));
            }
            report.passed=report.rows.Count==5;
        }
        catch(Exception e){report.error=e.ToString();UnityEngine.Debug.LogError("[Round106] "+e);}
        finally{File.WriteAllText(Path.Combine(root,"联合模型运行结果"+suffix+".json"),JsonUtility.ToJson(report,true));}
        if(!report.passed)throw new Exception("Round106 failed: "+report.error);UnityEngine.Debug.Log("[Round106] COMPLETE");
    }
}
