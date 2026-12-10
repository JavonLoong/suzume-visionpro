using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Unity.Barracuda;
using UnityEditor;

public static class DoorLeafRuntimeParityCheck
{
    [Serializable] public class Crop {public float x,y,width,height;public Rect Value=>new Rect(x,y,width,height);}
    [Serializable] public class Case
    {public string name,rgba,globalInput,globalLogits,localInput,localLogits,split;public int width,height;public Crop crop;public DoorLeafCandidateMath.Decoded globalExpected,localExpected;}
    [Serializable] public class Manifest {public Case[] cases;}
    [Serializable] public class Check
    {public string name,split,stage;public float inputMax,inputMean,cornerDifference,iouDifference,logitMax,probabilityMax;public bool geometryAgreement;public double milliseconds;public DoorLeafCandidateMath.Decoded decoded;}
    [Serializable] public class Report {public List<Check> results=new List<Check>();public bool headsetMeasured=false,independentAccuracyTest=false;}
    static float[] Floats(string path){byte[] b=File.ReadAllBytes(path);var f=new float[b.Length/4];Buffer.BlockCopy(b,0,f,0,b.Length);return f;}
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_LEAF_RUNTIME_OUTPUT");if(string.IsNullOrEmpty(root))throw new Exception("output required");
        var manifest=JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(root,"manifest.json")));if(manifest?.cases==null||manifest.cases.Length==0)throw new Exception("no cases");
        var report=new Report();var memory=new DoorLeafCandidateMath.Workspace();bool old=Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously;
        Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=true;
        try
        {
            var backend=Environment.GetEnvironmentVariable("SUZUME_LEAF_BACKEND")=="reference"?WorkerFactory.Type.CSharpRef:WorkerFactory.Type.CSharpBurst;
            using(var gw=WorkerFactory.CreateWorker(backend,ModelLoader.Load(Resources.Load<NNModel>("DoorLeaf/global"))))
            using(var lw=WorkerFactory.CreateWorker(backend,ModelLoader.Load(Resources.Load<NNModel>("DoorLeaf/local"))))
            foreach(var c in manifest.cases)
            {
                byte[] rgba=File.ReadAllBytes(Path.Combine(root,c.rgba));
                foreach(bool local in new[]{false,true})
                {
                    int w=local?320:384,h=local?320:216;var input=new float[w*h*5];DoorLeafCandidateMath.Mapping map=default;
                    if(local)DoorLeafInput.Local(rgba,c.width,c.height,c.crop.Value,input);else map=DoorLeafInput.Global(rgba,c.width,c.height,input);
                    var expectedInput=Floats(Path.Combine(root,local?c.localInput:c.globalInput));var expectedLogits=Floats(Path.Combine(root,local?c.localLogits:c.globalLogits));
                    var expected=local?c.localExpected:c.globalExpected;var check=new Check{name=c.name,split=c.split,stage=local?"local":"global"};
                    double mean=0;for(int i=0;i<input.Length;i++){float error=Math.Abs(input[i]-expectedInput[i]);check.inputMax=Math.Max(check.inputMax,error);mean+=error;}check.inputMean=(float)(mean/input.Length);
                    var watch=System.Diagnostics.Stopwatch.StartNew();var decoded=DoorLeafCandidateMath.Decode(expectedLogits,w,h,memory,local?(DoorLeafCandidateMath.Mapping?)null:map);watch.Stop();check.milliseconds=watch.Elapsed.TotalMilliseconds;
                    check.decoded=decoded;check.geometryAgreement=decoded.jointValid==expected.jointValid;check.iouDifference=Math.Abs(decoded.iou-expected.iou);
                    for(int k=0;k<4;k++)check.cornerDifference=Math.Max(check.cornerDifference,Vector2.Distance(decoded.corners[k],expected.corners[k]));
                    // Isolate model parity from preprocessing and mask padding differences.
                    using(var tensor=new Tensor(1,h,w,5,expectedInput))
                    {
                        var worker=local?lw:gw;worker.Execute(tensor);var actual=worker.PeekOutput().ToReadOnlyArray();
                        for(int y=0;y<h;y++)for(int x=0;x<w;x++)for(int k=0;k<5;k++)
                        {
                            if(!local&&(x<map.left||x>=map.left+map.width||y<map.top||y>=map.top+map.height))continue;
                            int i=(y*w+x)*5+k;float e=Math.Abs(actual[i]-expectedLogits[i]);check.logitMax=Math.Max(check.logitMax,e);check.probabilityMax=Math.Max(check.probabilityMax,(float)Math.Abs(1/(1+Math.Exp(-actual[i]))-1/(1+Math.Exp(-expectedLogits[i]))));
                        }
                    }
                    report.results.Add(check);Debug.Log("[LeafRuntimeParity] "+c.name+" "+check.stage+" inputMax="+check.inputMax+" corner="+check.cornerDifference+" logit="+check.logitMax);
                }
            }
        }
        finally{Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=old;File.WriteAllText(Path.Combine(root,"Unity输入与解码核对.json"),JsonUtility.ToJson(report,true));}
        Debug.Log("[LeafRuntimeParity] COMPLETE "+report.results.Count);
    }
}
