using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
public static class DoorPanelRound74Check
{
    [Serializable] public class Pair{public string name;public double[] originalMs=new double[6],candidateMs=new double[6];}
    [Serializable] public class Report{public int kernelCases,comparedScalars,fullCases,hardCases;public bool cancellation,productionChanged=false,headsetTested=false;public List<Pair> timing=new List<Pair>();}
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    static string Json(DoorPanelRound74Original.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static string Json(DoorPanelRound74Refiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static float[] Identity()=>new float[]{1,0,0,0,1,0,0,0,1};
    static double Time(Action a,int count){var w=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<count;i++)a();return w.Elapsed.TotalMilliseconds/count;}
    static byte[] Image(DoorPanelRuntimeCheck.FullFixture f)
    {
        if(!string.IsNullOrEmpty(f.rgba))return File.ReadAllBytes(f.rgba);var t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        try{Need(t.LoadImage(File.ReadAllBytes(f.file),false),f.name);var c=t.GetPixels32();var b=new byte[f.width*f.height*4];for(int y=0;y<f.height;y++)for(int x=0;x<f.width;x++){var p=c[(f.height-1-y)*f.width+x];int i=(y*f.width+x)*4;b[i]=p.r;b[i+1]=p.g;b[i+2]=p.b;b[i+3]=255;}return b;}finally{UnityEngine.Object.DestroyImmediate(t);}
    }
    delegate float Normal(byte[] v,float[] t,float[] r,double[] s,float[] l);
    delegate void Step(float[] s,float[] r,float[] d);
    delegate float Fused(byte[] v,float[] t,float[] s,float[] d,double[] q,float[] l);
    public static void Run()
    {
        var report=new Report();string root=Environment.GetEnvironmentVariable("SUZUME_ROUND74_OUTPUT"),input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");var rng=new System.Random(7407);var values=new byte[14400];var target=new float[14400];var solve=new float[14400*8];var residual=new float[14400];var deltaA=new float[8];var deltaB=new float[8];var squaresA=new double[256];var squaresB=new double[256];var levelsA=new float[256];var levelsB=new float[256];
        var flags=BindingFlags.Static|BindingFlags.NonPublic;
        var normal=(Normal)Delegate.CreateDelegate(typeof(Normal),typeof(DoorPanelRound74Original).GetMethod("Normalize",flags));
        var step=(Step)Delegate.CreateDelegate(typeof(Step),typeof(DoorPanelRound74Original).GetMethod("SolveStep",flags));
        var fused=(Fused)Delegate.CreateDelegate(typeof(Fused),typeof(DoorPanelRound74Refiner).GetMethod("NormalizeAndSolve",flags));
        for(int test=0;test<512;test++)
        {
            rng.NextBytes(values);if(test<256)for(int i=0;i<values.Length;i++)values[i]=(byte)test;
            if(test>=256&&test<384)for(int i=0;i<values.Length;i++)values[i]=(byte)(128+(i%137==0?1:0));
            for(int i=0;i<target.Length;i++)target[i]=(float)(rng.NextDouble()*8-4);
            for(int i=0;i<solve.Length;i++)solve[i]=(float)(rng.NextDouble()*.002-.001);
            float corrA=normal(values,target,residual,squaresA,levelsA);step(solve,residual,deltaA);float corrB=fused(values,target,solve,deltaB,squaresB,levelsB);
            Need(corrA.Equals(corrB),"correlation parity "+test);report.comparedScalars++;
            for(int i=0;i<8;i++){Need(deltaA[i].Equals(deltaB[i]),"solver parity "+test+"/"+i);report.comparedScalars++;}
            for(int i=0;i<256;i++){Need(squaresA[i].Equals(squaresB[i])&&levelsA[i].Equals(levelsB[i]),"normalization parity "+test+"/"+i);report.comparedScalars+=2;}
            report.kernelCases++;
        }
        var bank=File.ReadAllBytes(Path.Combine(input,"运行参考/panel_reference.bytes"));var old=new DoorPanelRound74Original(bank);var candidate=new DoorPanelRound74Refiner(bank);var full=JsonUtility.FromJson<DoorPanelRuntimeCheck.FullManifest>(File.ReadAllText(Path.Combine(input,"运行参考/全量精修回放.json")));
        foreach(var f in full.cases){var bytes=Image(f);Need(Json(old.Refine(bytes,f.width,f.height,f.quad))==Json(candidate.Refine(bytes,f.width,f.height,f.quad)),"full parity "+f.name);report.fullCases++;}
        var hard=JsonUtility.FromJson<DoorPanelRuntimeCheck.Manifest>(File.ReadAllText(Path.Combine(input,"运行参考/fixtures.json")));var images=new List<byte[]>();
        foreach(var f in hard.fixtures){var bytes=File.ReadAllBytes(Path.Combine(hard.rgba_root,f.rgba));images.Add(bytes);Need(Json(old.Refine(bytes,f.width,f.height,f.quad))==Json(candidate.Refine(bytes,f.width,f.height,f.quad)),"hard parity "+f.name);report.hardCases++;report.timing.Add(new Pair{name=f.name});}
        bool ca=false,cb=false;try{old.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){ca=true;}try{candidate.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){cb=true;}Need(ca&&cb,"cancellation");report.cancellation=true;
        for(int round=0;round<6;round++)for(int j=0;j<hard.fixtures.Length;j++)
        {
            int i=round%2==0?j:hard.fixtures.Length-1-j;var f=hard.fixtures[i];var p=report.timing[i];
            if(round%2==0){p.originalMs[round]=Time(()=>old.Refine(images[i],f.width,f.height,f.quad),3);p.candidateMs[round]=Time(()=>candidate.Refine(images[i],f.width,f.height,f.quad),3);}else{p.candidateMs[round]=Time(()=>candidate.Refine(images[i],f.width,f.height,f.quad),3);p.originalMs[round]=Time(()=>old.Refine(images[i],f.width,f.height,f.quad),3);}
        }
        File.WriteAllText(Path.Combine(root,"残差合并一致性与交替计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Round74] PASS full="+report.fullCases+" values="+report.comparedScalars);
    }
}
