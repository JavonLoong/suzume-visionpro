using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
public static class DoorPanelRound91Check
{
    [Serializable] public class Pair{public string name;public double[] originalMs=new double[6],candidateMs=new double[6];}
    [Serializable] public class Report{public int claheCases,comparedBytes,invalidCases,concurrentCases,fullCases,hardCases;public bool cancellation,productionChanged=false,headsetTested=false;public List<Pair> timing=new List<Pair>();public Pair claheTiming=new Pair{name="canonical_clahe_only"};}
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    static string Json(DoorPanelRound91Original.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static string Json(DoorPanelRound91Refiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static double Time(Action a,int count){var w=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<count;i++)a();return w.Elapsed.TotalMilliseconds/count;}
    static byte[] Image(DoorPanelRuntimeCheck.FullFixture f)
    {
        if(!string.IsNullOrEmpty(f.rgba))return File.ReadAllBytes(f.rgba);var t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        try{Need(t.LoadImage(File.ReadAllBytes(f.file),false),f.name);var c=t.GetPixels32();var b=new byte[f.width*f.height*4];for(int y=0;y<f.height;y++)for(int x=0;x<f.width;x++){var p=c[(f.height-1-y)*f.width+x];int i=(y*f.width+x)*4;b[i]=p.r;b[i+1]=p.g;b[i+2]=p.b;b[i+3]=255;}return b;}finally{UnityEngine.Object.DestroyImmediate(t);}
    }
    static void Equal(byte[] a,byte[] b,string name){Need(a.Length==b.Length,name+" length");for(int i=0;i<a.Length;i++)if(a[i]!=b[i])throw new Exception(name+" byte "+i);}
    public static void Run()
    {
        var report=new Report();string root=Environment.GetEnvironmentVariable("SUZUME_ROUND91_OUTPUT"),input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");var rng=new System.Random(7191);var patch=new byte[96*216];
        var flags=BindingFlags.Static|BindingFlags.NonPublic;var oldClahe=(Func<byte[],byte[]>)Delegate.CreateDelegate(typeof(Func<byte[],byte[]>),typeof(DoorPanelRound91OriginalImage).GetMethod("Clahe",flags));var newClahe=(Func<byte[],byte[]>)Delegate.CreateDelegate(typeof(Func<byte[],byte[]>),typeof(DoorPanelRound91Image).GetMethod("Clahe",flags));
        for(int test=0;test<832;test++)
        {
            if(test<256)for(int i=0;i<patch.Length;i++)patch[i]=(byte)test;
            else if(test<768)rng.NextBytes(patch);
            else for(int y=0;y<216;y++)for(int x=0;x<96;x++){int parity=x/(1+(test%24))+y/(1+(test%36));patch[y*96+x]=(byte)(parity%2==0?255:0);}
            var copy=(byte[])patch.Clone();Equal(oldClahe(patch),newClahe(patch),"clahe "+test);Equal(patch,copy,"input immutable");report.claheCases++;report.comparedBytes+=patch.Length;
        }
        var pool=new byte[32][];var expected=new byte[32][];
        for(int i=0;i<32;i++){pool[i]=new byte[96*216];rng.NextBytes(pool[i]);expected[i]=oldClahe(pool[i]);}
        Parallel.For(0,32,i=>Equal(expected[i],newClahe(pool[i]),"concurrent "+i));report.concurrentCases=32;
        for(int test=0;test<12;test++)
        {
            int w=test==0?0:64,h=test==1?-1:64;byte[] rgba=test==2?null:new byte[test==3?16:64*64*4];Vector2[] q=test==4?null:test==5?new Vector2[3]:new[]{new Vector2(4,4),new Vector2(50,4),new Vector2(50,59),new Vector2(4,59)};
            if(test==6)q[1]=q[0];if(test==7)q[0].x=float.NaN;if(test==8)q[0].x=float.PositiveInfinity;if(test==9)q[0].x=-1000;if(test==10)q[2].y=-30;if(test==11)q[3]=q[1];string a=null,b=null;byte[] ba=null,bb=null;double[] ma=null,mb=null;
            try{ba=DoorPanelRound91OriginalImage.Prepare(rgba,w,h,q,out ma);}catch(Exception e){a=e.GetType().FullName;}
            try{bb=DoorPanelRound91Image.Prepare(rgba,w,h,q,out mb);}catch(Exception e){b=e.GetType().FullName;}
            Need(a==b,"invalid prepare exception "+test);if(ba!=null){Equal(ba,bb,"valid unexpected prepare");for(int k=0;k<ma.Length;k++)Need(ma[k].Equals(mb[k]),"prepare mapping");}report.invalidCases++;
        }
        var bank=File.ReadAllBytes(Path.Combine(input,"运行参考/panel_reference.bytes"));var old=new DoorPanelRound91Original(bank);var candidate=new DoorPanelRound91Refiner(bank);var full=JsonUtility.FromJson<DoorPanelRuntimeCheck.FullManifest>(File.ReadAllText(Path.Combine(input,"运行参考/全量精修回放.json")));
        foreach(var f in full.cases){var bytes=Image(f);Need(Json(old.Refine(bytes,f.width,f.height,f.quad))==Json(candidate.Refine(bytes,f.width,f.height,f.quad)),"full parity "+f.name);report.fullCases++;}
        var hard=JsonUtility.FromJson<DoorPanelRuntimeCheck.Manifest>(File.ReadAllText(Path.Combine(input,"运行参考/fixtures.json")));var images=new List<byte[]>();
        foreach(var f in hard.fixtures){var bytes=File.ReadAllBytes(Path.Combine(hard.rgba_root,f.rgba));images.Add(bytes);Need(Json(old.Refine(bytes,f.width,f.height,f.quad))==Json(candidate.Refine(bytes,f.width,f.height,f.quad)),"hard parity "+f.name);report.hardCases++;report.timing.Add(new Pair{name=f.name});}
        bool ca=false,cb=false;try{old.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){ca=true;}try{candidate.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){cb=true;}Need(ca&&cb,"cancellation");report.cancellation=true;
        for(int round=0;round<6;round++)
        {
            if(round%2==0){report.claheTiming.originalMs[round]=Time(()=>oldClahe(pool[0]),200);report.claheTiming.candidateMs[round]=Time(()=>newClahe(pool[0]),200);}else{report.claheTiming.candidateMs[round]=Time(()=>newClahe(pool[0]),200);report.claheTiming.originalMs[round]=Time(()=>oldClahe(pool[0]),200);}
            for(int j=0;j<hard.fixtures.Length;j++)
            {
                int i=round%2==0?j:hard.fixtures.Length-1-j;var f=hard.fixtures[i];var p=report.timing[i];
                if(round%2==0){p.originalMs[round]=Time(()=>old.Refine(images[i],f.width,f.height,f.quad),3);p.candidateMs[round]=Time(()=>candidate.Refine(images[i],f.width,f.height,f.quad),3);}else{p.candidateMs[round]=Time(()=>candidate.Refine(images[i],f.width,f.height,f.quad),3);p.originalMs[round]=Time(()=>old.Refine(images[i],f.width,f.height,f.quad),3);}
            }
        }
        File.WriteAllText(Path.Combine(root,"亮度坐标一致性与交替计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Round91] PASS full="+report.fullCases+" bytes="+report.comparedBytes);
    }
}
