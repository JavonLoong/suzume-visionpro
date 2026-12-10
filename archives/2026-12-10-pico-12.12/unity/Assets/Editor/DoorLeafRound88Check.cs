using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
public static class DoorLeafRound88Check
{
    [Serializable] public class Pair {public string name;public double[] originalMs=new double[6],candidateMs=new double[6];}
    [Serializable] public class Report {public int randomCases,realCases,invalidCases,scalarCases;public long comparedFloats;public bool productionChanged=false,headsetTested=false;public List<Pair> timing=new List<Pair>();}
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    static readonly float[] ga=new float[384*216*5],gb=new float[384*216*5],la=new float[320*320*5],lb=new float[320*320*5];
    static void Equal(float[] a,float[] b,Report report,string name)
    {for(int i=0;i<a.Length;i++)if(BitConverter.SingleToInt32Bits(a[i])!=BitConverter.SingleToInt32Bits(b[i]))throw new Exception(name+" float "+i+" old="+a[i]+" new="+b[i]);report.comparedFloats+=a.Length;}
    static void Compare(byte[] rgba,int w,int h,Rect crop,Report report,string name)
    {
        var a=DoorLeafRound88Original.Global(rgba,w,h,ga);var b=DoorLeafRound88Input.Global(rgba,w,h,gb);Need(JsonUtility.ToJson(a)==JsonUtility.ToJson(b),name+" mapping");Equal(ga,gb,report,name+" global");
        DoorLeafRound88Original.Local(rgba,w,h,crop,la);DoorLeafRound88Input.Local(rgba,w,h,crop,lb);Equal(la,lb,report,name+" local");
    }
    static byte[] Image(DoorPanelRuntimeCheck.FullFixture f)
    {
        if(!string.IsNullOrEmpty(f.rgba))return File.ReadAllBytes(f.rgba);var t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        try{Need(t.LoadImage(File.ReadAllBytes(f.file),false),f.name);var c=t.GetPixels32();var b=new byte[f.width*f.height*4];for(int y=0;y<f.height;y++)for(int x=0;x<f.width;x++){var p=c[(f.height-1-y)*f.width+x];int i=(y*f.width+x)*4;b[i]=p.r;b[i+1]=p.g;b[i+2]=p.b;b[i+3]=255;}return b;}finally{UnityEngine.Object.DestroyImmediate(t);}
    }
    static double Time(Action action){var w=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<16;i++)action();return w.Elapsed.TotalMilliseconds/16;}

    delegate void Sampler(byte[] p,int a,int b,int c,int d,double x,double y,float[] output,int at);
    static readonly Sampler oldSample=(Sampler)Delegate.CreateDelegate(typeof(Sampler),typeof(DoorLeafRound88Original).GetMethod("SampleBgr",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static));
    static readonly Sampler newSample=(Sampler)Delegate.CreateDelegate(typeof(Sampler),typeof(DoorLeafRound88Input).GetMethod("SampleBgr",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static));
    static void ScalarParity(Report r,System.Random rng)
    {
        var p=new byte[16];var a=new float[3];var b=new float[3];int[] values={0,1,254,255};
        void Check(double x,double y,int mask)
        {
            int i0=(mask&1)!=0?-1:0,i1=(mask&2)!=0?-1:4,i2=(mask&4)!=0?-1:8,i3=(mask&8)!=0?-1:12;
            oldSample(p,i0,i1,i2,i3,x,y,a,0);newSample(p,i0,i1,i2,i3,x,y,b,0);
            for(int k=0;k<3;k++)Need(BitConverter.SingleToInt32Bits(a[k])==BitConverter.SingleToInt32Bits(b[k]),"scalar exact byte "+r.scalarCases);r.scalarCases++;r.comparedFloats+=3;
        }
        for(int pattern=0;pattern<256;pattern++)
        {
            for(int k=0;k<4;k++)for(int c=0;c<3;c++)p[4*k+c]=(byte)values[((pattern>>(k*2))+c)%4];
            for(int x=0;x<=32;x++)for(int y=0;y<=32;y++)Check(x/32.0,y/32.0,0);
        }
        for(int i=0;i<100000;i++){rng.NextBytes(p);Check(rng.NextDouble(),rng.NextDouble(),i%16);}
        for(int mask=0;mask<16;mask++)foreach(double x in new[]{0,1e-300,.49999999999999994,.5,.5000000000000001,.9999999999999999,1})foreach(double y in new[]{0,1e-300,.49999999999999994,.5,.5000000000000001,.9999999999999999,1})Check(x,y,mask);
    }

    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND88_OUTPUT"),input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");var report=new Report();var rng=new System.Random(8807);
        for(int test=0;test<512;test++)
        {
            int w=test<2?1:rng.Next(2,801),h=test==0||test==2?1:rng.Next(2,801);var rgba=new byte[w*h*4];rng.NextBytes(rgba);
            float F(float scale)=>(float)(rng.NextDouble()*2-1)*scale;
            var crop=new Rect(F(w),F(h),.015625f+(float)rng.NextDouble()*w*3,.015625f+(float)rng.NextDouble()*h*3);
            if(test%8==0)crop=new Rect(0,0,w,h);if(test%8==1)crop=new Rect(-1.015625f,-.984375f,w+2,h+2);
            if(test==3)crop=new Rect(1e20f,1e20f,1e20f,1e20f);if(test==4)crop=new Rect(0,0,1e-20f,1e-20f);if(test==5)crop=new Rect(1e30f,1e30f,float.Epsilon,float.Epsilon);if(test==6)crop=new Rect(-1e30f,-1e30f,float.Epsilon,float.Epsilon);
            Compare(rgba,w,h,crop,report,"random "+test);report.randomCases++;
        }
        ScalarParity(report,rng);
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
                try{if(mode==0)DoorLeafRound88Original.Global(pixels,w,h,a);else DoorLeafRound88Original.Local(pixels,w,h,crop,a);}catch(Exception e){ea=e.GetType().FullName;}
                try{if(mode==0)DoorLeafRound88Input.Global(pixels,w,h,b);else DoorLeafRound88Input.Local(pixels,w,h,crop,b);}catch(Exception e){eb=e.GetType().FullName;}
                Need(ea==eb,"invalid exception "+test+"/"+mode);if(a!=null)Equal(a,b,report,"invalid partial "+test+"/"+mode);report.invalidCases++;
            }
        }
        var sizes=new[]{new Vector2Int(640,480),new Vector2Int(1280,720),new Vector2Int(2048,1536),new Vector2Int(720,1280),new Vector2Int(1,1)};var buffers=new List<byte[]>();
        foreach(var size in sizes){var data=new byte[size.x*size.y*4];rng.NextBytes(data);buffers.Add(data);report.timing.Add(new Pair{name=size.x+"x"+size.y+"_GlobalPlusLocal"});}
        foreach(var size in sizes){var data=new byte[size.x*size.y*4];var crop=new Rect(0,0,size.x,size.y);for(int i=0;i<3;i++){DoorLeafRound88Original.Global(data,size.x,size.y,ga);DoorLeafRound88Input.Global(data,size.x,size.y,gb);DoorLeafRound88Original.Local(data,size.x,size.y,crop,la);DoorLeafRound88Input.Local(data,size.x,size.y,crop,lb);}}
        for(int round=0;round<6;round++)for(int j=0;j<sizes.Length;j++)
        {
            int k=round%2==0?j:sizes.Length-1-j,w=sizes[k].x,h=sizes[k].y;var data=buffers[k];var crop=new Rect(w*.15f,h*.1f,w*.7f,h*.8f);var p=report.timing[k];
            Action old=()=>{DoorLeafRound88Original.Global(data,w,h,ga);DoorLeafRound88Original.Local(data,w,h,crop,la);};Action candidate=()=>{DoorLeafRound88Input.Global(data,w,h,gb);DoorLeafRound88Input.Local(data,w,h,crop,lb);};
            if(round%2==0){p.originalMs[round]=Time(old);p.candidateMs[round]=Time(candidate);}else{p.candidateMs[round]=Time(candidate);p.originalMs[round]=Time(old);}
            Equal(ga,gb,report,"timing global");Equal(la,lb,report,"timing local");
        }
        File.WriteAllText(Path.Combine(root,"像素舍入一致性与交替计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Round88] PASS random="+report.randomCases+" real="+report.realCases+" floats="+report.comparedFloats);
    }
}
