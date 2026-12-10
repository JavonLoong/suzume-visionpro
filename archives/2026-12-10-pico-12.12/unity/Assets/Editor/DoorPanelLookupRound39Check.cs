using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
public static class DoorPanelLookupRound39Check
{
    [Serializable] public class Pair{public string name;public double[] originalMs=new double[6],candidateMs=new double[6];}
    [Serializable] public class Report{public int normalizationCases,comparedResiduals,fullCases,hardCases;public bool cancellation,productionChanged=false,headsetTested=false;public List<Pair> timing=new List<Pair>();}
    delegate float NormalizeDelegate(float[] values,float[] target,float[] residual,double[] squares,float[] levels);
    static void Need(bool ok,string message){if(!ok)throw new Exception(message);}
    static string Json(DoorPanelRefiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static string Json(DoorPanelLookupRound39Refiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static float Reference(float[] values,float[] target,float[] residual)
    {
        const int n=DoorPanelRefiner.Samples;double sum=0;for(int i=0;i<n;i++)sum+=values[i];float mean=(float)(sum/n);double variance=0;for(int i=0;i<n;i++){double v=values[i]-mean;variance+=v*v;}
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
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND39_OUTPUT"),input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");var report=new Report();
        var method=typeof(DoorPanelLookupRound39Refiner).GetMethod("Normalize",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);var normalize=(NormalizeDelegate)Delegate.CreateDelegate(typeof(NormalizeDelegate),method);
        var values=new float[14400];var target=new float[14400];var ra=new float[14400];var rb=new float[14400];var squares=new double[256];var levels=new float[256];var random=new System.Random(3907);
        for(int test=0;test<1024;test++)
        {
            for(int i=0;i<values.Length;i++){values[i]=test<256?test:test%5==0?i%256:test%5==1?(i<5?255:0):test%5==2?127+random.Next(3):random.Next(256);target[i]=(float)(random.NextDouble()*6-3);}
            float a=Reference(values,target,ra),b=normalize(values,target,rb,squares,levels);Need(a.Equals(b),"normalization cc "+test);
            for(int i=0;i<ra.Length;i++)Need(ra[i].Equals(rb[i]),"residual "+test+"/"+i);report.normalizationCases++;report.comparedResiduals+=ra.Length;
        }
        var bank=File.ReadAllBytes(Path.Combine(input,"运行参考/panel_reference.bytes"));var old=new DoorPanelRefiner(bank);var candidate=new DoorPanelLookupRound39Refiner(bank);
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
        File.WriteAllText(Path.Combine(root,"查表一致性与交替计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Lookup39] PASS full="+report.fullCases+" values="+report.comparedResiduals);
    }
}
