using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
public static class DoorPanelRound86Check
{
    [Serializable] public class Pair{public string name;public double[] originalMs=new double[6],candidateMs=new double[6];}
    [Serializable] public class Report{public int warpCases,comparedValues,invalidCases,aliasCases,fullCases,hardCases;public bool initialIdentity,cancellation,productionChanged=false,headsetTested=false;public List<Pair> timing=new List<Pair>();}
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    static string Json(DoorPanelRound86Original.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static string Json(DoorPanelRound86Refiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static float[] Identity()=>new float[]{1,0,0,0,1,0,0,0,1};
    static double Time(Action a,int count){var w=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<count;i++)a();return w.Elapsed.TotalMilliseconds/count;}
    static byte[] Image(DoorPanelRuntimeCheck.FullFixture f)
    {
        if(!string.IsNullOrEmpty(f.rgba))return File.ReadAllBytes(f.rgba);var t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        try{Need(t.LoadImage(File.ReadAllBytes(f.file),false),f.name);var c=t.GetPixels32();var b=new byte[f.width*f.height*4];for(int y=0;y<f.height;y++)for(int x=0;x<f.width;x++){var p=c[(f.height-1-y)*f.width+x];int i=(y*f.width+x)*4;b[i]=p.r;b[i+1]=p.g;b[i+2]=p.b;b[i+3]=255;}return b;}finally{UnityEngine.Object.DestroyImmediate(t);}
    }
    public static void Run()
    {
        var report=new Report();string root=Environment.GetEnvironmentVariable("SUZUME_ROUND86_OUTPUT"),input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");var rng=new System.Random(7107);var patch=new byte[96*216];var a=new byte[14411];var b=new byte[14411];var af=new float[14411];var bf=new float[14411];
        for(int test=0;test<2048;test++)
        {
            rng.NextBytes(patch);float F(float n)=>(float)(rng.NextDouble()*2-1)*n;
            var m=test%8==0?Identity():new float[]{1+F(.4f),F(.2f),F(140),F(.2f),1+F(.4f),F(250),F(.02f),F(.02f),1};
            if(test==1)m=new float[]{1,0,.015625f,0,1,-.015625f,0,0,1};if(test==2)m=new float[]{1,0,-96,0,1,216,0,0,1};if(test==3)m[8]=0;if(test==4)m[0]=float.NaN;if(test==5)m[0]=float.PositiveInfinity;if(test==6)m=new float[]{1,-0f,-0f,-0f,1,-0f,-0f,-0f,1};if(test==7)m=new float[]{1,0,.0000001f,0,1,0,0,0,1};
            for(int i=0;i<a.Length;i++){a[i]=b[i]=117;af[i]=bf[i]=-37;}
            DoorPanelRound86OriginalImage.WarpMask(patch,m,a);int sum=DoorPanelRound86Image.WarpMaskAndSum(patch,m,b);int expected=0;for(int k=0;k<14400;k++)expected+=a[k];Need(sum==expected,"fused byte sum");DoorPanelRound86OriginalImage.WarpMask(patch,m,af);DoorPanelRound86Image.WarpMask(patch,m,bf);
            for(int i=0;i<a.Length;i++){if(a[i]!=b[i]||!af[i].Equals(bf[i]))throw new Exception("warp parity "+test+"/"+i);report.comparedValues+=2;}report.warpCases++;
        }
        for(int test=0;test<10;test++)
        {
            byte[] pa=test==0?null:new byte[test==1?80:test==2?18000:96*216];byte[] pb=pa==null?null:(byte[])pa.Clone();byte[] va=test==3?null:new byte[test==4?100:test==5?14399:14400];byte[] vb=va==null?null:(byte[])va.Clone();
            float[] m=test==6?null:test==7?new float[8]:Identity();if(test==8)m[2]=.01f;if(test==9)m[6]=float.NaN;string ea=null,eb=null;
            try{DoorPanelRound86OriginalImage.WarpMask(pa,m,va);}catch(Exception e){ea=e.GetType().FullName;}try{DoorPanelRound86Image.WarpMaskAndSum(pb,m,vb);}catch(Exception e){eb=e.GetType().FullName;}
            Need(ea==eb,"invalid exception byte "+test);if(va!=null)for(int i=0;i<va.Length;i++)Need(va[i]==vb[i],"invalid partial write byte");
            float[] fa=test==3?null:new float[test==4?100:test==5?14399:14400];float[] fb=fa==null?null:(float[])fa.Clone();ea=eb=null;
            try{DoorPanelRound86OriginalImage.WarpMask(pa,m,fa);}catch(Exception e){ea=e.GetType().FullName;}try{DoorPanelRound86Image.WarpMask(pb,m,fb);}catch(Exception e){eb=e.GetType().FullName;}
            Need(ea==eb,"invalid exception float "+test);if(fa!=null)for(int i=0;i<fa.Length;i++)Need(fa[i].Equals(fb[i]),"invalid partial write float");report.invalidCases+=2;
        }
        for(int i=0;i<8;i++){rng.NextBytes(patch);var pa=(byte[])patch.Clone();var pb=(byte[])patch.Clone();DoorPanelRound86OriginalImage.WarpMask(pa,Identity(),pa);int sum=DoorPanelRound86Image.WarpMaskAndSum(pb,Identity(),pb);int expected=0;for(int k=0;k<14400;k++)expected+=pa[k];Need(sum==expected,"alias sum");for(int k=0;k<pa.Length;k++)Need(pa[k]==pb[k],"alias parity");report.aliasCases++;}
        var flags=BindingFlags.Static|BindingFlags.NonPublic;var mul=typeof(DoorPanelRound86Original).GetMethod("Multiply",flags);var norm=(float[])typeof(DoorPanelRound86Original).GetField("Norm",flags).GetValue(null);var denorm=(float[])typeof(DoorPanelRound86Original).GetField("Denorm",flags).GetValue(null);var first=(float[])mul.Invoke(null,new object[]{mul.Invoke(null,new object[]{denorm,Identity()}),norm});var identity=Identity();report.initialIdentity=true;for(int k=0;k<9;k++)report.initialIdentity&=first[k]==identity[k];Need(report.initialIdentity,"actual first iteration identity");
        var bank=File.ReadAllBytes(Path.Combine(input,"运行参考/panel_reference.bytes"));var old=new DoorPanelRound86Original(bank);var candidate=new DoorPanelRound86Refiner(bank);var full=JsonUtility.FromJson<DoorPanelRuntimeCheck.FullManifest>(File.ReadAllText(Path.Combine(input,"运行参考/全量精修回放.json")));
        foreach(var f in full.cases){var bytes=Image(f);Need(Json(old.Refine(bytes,f.width,f.height,f.quad))==Json(candidate.Refine(bytes,f.width,f.height,f.quad)),"full parity "+f.name);report.fullCases++;}
        var hard=JsonUtility.FromJson<DoorPanelRuntimeCheck.Manifest>(File.ReadAllText(Path.Combine(input,"运行参考/fixtures.json")));var images=new List<byte[]>();
        foreach(var f in hard.fixtures){var bytes=File.ReadAllBytes(Path.Combine(hard.rgba_root,f.rgba));images.Add(bytes);Need(Json(old.Refine(bytes,f.width,f.height,f.quad))==Json(candidate.Refine(bytes,f.width,f.height,f.quad)),"hard parity "+f.name);report.hardCases++;report.timing.Add(new Pair{name=f.name});}
        bool ca=false,cb=false;try{old.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){ca=true;}try{candidate.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){cb=true;}Need(ca&&cb,"cancellation");report.cancellation=true;
        for(int round=0;round<6;round++)for(int j=0;j<hard.fixtures.Length;j++)
        {
            int i=round%2==0?j:hard.fixtures.Length-1-j;var f=hard.fixtures[i];var p=report.timing[i];
            if(round%2==0){p.originalMs[round]=Time(()=>old.Refine(images[i],f.width,f.height,f.quad),3);p.candidateMs[round]=Time(()=>candidate.Refine(images[i],f.width,f.height,f.quad),3);}else{p.candidateMs[round]=Time(()=>candidate.Refine(images[i],f.width,f.height,f.quad),3);p.originalMs[round]=Time(()=>old.Refine(images[i],f.width,f.height,f.quad),3);}
        }
        File.WriteAllText(Path.Combine(root,"取样亮度合并一致性与交替计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Round86] PASS full="+report.fullCases+" values="+report.comparedValues);
    }
}
