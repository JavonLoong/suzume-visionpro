using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;
public static class DoorBoundaryPrepareRound50ProductionCheck
{
    [Serializable] public class Pair{public string name;public double[] oldMs=new double[6],newMs=new double[6];}
    [Serializable] public class Report{public int realCases,syntheticCases;public long tensorValues;public List<Pair> timings=new List<Pair>();public bool productionChanged=false,headsetTested=false;}
    static void Need(bool yes,string why){if(!yes)throw new Exception(why);}
    static double Time(Action f){var w=Stopwatch.StartNew();for(int i=0;i<3;i++)f();return w.Elapsed.TotalMilliseconds/3;}
    public static void Regression(){Run();DoorBoundaryRound30Check.Regression();DoorBoundaryRound30Check.VisualOnly();}
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND50_OUTPUT"),input=Environment.GetEnvironmentVariable("SUZUME_ROUND30_OUTPUT");var manifest=JsonUtility.FromJson<DoorBoundaryRound30Check.Manifest>(File.ReadAllText(Path.Combine(input,"完整流程回放输入.json")));var report=new Report();var a=new float[4*64*96*6];var b=new float[a.Length];
        void Compare(byte[] rgba,int w,int h,Vector2[] q,string name){DoorBoundaryPrepareRound50OriginalMath.Prepare(rgba,w,h,q,a);DoorBoundaryMath.Prepare(rgba,w,h,q,b);for(int i=0;i<a.Length;i++)if(!a[i].Equals(b[i]))throw new Exception("tensor mismatch "+name+"/"+i+" "+a[i]+" vs "+b[i]);report.tensorValues+=a.Length;}
        foreach(var f in manifest.cases){Compare(File.ReadAllBytes(f.rgba),f.width,f.height,f.quad,f.name);report.realCases++;}
        var rng=new System.Random(5007);int[] sizes={1,2,7,96,513};
        for(int i=0;i<256;i++)
        {
            int w=sizes[i%sizes.Length],h=sizes[(i/5)%sizes.Length];var rgba=new byte[w*h*4];rng.NextBytes(rgba);float cx=(float)(rng.NextDouble()*w*4-w*1.5),cy=(float)(rng.NextDouble()*h*4-h*1.5),width=5+(float)rng.NextDouble()*200,height=5+(float)rng.NextDouble()*400,angle=(float)rng.NextDouble()*6.283185f;var ux=new Vector2((float)Math.Cos(angle),(float)Math.Sin(angle))*width;var uy=new Vector2(-(float)Math.Sin(angle),(float)Math.Cos(angle))*height;var origin=new Vector2(cx,cy);var q=new[]{origin,origin+ux,origin+ux+uy,origin+uy};Compare(rgba,w,h,q,"synthetic "+i);report.syntheticCases++;
        }
        var chosen=new List<DoorBoundaryRound30Check.Case>();var images=new List<byte[]>();for(int i=0;i<13;i++){var f=manifest.cases[(int)Math.Floor(i*79d/12)];chosen.Add(f);images.Add(File.ReadAllBytes(f.rgba));report.timings.Add(new Pair{name=f.name});}
        foreach(var f in chosen){var bytes=File.ReadAllBytes(f.rgba);Compare(bytes,f.width,f.height,f.quad,"warm "+f.name);}
        for(int round=0;round<6;round++)for(int j=0;j<13;j++)
        {
            int i=round%2==0?j:12-j;var f=chosen[i];Action old=()=>DoorBoundaryPrepareRound50OriginalMath.Prepare(images[i],f.width,f.height,f.quad,a),candidate=()=>DoorBoundaryMath.Prepare(images[i],f.width,f.height,f.quad,b);var pair=report.timings[i];if(round%2==0){pair.oldMs[round]=Time(old);pair.newMs[round]=Time(candidate);}else{pair.newMs[round]=Time(candidate);pair.oldMs[round]=Time(old);}
        }
        File.WriteAllText(Path.Combine(root,"生产取样一致性与交替计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Prepare50] PASS real="+report.realCases+" synthetic="+report.syntheticCases);
    }
}
