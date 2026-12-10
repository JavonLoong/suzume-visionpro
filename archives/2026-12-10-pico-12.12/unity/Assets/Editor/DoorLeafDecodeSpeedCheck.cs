using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

public static class DoorLeafDecodeSpeedCheck
{
    [Serializable] public class Row {public string name,stage;public double beforeMs,afterMs;public float maximumCornerDifference,maximumScoreDifference;public bool same;}
    [Serializable] public class Report {public List<Row> results=new List<Row>();public bool passed=true,headsetTiming=false;public int repetitions=6,edgeCases;}
    static float[] Read(string path){var b=File.ReadAllBytes(path);var f=new float[b.Length/4];Buffer.BlockCopy(b,0,f,0,b.Length);return f;}
    static bool Compare(DoorLeafCandidateMathBaseline15.Decoded a,DoorLeafCandidateMath.Decoded b,out float q,out float s)
    {
        q=s=0;for(int i=0;i<4;i++){q=Math.Max(q,Vector2.Distance(a.corners[i],b.corners[i]));s=Math.Max(s,Math.Abs(a.confidence[i]-b.confidence[i]));}
        return q<.0001f&&s<1e-7f&&a.hasMask==b.hasMask&&a.jointValid==b.jointValid&&Math.Abs(a.iou-b.iou)<1e-7;
    }
    public static void Run()
    {
        var root=Environment.GetEnvironmentVariable("SUZUME_LEAF_RUNTIME_OUTPUT");var cases=JsonUtility.FromJson<DoorLeafRuntimeParityCheck.Manifest>(File.ReadAllText(Path.Combine(root,"manifest.json"))).cases;
        var report=new Report();var oldMemory=new DoorLeafCandidateMathBaseline15.Workspace();var memory=new DoorLeafCandidateMath.Workspace();
        foreach(var c in cases)foreach(bool local in new[]{false,true})
        {
            int w=local?320:384,h=local?320:216;var data=Read(Path.Combine(root,local?c.localLogits:c.globalLogits));var row=new Row{name=c.name,stage=local?"local":"global",same=true};
            // Global fixtures already contain the padding clamp. Warm both paths.
            DoorLeafCandidateMathBaseline15.Decode(data,w,h,oldMemory);DoorLeafCandidateMath.Decode(data,w,h,memory);
            for(int n=0;n<report.repetitions;n++)
            {
                DoorLeafCandidateMathBaseline15.Decoded a=null;DoorLeafCandidateMath.Decoded b=null;
                for(int order=0;order<2;order++)
                {
                    var t=System.Diagnostics.Stopwatch.StartNew();if((order+n)%2==0){a=DoorLeafCandidateMathBaseline15.Decode(data,w,h,oldMemory);row.beforeMs+=t.Elapsed.TotalMilliseconds;}else{b=DoorLeafCandidateMath.Decode(data,w,h,memory);row.afterMs+=t.Elapsed.TotalMilliseconds;}
                }
                row.same&=Compare(a,b,out float q,out float s);row.maximumCornerDifference=Math.Max(row.maximumCornerDifference,q);row.maximumScoreDifference=Math.Max(row.maximumScoreDifference,s);
            }
            row.beforeMs/=report.repetitions;row.afterMs/=report.repetitions;report.passed&=row.same;report.results.Add(row);
        }
        // Saturated probabilities tie after float rounding; tiny positive mask logits
        // can still round to exactly .5. Acceleration must preserve those decisions.
        foreach(float value in new[]{-30f,-1e-8f,0f,1e-8f,1e-7f,2e-7f,20f,30f})
        {
            var data=new float[32*32*5];for(int i=0;i<data.Length;i++)data[i]=value;data[50]=value+1;
            var a=DoorLeafCandidateMathBaseline15.Decode(data,32,32,oldMemory);var b=DoorLeafCandidateMath.Decode(data,32,32,memory);report.passed&=Compare(a,b,out _,out _);report.edgeCases++;
        }
        File.WriteAllText(Path.Combine(root,"解码等价与交替计时.json"),JsonUtility.ToJson(report,true));if(!report.passed)throw new Exception("decoder speed change altered results");Debug.Log("[LeafDecodeSpeed] PASS "+report.results.Count+" real-output cases and "+report.edgeCases+" numerical edge cases");
    }
}
