using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

public static class DoorPanelWarpRound35ProductionCheck
{
    [Serializable] public class Pair {public string name;public double[] originalMs,candidateMs;}
    [Serializable] public class Report
    {
        public int fullCases,hardCases,stressWarps,comparedPixels;public bool cancellation,headsetTested=false,productionChanged=false;
        public List<Pair> timing=new List<Pair>();public double[] originalWarpMs=new double[6],candidateWarpMs=new double[6];
    }
    static void Need(bool condition,string message){if(!condition)throw new Exception(message);}
    static double Time(Action action,int repeats){var sw=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<repeats;i++)action();return sw.Elapsed.TotalMilliseconds/repeats;}
    static string Normalized(DoorPanelWarpRound35OriginalRefiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static string Normalized(DoorPanelRefiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static byte[] ReadImage(DoorPanelRuntimeCheck.FullFixture f)
    {
        if(!string.IsNullOrEmpty(f.rgba))return File.ReadAllBytes(f.rgba);
        var texture=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        try
        {
            Need(texture.LoadImage(File.ReadAllBytes(f.file),false)&&texture.width==f.width&&texture.height==f.height,"image "+f.name);
            var colors=texture.GetPixels32();var rgba=new byte[f.width*f.height*4];
            for(int y=0;y<f.height;y++)for(int x=0;x<f.width;x++){var c=colors[(f.height-1-y)*f.width+x];int at=(y*f.width+x)*4;rgba[at]=c.r;rgba[at+1]=c.g;rgba[at+2]=c.b;rgba[at+3]=255;}
            return rgba;
        }
        finally{UnityEngine.Object.DestroyImmediate(texture);}
    }
    public static void Regression(){Run();DoorBoundaryRound30Check.Regression();DoorBoundaryRound30Check.VisualOnly();}
    public static void Run()
    {
        string input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT"),output=Environment.GetEnvironmentVariable("SUZUME_ROUND35_OUTPUT");Need(!string.IsNullOrEmpty(input)&&!string.IsNullOrEmpty(output),"paths required");Directory.CreateDirectory(output);
        var bank=File.ReadAllBytes(Path.Combine(input,"运行参考/panel_reference.bytes"));var a=new DoorPanelWarpRound35OriginalRefiner(bank);var b=new DoorPanelRefiner(bank);var report=new Report();
        var va=new float[DoorPanelWarpRound35OriginalRefiner.Samples];var vb=new float[DoorPanelWarpRound35OriginalRefiner.Samples];var rng=new System.Random(3507);var patch=new byte[96*216];rng.NextBytes(patch);
        for(int trial=0;trial<2048;trial++)
        {
            float F(float n)=>(float)(rng.NextDouble()*2-1)*n;
            var m=new float[]{1+F(.4f),F(.2f),F(140),F(.2f),1+F(.4f),F(250),F(trial%4==0?.02f:.001f),F(trial%4==0?.02f:.001f),1};
            if(trial==0)m=new float[]{1,0,0,0,1,0,0,0,1};
            if(trial==1)m=new float[]{1,0,.015625f,0,1,-.015625f,0,0,1};
            if(trial==2)m=new float[]{1,0,-96,0,1,216,0,0,1};
            if(trial==3)m=new float[]{1,0,0,0,1,0,0,0,0};
            DoorPanelWarpRound35OriginalImage.WarpMask(patch,m,va);DoorPanelImage.WarpMask(patch,m,vb);
            for(int i=0;i<va.Length;i++)Need(va[i]==vb[i],"warp pixels "+trial+"/"+i);
            report.stressWarps++;report.comparedPixels+=va.Length;
        }
        var manifest=JsonUtility.FromJson<DoorPanelRuntimeCheck.FullManifest>(File.ReadAllText(Path.Combine(input,"运行参考/全量精修回放.json")));
        foreach(var f in manifest.cases){var rgba=ReadImage(f);Need(Normalized(a.Refine(rgba,f.width,f.height,f.quad))==Normalized(b.Refine(rgba,f.width,f.height,f.quad)),"full parity "+f.name);report.fullCases++;}
        bool ca=false,cb=false;try{a.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){ca=true;}try{b.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){cb=true;}report.cancellation=ca&&cb;Need(report.cancellation,"cancel");
        var hard=JsonUtility.FromJson<DoorPanelRuntimeCheck.Manifest>(File.ReadAllText(Path.Combine(input,"运行参考/fixtures.json")));var frames=new List<byte[]>();
        foreach(var f in hard.fixtures)
        {
            var rgba=File.ReadAllBytes(Path.Combine(hard.rgba_root,f.rgba));frames.Add(rgba);
            Need(Normalized(a.Refine(rgba,f.width,f.height,f.quad))==Normalized(b.Refine(rgba,f.width,f.height,f.quad)),"hard parity "+f.name);report.hardCases++;report.timing.Add(new Pair{name=f.name,originalMs=new double[6],candidateMs=new double[6]});
        }
        var identity=new float[]{1,.02f,2,-.02f,1,-1,.0001f,-.0002f,1};
        for(int round=0;round<6;round++)
        {
            for(int j=0;j<hard.fixtures.Length;j++)
            {
                int i=(round&1)==0?j:hard.fixtures.Length-1-j;var f=hard.fixtures[i];var pair=report.timing[i];
                if((round&1)==0){pair.originalMs[round]=Time(()=>a.Refine(frames[i],f.width,f.height,f.quad),2);pair.candidateMs[round]=Time(()=>b.Refine(frames[i],f.width,f.height,f.quad),2);}
                else{pair.candidateMs[round]=Time(()=>b.Refine(frames[i],f.width,f.height,f.quad),2);pair.originalMs[round]=Time(()=>a.Refine(frames[i],f.width,f.height,f.quad),2);}
            }
            if((round&1)==0){report.originalWarpMs[round]=Time(()=>DoorPanelWarpRound35OriginalImage.WarpMask(patch,identity,va),300);report.candidateWarpMs[round]=Time(()=>DoorPanelImage.WarpMask(patch,identity,vb),300);}
            else{report.candidateWarpMs[round]=Time(()=>DoorPanelImage.WarpMask(patch,identity,vb),300);report.originalWarpMs[round]=Time(()=>DoorPanelWarpRound35OriginalImage.WarpMask(patch,identity,va),300);}
        }
        File.WriteAllText(Path.Combine(output,"生产规范面取样一致性与交替计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Round35] COMPLETE exact="+report.fullCases+" hard="+report.hardCases+" pixels="+report.comparedPixels);
    }
}
