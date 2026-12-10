using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
public static class DoorPanelRound45ProductionCheck
{
    [Serializable] public class Pair{public string name;public double[] originalMs=new double[6],candidateMs=new double[6];}
    [Serializable] public class Report{public int roundingCases;public int normalizationCases,comparedResiduals,fullCases,hardCases,warpCases,comparedPixels;public bool cancellation,productionChanged=false,headsetTested=false;public List<Pair> timing=new List<Pair>();}
    delegate float NormalizeDelegate(byte[] values,float[] target,float[] residual,double[] squares,float[] levels);
    static void Need(bool ok,string message){if(!ok)throw new Exception(message);}
    static string Json(DoorPanelRound45OriginalRefiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static string Json(DoorPanelRefiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static float Reference(float[] values,float[] target,float[] residual)
    {
        const int n=DoorPanelRound45OriginalRefiner.Samples;double sum=0;for(int i=0;i<n;i++)sum+=values[i];float mean=(float)(sum/n);double variance=0;for(int i=0;i<n;i++){double v=values[i]-mean;variance+=v*v;}
        float std=Math.Max(1,(float)Math.Sqrt(variance/n));double correlation=0;
        for(int i=0;i<n;i++){float normalized=(values[i]-mean)/std;residual[i]=normalized-target[i];correlation+=(double)normalized*target[i];}
        return (float)(correlation/n);
    }
    static double Time(Action f,int repeats){var sw=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<repeats;i++)f();return sw.Elapsed.TotalMilliseconds/repeats;}
    static byte[] ReadImage(DoorPanelRuntimeCheck.FullFixture f)
    {
        if(!string.IsNullOrEmpty(f.rgba))return File.ReadAllBytes(f.rgba);var texture=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        try{Need(texture.LoadImage(File.ReadAllBytes(f.file),false),f.name);var colors=texture.GetPixels32();var bytes=new byte[f.width*f.height*4];for(int y=0;y<f.height;y++)for(int x=0;x<f.width;x++){var c=colors[(f.height-1-y)*f.width+x];int i=(y*f.width+x)*4;bytes[i]=c.r;bytes[i+1]=c.g;bytes[i+2]=c.b;bytes[i+3]=255;}return bytes;}
        finally{UnityEngine.Object.DestroyImmediate(texture);}
    }
    public static void Regression(){Run();DoorBoundaryRound30Check.Regression();DoorBoundaryRound30Check.VisualOnly();}
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND45_OUTPUT"),input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");var report=new Report();
        var method=typeof(DoorPanelRefiner).GetMethod("Normalize",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);var normalize=(NormalizeDelegate)Delegate.CreateDelegate(typeof(NormalizeDelegate),method);
        var values=new float[14400];var compact=new byte[14400];var target=new float[14400];var ra=new float[14400];var rb=new float[14400];var squares=new double[256];var levels=new float[256];var random=new System.Random(3907);
        for(int test=0;test<1024;test++)
        {
            for(int i=0;i<values.Length;i++){values[i]=test<256?test:test%5==0?i%256:test%5==1?(i<5?255:0):test%5==2?127+random.Next(3):random.Next(256);target[i]=(float)(random.NextDouble()*6-3);compact[i]=(byte)values[i];}
            float a=Reference(values,target,ra),b=normalize(compact,target,rb,squares,levels);Need(a.Equals(b),"normalization cc "+test);
            for(int i=0;i<ra.Length;i++)Need(ra[i].Equals(rb[i]),"residual "+test+"/"+i);report.normalizationCases++;report.comparedResiduals+=ra.Length;
        }
        var oldRound=(Func<double,int>)Delegate.CreateDelegate(typeof(Func<double,int>),typeof(DoorPanelRound45OriginalImage).GetMethod("Round",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static));
        var newRound=(Func<double,int>)Delegate.CreateDelegate(typeof(Func<double,int>),typeof(DoorPanelImage).GetMethod("Round",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static));
        for(int i=-500000;i<=500000;i++){double v=i*.5;Need(oldRound(v)==newRound(v),"half round "+i);report.roundingCases++;}
        foreach(double v in new[]{double.NaN,double.PositiveInfinity,double.NegativeInfinity,0d,-0d,1e300,-1e300,int.MaxValue+.5,int.MinValue-.5}){Need(oldRound(v)==newRound(v),"special round "+v);report.roundingCases++;}
        var warpValues=new float[14400];var warpBytes=new byte[14400];var patch=new byte[96*216];random.NextBytes(patch);
        for(int test=0;test<2048;test++)
        {
            float F(float n)=>(float)(random.NextDouble()*2-1)*n;
            var m=new float[]{1+F(.4f),F(.2f),F(140),F(.2f),1+F(.4f),F(250),F(test%4==0?.02f:.001f),F(test%4==0?.02f:.001f),1};
            if(test==0)m=new float[]{1,0,0,0,1,0,0,0,1};if(test==1)m=new float[]{1,0,.015625f,0,1,-.015625f,0,0,1};if(test==2)m=new float[]{1,0,-96,0,1,216,0,0,1};if(test==3)m=new float[]{1,0,0,0,1,0,0,0,0};
            DoorPanelRound45OriginalImage.WarpMask(patch,m,warpValues);DoorPanelImage.WarpMask(patch,m,warpBytes);
            for(int i=0;i<warpValues.Length;i++)Need(warpValues[i]==warpBytes[i],"compact warp "+test+"/"+i);report.warpCases++;report.comparedPixels+=warpValues.Length;
        }
        var bank=File.ReadAllBytes(Path.Combine(input,"运行参考/panel_reference.bytes"));var old=new DoorPanelRound45OriginalRefiner(bank);var candidate=new DoorPanelRefiner(bank);
        var full=JsonUtility.FromJson<DoorPanelRuntimeCheck.FullManifest>(File.ReadAllText(Path.Combine(input,"运行参考/全量精修回放.json")));
        foreach(var f in full.cases){var bytes=ReadImage(f);Need(Json(old.Refine(bytes,f.width,f.height,f.quad))==Json(candidate.Refine(bytes,f.width,f.height,f.quad)),"full parity "+f.name);report.fullCases++;}
        var hard=JsonUtility.FromJson<DoorPanelRuntimeCheck.Manifest>(File.ReadAllText(Path.Combine(input,"运行参考/fixtures.json")));var images=new List<byte[]>();
        foreach(var f in hard.fixtures){var bytes=File.ReadAllBytes(Path.Combine(hard.rgba_root,f.rgba));images.Add(bytes);Need(Json(old.Refine(bytes,f.width,f.height,f.quad))==Json(candidate.Refine(bytes,f.width,f.height,f.quad)),"hard parity "+f.name);report.hardCases++;report.timing.Add(new Pair{name=f.name});}
        bool ca=false,cb=false;try{old.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){ca=true;}try{candidate.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){cb=true;}report.cancellation=ca&&cb;Need(report.cancellation,"cancellation");
        for(int round=0;round<6;round++)for(int j=0;j<hard.fixtures.Length;j++)
        {
            int i=round%2==0?j:hard.fixtures.Length-1-j;var f=hard.fixtures[i];var pair=report.timing[i];
            if(round%2==0){pair.originalMs[round]=Time(()=>old.Refine(images[i],f.width,f.height,f.quad),3);pair.candidateMs[round]=Time(()=>candidate.Refine(images[i],f.width,f.height,f.quad),3);}
            else{pair.candidateMs[round]=Time(()=>candidate.Refine(images[i],f.width,f.height,f.quad),3);pair.originalMs[round]=Time(()=>old.Refine(images[i],f.width,f.height,f.quad),3);}
        }
        File.WriteAllText(Path.Combine(root,"生产舍入一致性与交替计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Round45] PASS full="+report.fullCases+" values="+report.comparedResiduals);
    }
}
