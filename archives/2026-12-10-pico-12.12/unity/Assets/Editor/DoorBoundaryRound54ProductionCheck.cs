using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;
public static class DoorBoundaryRound54ProductionCheck
{
    [Serializable] public class Case {public string name,logits;public Vector2[] quad;public int width,height;public bool accepted;}
    [Serializable] public class Manifest {public Case[] cases;}
    [Serializable] public class Timing {public string name;public double[] oldMs=new double[6],newMs=new double[6];}
    [Serializable] public class Report {public int realCases,syntheticCases,edgeComparisons,polygonComparisons;public List<Timing> timings=new List<Timing>();public bool productionChanged=false,headsetTested=false;}
    static void Need(bool yes,string why){if(!yes)throw new Exception(why);}
    static float[] Load(string p){var b=File.ReadAllBytes(p);var f=new float[b.Length/4];Buffer.BlockCopy(b,0,f,0,b.Length);return f;}
    static double Time(Action f){var w=Stopwatch.StartNew();for(int i=0;i<3;i++)f();return w.Elapsed.TotalMilliseconds/3;}
    static void EdgeEqual(DoorBoundaryMathRound54Original.Edge a,DoorBoundaryMath.Edge b,string name)
    {
        Need(a.valid==b.valid && a.confidence.Equals(b.confidence) && a.support.Equals(b.support) && a.rms.Equals(b.rms) && a.offsets[0].Equals(b.offsets[0]) && a.offsets[1].Equals(b.offsets[1]),"edge mismatch "+name);
    }
    public static void Regression(){Run();DoorBoundaryRound30Check.Regression();DoorBoundaryRound30Check.VisualOnly();}
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND54_OUTPUT");var manifest=JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(root,"固定核对输入.json")));var report=new Report();var arrays=new List<float[]>();
        void Compare(float[] z,Case f)
        {
            for(int k=0;k<4;k++){var a=DoorBoundaryMathRound54Original.Fit(z,k,DoorBoundaryMathRound54Original.MakeGeometry(f.quad,k));var b=DoorBoundaryMath.Fit(z,k,DoorBoundaryMath.MakeGeometry(f.quad,k));EdgeEqual(a,b,f.name+"/"+k);report.edgeComparisons++;}
            var qa=DoorBoundaryMathRound54Original.Decode(z,f.quad,f.accepted,f.width,f.height,out _);var qb=DoorBoundaryMath.Decode(z,f.quad,f.accepted,f.width,f.height,out _);for(int k=0;k<4;k++)Need(qa[k].x.Equals(qb[k].x)&&qa[k].y.Equals(qb[k].y),"polygon mismatch "+f.name+"/"+k);report.polygonComparisons++;
        }
        foreach(var f in manifest.cases){var z=Load(f.logits);arrays.Add(z);Compare(z,f);report.realCases++;}
        var rng=new System.Random(5407);float[] special={float.NaN,float.PositiveInfinity,float.NegativeInfinity,0f,-0f,30f,-30f,16f,17f,18f,float.MaxValue,float.MinValue};
        for(int c=0;c<512;c++)
        {
            var f=new Case{name="synthetic_"+c,width=600,height=900,quad=new[]{new Vector2(100,100),new Vector2(300,120),new Vector2(280,700),new Vector2(80,680)}};var z=new float[4*64*96*2];
            for(int k=0;k<4;k++)for(int y=0;y<64;y++)for(int x=0;x<96;x++)
            {
                float value=(float)(rng.NextDouble()*60-30);switch(c%8){case 1:value=y-30;break;case 2:value=30-y;break;case 3:value=16f+y*.02f;break;case 4:value=20f+(float)rng.NextDouble()*80;break;case 5:value=special[(y+x+c)%special.Length];break;case 6:value=(y%4==0?1f:0f);break;case 7:value=-30;break;}int at=((k*64+y)*96+x)*2;z[at]=value;z[at+1]=(float)(rng.NextDouble()*20-10);
            }
            Compare(z,f);report.syntheticCases++;
        }
        var eligible=new List<int>();for(int i=0;i<manifest.cases.Length;i++)if(!manifest.cases[i].accepted)eligible.Add(i);var chosen=new List<int>();for(int j=0;j<13;j++){int i=eligible[(int)Math.Floor(j*(eligible.Count-1d)/12)];chosen.Add(i);report.timings.Add(new Timing{name=manifest.cases[i].name});}
        foreach(int i in chosen)for(int n=0;n<4;n++){var f=manifest.cases[i];DoorBoundaryMathRound54Original.Decode(arrays[i],f.quad,f.accepted,f.width,f.height,out _);DoorBoundaryMath.Decode(arrays[i],f.quad,f.accepted,f.width,f.height,out _);}
        GC.Collect();GC.WaitForPendingFinalizers();
        for(int round=0;round<6;round++)for(int j=0;j<13;j++)
        {
            int a=round%2==0?j:12-j,i=chosen[a];var f=manifest.cases[i];Action old=()=>DoorBoundaryMathRound54Original.Decode(arrays[i],f.quad,f.accepted,f.width,f.height,out _),candidate=()=>DoorBoundaryMath.Decode(arrays[i],f.quad,f.accepted,f.width,f.height,out _);if(round%2==0){report.timings[a].oldMs[round]=Time(old);report.timings[a].newMs[round]=Time(candidate);}else{report.timings[a].newMs[round]=Time(candidate);report.timings[a].oldMs[round]=Time(old);}
        }
        File.WriteAllText(Path.Combine(root,"生产解码一致性与交替计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Boundary54] PASS real="+report.realCases+" synthetic="+report.syntheticCases);
    }
}
