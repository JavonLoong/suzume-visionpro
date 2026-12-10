using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Stopwatch=System.Diagnostics.Stopwatch;
public static class DoorBoundaryBottomRound37ProductionCheck
{
    [Serializable] public class Case{public string name,logits;public int width,height;public bool accepted,applied;public Vector2[] quad,expected_quad;}
    [Serializable] public class Manifest{public Case[] cases;}
    [Serializable] public class Row{public string name;public Vector2[] quad;public float difference;public DoorBoundaryBottomRescue.Diagnostics decision;}
    [Serializable] public class Report{public List<Row> rows=new List<Row>();public int topExact,unchangedExact;public float maxDifference;public double[] originalMs=new double[6],candidateMs=new double[6];}
    delegate Vector2[] DecodeBaseDelegate(float[] logits,Vector2[] q,bool accepted,int w,int h,out DoorBoundaryMath.Edge[] edges);
    static readonly DecodeBaseDelegate Base=(DecodeBaseDelegate)Delegate.CreateDelegate(typeof(DecodeBaseDelegate),typeof(DoorBoundaryMath).GetMethod("DecodeBase",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic));
    static float[] Floats(string p){var b=File.ReadAllBytes(p);var a=new float[b.Length/4];Buffer.BlockCopy(b,0,a,0,b.Length);return a;}
    static Vector2[] Candidate(Case f,float[] z,out DoorBoundaryBottomRescue.Diagnostics info)
    {info=null;return DoorBoundaryMath.Decode(z,f.quad,f.accepted,f.width,f.height,out _);}
    public static void Regression(){Run();DoorBoundaryRound30Check.Regression();DoorBoundaryRound30Check.VisualOnly();}
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND37_OUTPUT");var manifest=JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(root,"移植运行参考.json")));var report=new Report();var cache=new Dictionary<string,float[]>();
        foreach(var f in manifest.cases)
        {
            var z=Floats(f.logits);cache.Add(f.name,z);var baseline=Base(z,f.quad,f.accepted,f.width,f.height,out var edges);
            var result=DoorBoundaryBottomRescue.Apply(z,f.quad,baseline,edges,f.accepted,f.width,f.height,out var info);var actual=DoorBoundaryMath.Decode(z,f.quad,f.accepted,f.width,f.height,out _);for(int k=0;k<4;k++)if(!actual[k].Equals(result[k]))throw new Exception("production wrapper mismatch "+f.name);var row=new Row{name=f.name,quad=actual,decision=info};
            if(info.applied!=f.applied)throw new Exception("decision mismatch "+f.name+" "+info.reason);
            for(int k=0;k<4;k++){row.difference=Math.Max(row.difference,Vector2.Distance(result[k],f.expected_quad[k]));if(k<2&&!result[k].Equals(baseline[k]))throw new Exception("top altered "+f.name);if(!info.applied&&!result[k].Equals(baseline[k]))throw new Exception("fallback altered "+f.name);}
            if(row.difference>.003f)throw new Exception("corner mismatch "+f.name+" "+row.difference);
            report.topExact++;if(!info.applied)report.unchangedExact++;report.maxDifference=Math.Max(report.maxDifference,row.difference);report.rows.Add(row);
        }
        // Original 80 image-derived logits only; cached tensors exclude network time.
        for(int round=0;round<6;round++)
        {
            for(int order=0;order<2;order++)
            {
                bool candidate=(round%2==0?order==1:order==0);var watch=Stopwatch.StartNew();
                for(int repeat=0;repeat<3;repeat++)for(int i=0;i<80;i++){var f=manifest.cases[i];if(candidate)Candidate(f,cache[f.name],out _);else Base(cache[f.name],f.quad,f.accepted,f.width,f.height,out _);}
                if(candidate)report.candidateMs[round]=watch.Elapsed.TotalMilliseconds/240;else report.originalMs[round]=watch.Elapsed.TotalMilliseconds/240;
            }
        }
        File.WriteAllText(Path.Combine(root,"生产弱底边核验.json"),JsonUtility.ToJson(report,true));Debug.Log("[Bottom37] PASS "+report.rows.Count+" max="+report.maxDifference);
    }
}
