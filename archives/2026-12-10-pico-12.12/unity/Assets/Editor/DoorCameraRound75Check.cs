using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
public static class DoorCameraRound75Check
{
    [Serializable] public class Pair{public string name;public bool color;public int width,height,stride,step;public double[] originalMs=new double[6],candidateMs=new double[6];}
    [Serializable] public class Report{public int syntheticCases,realFrames,requests;public long comparedBytes;public bool allocationReuse=true,unrelatedMetadataUnchanged=true,productionChanged=false,headsetTested=false;public List<Pair> timing=new List<Pair>();}
    static void Need(bool b,string s){if(!b)throw new Exception(s);}
    static void Compare(byte[] a,byte[] b,Report r){Need((a==null)==(b==null),"array presence");if(a==null)return;Need(a.Length==b.Length,"array length");for(int i=0;i<a.Length;i++)if(a[i]!=b[i])throw new Exception("pixel mismatch "+i);r.comparedBytes+=a.Length;}
    static DoorCameraFrame Fresh(int n)=>new DoorCameraFrame{gray=n<0?null:new byte[n],rgba=n<0?null:new byte[n],width=-7,height=-9,nativeCaptureTime=123456,capturePoseStatus="unchanged"};
    static void Sequence(byte[] input,int w,int h,int stride,int step,int n,Report r)
    {
        var a=Fresh(n);var b=Fresh(n);
        foreach(bool color in new[]{false,true,true,false,true})
        {
            var ga=a.gray;var gb=b.gray;var ra=a.rgba;var rb=b.rgba;
            DoorCameraRound75OriginalPixels.CopyFramePixels(input,w,h,stride,step,a,color);DoorCameraRound75CandidatePixels.CopyFramePixels(input,w,h,stride,step,b,color);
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
        foreach(bool color in new[]{true,false})foreach(var spec in new[]{new[]{1024,768,4,0},new[]{2048,1536,4,0},new[]{2048,1536,4,64},new[]{2048,1536,3,17},new[]{2048,1536,8,64}})
        {
            int w=spec[0],h=spec[1],step=spec[2],stride=w*step+spec[3],size=stride*h;var bytes=new byte[size];rng.NextBytes(bytes);var rawA=new byte[size];var rawB=new byte[size];var a=Fresh(-1);var b=Fresh(-1);IntPtr ptr=Marshal.AllocHGlobal(size);
            try
            {
                Marshal.Copy(bytes,0,ptr,size);Action old=()=>{Marshal.Copy(ptr,rawA,0,size);DoorCameraRound75OriginalPixels.CopyFramePixels(rawA,w,h,stride,step,a,color);};Action candidate=()=>{Marshal.Copy(ptr,rawB,0,size);DoorCameraRound75CandidatePixels.CopyFramePixels(rawB,w,h,stride,step,b,color);};
                for(int k=0;k<4;k++){old();candidate();}Compare(a.gray,b.gray,report);Compare(a.rgba,b.rgba,report);
                var pair=new Pair{name=w+"x"+h+"_step"+step+"_padding"+spec[3]+"_"+(color?"color":"gray"),color=color,width=w,height=h,stride=stride,step=step};
                for(int round=0;round<6;round++){if(round%2==0){pair.originalMs[round]=Time(old);pair.candidateMs[round]=Time(candidate);}else{pair.candidateMs[round]=Time(candidate);pair.originalMs[round]=Time(old);}}
                report.timing.Add(pair);Debug.Log("[Camera75] timed "+pair.name);
            }
            finally{Marshal.FreeHGlobal(ptr);}
        }
        File.WriteAllText(Path.Combine(root,"相机复制转换一致性与交替计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Camera75] PASS requests="+report.requests+" bytes="+report.comparedBytes);
    }
}
