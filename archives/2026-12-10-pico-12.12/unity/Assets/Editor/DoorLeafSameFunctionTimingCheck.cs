using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

// A/A control: both timed calls execute the SAME production method, not cloned classes.
public static class DoorLeafSameFunctionTimingCheck
{
    [Serializable] public class Row{public string name,stage;public List<double> a=new List<double>(),b=new List<double>();public bool equal=true;}
    [Serializable] public class Report{public string scope="same actual Unity desktop decoder only";public List<Row> rows=new List<Row>();public bool sameFunction=true,headsetTiming=false;}
    static float[] Read(string p){var b=File.ReadAllBytes(p);var f=new float[b.Length/4];Buffer.BlockCopy(b,0,f,0,b.Length);return f;}
    static bool Same(DoorLeafCandidateMath.Decoded a,DoorLeafCandidateMath.Decoded b)=>JsonUtility.ToJson(a)==JsonUtility.ToJson(b);
    public static void Run()
    {
        string fixtures=Environment.GetEnvironmentVariable("SUZUME_LEAF_FIXTURES"),output=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");if(string.IsNullOrEmpty(output))throw new Exception("output required");Directory.CreateDirectory(output);
        var cases=JsonUtility.FromJson<DoorLeafRuntimeParityCheck.Manifest>(File.ReadAllText(Path.Combine(fixtures,"manifest.json"))).cases;
        var memory=new DoorLeafCandidateMath.Workspace();var report=new Report();
        foreach(var c in cases)foreach(bool local in new[]{false,true})
        {
            int w=local?320:384,h=local?320:216;var values=Read(Path.Combine(fixtures,local?c.localLogits:c.globalLogits));var row=new Row{name=c.name,stage=local?"local":"global"};
            for(int i=0;i<3;i++)DoorLeafCandidateMath.Decode(values,w,h,memory);
            for(int repeat=0;repeat<8;repeat++)
            {
                DoorLeafCandidateMath.Decoded a=null,b=null;
                for(int order=0;order<2;order++)
                {
                    long started=System.Diagnostics.Stopwatch.GetTimestamp();
                    var result=DoorLeafCandidateMath.Decode(values,w,h,memory);
                    double ms=(System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency;
                    if((repeat+order)%2==0){a=result;row.a.Add(ms);}else{b=result;row.b.Add(ms);}
                }
                row.equal&=Same(a,b);
            }
            if(!row.equal)throw new Exception("same-function output changed");report.rows.Add(row);
        }
        File.WriteAllText(Path.Combine(output,"同一实际函数计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[DoorLeafSameFunctionTiming] COMPLETE 38 inputs, 8 alternating A/A pairs each; no cloned method and no PICO FPS claim");
    }
}
