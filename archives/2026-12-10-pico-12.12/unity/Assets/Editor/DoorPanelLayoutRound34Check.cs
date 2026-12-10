using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Research comparison only. Production remains unchanged until exact parity and timing pass.
public static class DoorPanelLayoutRound34Check
{
    [Serializable] public class Pair {public string name;public double[] originalMs,interleavedMs;public bool exact;}
    [Serializable] public class Report
    {
        public int fullCases,hardCases,randomSolverCases,layoutChecks;public bool cancellation,headsetTested=false,productionChanged=false;
        public List<Pair> timing=new List<Pair>();public double[] originalSolveMs=new double[6],interleavedSolveMs=new double[6],originalLoadMs=new double[6],interleavedLoadMs=new double[6];
    }
    static void Need(bool condition,string message){if(!condition)throw new Exception(message);}
    static double Time(Action action,int repeats){var sw=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<repeats;i++)action();return sw.Elapsed.TotalMilliseconds/repeats;}
    static string Normalized(DoorPanelRefiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static string Normalized(DoorPanelInterleavedRound34Refiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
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
    public static void Run()
    {
        string input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT"),output=Environment.GetEnvironmentVariable("SUZUME_ROUND34_OUTPUT");
        Need(!string.IsNullOrEmpty(input)&&!string.IsNullOrEmpty(output),"paths required");Directory.CreateDirectory(output);
        var bank=File.ReadAllBytes(Path.Combine(input,"运行参考/panel_reference.bytes"));var a=new DoorPanelRefiner(bank);var b=new DoorPanelInterleavedRound34Refiner(bank);var report=new Report();
        var solveA=(Action<float[],float[],float[]>)Delegate.CreateDelegate(typeof(Action<float[],float[],float[]>),typeof(DoorPanelRefiner).GetMethod("SolveStep",BindingFlags.Static|BindingFlags.NonPublic));
        var solveB=(Action<float[],float[],float[]>)Delegate.CreateDelegate(typeof(Action<float[],float[],float[]>),typeof(DoorPanelInterleavedRound34Refiner).GetMethod("SolveStep",BindingFlags.Static|BindingFlags.NonPublic));
        var residual=new float[DoorPanelRefiner.Samples];var da=new float[8];var db=new float[8];var rng=new System.Random(3407);
        Need(a.templates.Length==b.templates.Length,"template count");
        for(int slot=0;slot<a.templates.Length;slot++)
        {
            for(int i=0;i<residual.Length;i++)for(int j=0;j<8;j++){Need(a.templates[slot].solve[j*residual.Length+i]==b.templates[slot].solve[i*8+j],"coefficient layout");report.layoutChecks++;}
            for(int trial=0;trial<64;trial++)
            {
                for(int i=0;i<residual.Length;i++)residual[i]=(float)(rng.NextDouble()*8-4);
                solveA(a.templates[slot].solve,residual,da);solveB(b.templates[slot].solve,residual,db);
                for(int j=0;j<8;j++)Need(BitConverter.ToInt32(BitConverter.GetBytes(da[j]),0)==BitConverter.ToInt32(BitConverter.GetBytes(db[j]),0),"solver bits "+slot+"/"+trial+"/"+j);
                report.randomSolverCases++;
            }
        }
        var manifest=JsonUtility.FromJson<DoorPanelRuntimeCheck.FullManifest>(File.ReadAllText(Path.Combine(input,"运行参考/全量精修回放.json")));
        foreach(var f in manifest.cases)
        {
            var rgba=ReadImage(f);Need(Normalized(a.Refine(rgba,f.width,f.height,f.quad))==Normalized(b.Refine(rgba,f.width,f.height,f.quad)),"full parity "+f.name);report.fullCases++;
        }
        bool cancelledA=false,cancelledB=false;
        try{a.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){cancelledA=true;}
        try{b.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){cancelledB=true;}
        report.cancellation=cancelledA&&cancelledB;Need(report.cancellation,"cancellation");
        var hard=JsonUtility.FromJson<DoorPanelRuntimeCheck.Manifest>(File.ReadAllText(Path.Combine(input,"运行参考/fixtures.json")));
        var frames=new List<byte[]>();
        foreach(var f in hard.fixtures)
        {
            var rgba=File.ReadAllBytes(Path.Combine(hard.rgba_root,f.rgba));frames.Add(rgba);
            Need(Normalized(a.Refine(rgba,f.width,f.height,f.quad))==Normalized(b.Refine(rgba,f.width,f.height,f.quad)),"hard parity "+f.name);
            report.hardCases++;report.timing.Add(new Pair{name=f.name,exact=true,originalMs=new double[6],interleavedMs=new double[6]});
        }
        // Warm JIT and all selected paths before timing. Timing does not include image I/O.
        for(int i=0;i<6;i++){solveA(a.templates[0].solve,residual,da);solveB(b.templates[0].solve,residual,db);}
        for(int round=0;round<6;round++)
        {
            for(int j=0;j<hard.fixtures.Length;j++)
            {
                int i=(round&1)==0?j:hard.fixtures.Length-1-j;var f=hard.fixtures[i];var pair=report.timing[i];
                if((round&1)==0){pair.originalMs[round]=Time(()=>a.Refine(frames[i],f.width,f.height,f.quad),2);pair.interleavedMs[round]=Time(()=>b.Refine(frames[i],f.width,f.height,f.quad),2);}
                else{pair.interleavedMs[round]=Time(()=>b.Refine(frames[i],f.width,f.height,f.quad),2);pair.originalMs[round]=Time(()=>a.Refine(frames[i],f.width,f.height,f.quad),2);}
            }
            if((round&1)==0)
            {
                report.originalSolveMs[round]=Time(()=>solveA(a.templates[0].solve,residual,da),500);report.interleavedSolveMs[round]=Time(()=>solveB(b.templates[0].solve,residual,db),500);
                report.originalLoadMs[round]=Time(()=>new DoorPanelRefiner(bank),4);report.interleavedLoadMs[round]=Time(()=>new DoorPanelInterleavedRound34Refiner(bank),4);
            }
            else
            {
                report.interleavedSolveMs[round]=Time(()=>solveB(b.templates[0].solve,residual,db),500);report.originalSolveMs[round]=Time(()=>solveA(a.templates[0].solve,residual,da),500);
                report.interleavedLoadMs[round]=Time(()=>new DoorPanelInterleavedRound34Refiner(bank),4);report.originalLoadMs[round]=Time(()=>new DoorPanelRefiner(bank),4);
            }
        }
        File.WriteAllText(Path.Combine(output,"数据排列一致性与交替计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Round34] COMPLETE exact="+report.fullCases+" hard="+report.hardCases+" random="+report.randomSolverCases);
    }
}
