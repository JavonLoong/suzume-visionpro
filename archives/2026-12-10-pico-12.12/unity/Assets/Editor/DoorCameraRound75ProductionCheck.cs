using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
public static class DoorCameraRound75ProductionCheck
{
    [Serializable] public class Pair{public string name;public bool color;public int width,height,stride,step;public double[] originalMs=new double[6],candidateMs=new double[6];}
    [Serializable] public class Report{public int syntheticCases,realFrames,requests;public long comparedBytes;public bool allocationReuse=true,unrelatedMetadataUnchanged=true,productionChanged=false,headsetTested=false;public List<Pair> timing=new List<Pair>();}
    delegate void CopyPixels(byte[] p,int w,int h,int stride,int step,DoorCameraFrame f,bool color);
    static readonly CopyPixels copyActual=(CopyPixels)Delegate.CreateDelegate(typeof(CopyPixels),typeof(PicoDoorCamera).GetMethod("CopyFramePixels",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic));
    static void Need(bool b,string s){if(!b)throw new Exception(s);}
    static void Compare(byte[] a,byte[] b,Report r){Need((a==null)==(b==null),"array presence");if(a==null)return;Need(a.Length==b.Length,"array length");for(int i=0;i<a.Length;i++)if(a[i]!=b[i])throw new Exception("pixel mismatch "+i);r.comparedBytes+=a.Length;}
    static DoorCameraFrame Fresh(int n)=>new DoorCameraFrame{gray=n<0?null:new byte[n],rgba=n<0?null:new byte[n],width=-7,height=-9,nativeCaptureTime=123456,capturePoseStatus="unchanged"};
    static void Sequence(byte[] input,int w,int h,int stride,int step,int n,Report r)
    {
        var a=Fresh(n);var b=Fresh(n);
        foreach(bool color in new[]{false,true,true,false,true})
        {
            var ga=a.gray;var gb=b.gray;var ra=a.rgba;var rb=b.rgba;
            DoorCameraRound75OriginalPixels.CopyFramePixels(input,w,h,stride,step,a,color);copyActual(input,w,h,stride,step,b,color);
            Compare(a.gray,b.gray,r);Compare(a.rgba,b.rgba,r);
            Need((ReferenceEquals(ga,a.gray)==ReferenceEquals(gb,b.gray))&&(ReferenceEquals(ra,a.rgba)==ReferenceEquals(rb,b.rgba)),"allocation/reuse differs");
            Need(a.width==-7&&b.width==-7&&a.height==-9&&b.height==-9&&a.nativeCaptureTime==123456&&b.nativeCaptureTime==123456&&a.capturePoseStatus=="unchanged"&&b.capturePoseStatus=="unchanged","metadata changed");r.requests++;
        }
    }
    static byte[] Image(DoorPanelRuntimeCheck.FullFixture f)
    {
        if(!string.IsNullOrEmpty(f.rgba))return File.ReadAllBytes(f.rgba);var t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        try{Need(t.LoadImage(File.ReadAllBytes(f.file),false),f.name);var c=t.GetPixels32();var b=new byte[f.width*f.height*4];for(int y=0;y<f.height;y++)for(int x=0;x<f.width;x++){var p=c[(f.height-1-y)*f.width+x];int i=(y*f.width+x)*4;b[i]=p.r;b[i+1]=p.g;b[i+2]=p.b;b[i+3]=p.a;}return b;}finally{UnityEngine.Object.DestroyImmediate(t);}
    }
    static double Time(Action a){var watch=System.Diagnostics.Stopwatch.StartNew();for(int k=0;k<8;k++)a();return watch.Elapsed.TotalMilliseconds/8;}
    public static void Run()
    {
        var report=new Report();var rng=new System.Random(7507);string root=Environment.GetEnvironmentVariable("SUZUME_ROUND75_OUTPUT"),p18=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");
        for(int test=0;test<512;test++)
        {
            int w=test<4?1:rng.Next(1,128),h=test<2?1:rng.Next(1,102),step=3+test%6,stride=w*step+rng.Next(0,66);var input=new byte[stride*h+17];rng.NextBytes(input);
            Sequence(input,w,h,stride,step,test%4==0?-1:test%4==1?1:test%4==2?w*h:w*h*4,report);report.syntheticCases++;
        }
        var full=JsonUtility.FromJson<DoorPanelRuntimeCheck.FullManifest>(File.ReadAllText(Path.Combine(p18,"运行参考/全量精修回放.json")));
        foreach(var f in full.cases){Sequence(Image(f),f.width,f.height,f.width*4,4,-1,report);report.realFrames++;if(report.realFrames%10==0)Debug.Log("[Camera75] parity "+report.realFrames);}
        File.WriteAllText(Path.Combine(root,"生产相机像素一致性.json"),JsonUtility.ToJson(report,true));DoorBoundaryRound30Check.Regression();DoorBoundaryRound30Check.VisualOnly();Debug.Log("[Camera75Production] PASS requests="+report.requests+" bytes="+report.comparedBytes);
    }
}
