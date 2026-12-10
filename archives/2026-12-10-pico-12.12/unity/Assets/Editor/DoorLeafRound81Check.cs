using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
public static class DoorLeafRound81Check
{
    [Serializable] public class Pair {public string name;public double[] originalMs=new double[6],candidateMs=new double[6];}
    [Serializable] public class Report {public int randomCases,realCases,invalidCases;public long comparedFloats;public bool productionChanged=false,headsetTested=false;public List<Pair> timing=new List<Pair>();}
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    static readonly float[] ga=new float[384*216*5],gb=new float[384*216*5],la=new float[320*320*5],lb=new float[320*320*5];
    static void Equal(float[] a,float[] b,Report report,string name)
    {for(int i=0;i<a.Length;i++)if(!a[i].Equals(b[i]))throw new Exception(name+" float "+i+" old="+a[i]+" new="+b[i]);report.comparedFloats+=a.Length;}
    static void Compare(byte[] rgba,int w,int h,Rect crop,Report report,string name)
    {
        var a=DoorLeafRound81Original.Global(rgba,w,h,ga);var b=DoorLeafRound81Input.Global(rgba,w,h,gb);Need(JsonUtility.ToJson(a)==JsonUtility.ToJson(b),name+" mapping");Equal(ga,gb,report,name+" global");
        DoorLeafRound81Original.Local(rgba,w,h,crop,la);DoorLeafRound81Input.Local(rgba,w,h,crop,lb);Equal(la,lb,report,name+" local");
    }
    static byte[] Image(DoorPanelRuntimeCheck.FullFixture f)
    {
        if(!string.IsNullOrEmpty(f.rgba))return File.ReadAllBytes(f.rgba);var t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        try{Need(t.LoadImage(File.ReadAllBytes(f.file),false),f.name);var c=t.GetPixels32();var b=new byte[f.width*f.height*4];for(int y=0;y<f.height;y++)for(int x=0;x<f.width;x++){var p=c[(f.height-1-y)*f.width+x];int i=(y*f.width+x)*4;b[i]=p.r;b[i+1]=p.g;b[i+2]=p.b;b[i+3]=255;}return b;}finally{UnityEngine.Object.DestroyImmediate(t);}
    }
    static double Time(Action action){var w=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<8;i++)action();return w.Elapsed.TotalMilliseconds/8;}
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND81_OUTPUT"),input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");var report=new Report();var rng=new System.Random(8107);
        for(int test=0;test<256;test++)
        {
            int w=test<2?1:rng.Next(2,801),h=test==0||test==2?1:rng.Next(2,801);var rgba=new byte[w*h*4];rng.NextBytes(rgba);
            float F(float scale)=>(float)(rng.NextDouble()*2-1)*scale;
            var crop=new Rect(F(w),F(h),.015625f+(float)rng.NextDouble()*w*3,.015625f+(float)rng.NextDouble()*h*3);
            if(test%8==0)crop=new Rect(0,0,w,h);if(test%8==1)crop=new Rect(-1.015625f,-.984375f,w+2,h+2);
            if(test==3)crop=new Rect(1e20f,1e20f,1e20f,1e20f);if(test==4)crop=new Rect(0,0,1e-20f,1e-20f);
            Compare(rgba,w,h,crop,report,"random "+test);report.randomCases++;
        }
        var full=JsonUtility.FromJson<DoorPanelRuntimeCheck.FullManifest>(File.ReadAllText(Path.Combine(input,"运行参考/全量精修回放.json")));
        foreach(var f in full.cases)
        {
            var rgba=Image(f);float minx=float.PositiveInfinity,miny=float.PositiveInfinity,maxx=float.NegativeInfinity,maxy=float.NegativeInfinity;
            foreach(var q in f.quad){minx=Math.Min(minx,q.x);miny=Math.Min(miny,q.y);maxx=Math.Max(maxx,q.x);maxy=Math.Max(maxy,q.y);}
            Compare(rgba,f.width,f.height,new Rect(minx-20,miny-20,maxx-minx+40,maxy-miny+40),report,"real "+f.name);report.realCases++;
        }
        for(int test=0;test<14;test++)
        {
            int w=test==0?0:test==1?-1:4,h=test==2?0:4;byte[] pixels=test==3?null:new byte[test==4?63:64];var crop=new Rect(0,0,4,4);
            if(test==8)crop.width=0;if(test==9)crop.height=-1;if(test==10)crop.x=float.NaN;if(test==11)crop.y=float.PositiveInfinity;if(test==12)crop.width=float.MaxValue;if(test==13)crop=new Rect(float.MaxValue,float.MaxValue,1,1);
            for(int mode=0;mode<2;mode++)
            {
                int count=mode==0?ga.Length:la.Length;float[] a=test==5?null:new float[test==6?count-1:test==7?count+1:count],b=a==null?null:(float[])a.Clone();string ea=null,eb=null;
                try{if(mode==0)DoorLeafRound81Original.Global(pixels,w,h,a);else DoorLeafRound81Original.Local(pixels,w,h,crop,a);}catch(Exception e){ea=e.GetType().FullName;}
                try{if(mode==0)DoorLeafRound81Input.Global(pixels,w,h,b);else DoorLeafRound81Input.Local(pixels,w,h,crop,b);}catch(Exception e){eb=e.GetType().FullName;}
                Need(ea==eb,"invalid exception "+test+"/"+mode);if(a!=null)Equal(a,b,report,"invalid partial "+test+"/"+mode);report.invalidCases++;
            }
        }
        var sizes=new[]{new Vector2Int(640,480),new Vector2Int(1280,720),new Vector2Int(2048,1536),new Vector2Int(720,1280),new Vector2Int(1,1)};var buffers=new List<byte[]>();
        foreach(var size in sizes){var data=new byte[size.x*size.y*4];rng.NextBytes(data);buffers.Add(data);report.timing.Add(new Pair{name=size.x+"x"+size.y+"_GlobalPlusLocal"});}
        for(int round=0;round<6;round++)for(int j=0;j<sizes.Length;j++)
        {
            int k=round%2==0?j:sizes.Length-1-j,w=sizes[k].x,h=sizes[k].y;var data=buffers[k];var crop=new Rect(w*.15f,h*.1f,w*.7f,h*.8f);var p=report.timing[k];
            Action old=()=>{DoorLeafRound81Original.Global(data,w,h,ga);DoorLeafRound81Original.Local(data,w,h,crop,la);};Action candidate=()=>{DoorLeafRound81Input.Global(data,w,h,gb);DoorLeafRound81Input.Local(data,w,h,crop,lb);};
            if(round%2==0){p.originalMs[round]=Time(old);p.candidateMs[round]=Time(candidate);}else{p.candidateMs[round]=Time(candidate);p.originalMs[round]=Time(old);}
            Equal(ga,gb,report,"timing global");Equal(la,lb,report,"timing local");
        }
        File.WriteAllText(Path.Combine(root,"三通道取样一致性与计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Round81] PASS random="+report.randomCases+" real="+report.realCases+" floats="+report.comparedFloats);
    }
}
