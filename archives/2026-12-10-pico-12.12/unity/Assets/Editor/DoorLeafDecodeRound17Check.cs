using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

public static class DoorLeafDecodeRound17Check
{
    [Serializable] public class Row{public string name,stage;public List<double> beforeMs=new List<double>(),afterMs=new List<double>();public bool identical=true;}
    [Serializable] public class Report{public List<Row> rows=new List<Row>();public int randomCases,numericalCases,paddingCases,invalidCases;public bool identical=true,headsetTiming=false;}
    static float[] Read(string path){var b=File.ReadAllBytes(path);var f=new float[b.Length/4];Buffer.BlockCopy(b,0,f,0,b.Length);return f;}
    static bool Same(DoorLeafCandidateMathBaseline17.Decoded a,DoorLeafCandidateMath.Decoded b)
    {
        for(int i=0;i<4;i++)if(a.corners[i].x!=b.corners[i].x||a.corners[i].y!=b.corners[i].y||a.confidence[i]!=b.confidence[i])return false;
        return a.hasMask==b.hasMask&&a.jointValid==b.jointValid&&a.coverage==b.coverage&&a.recall==b.recall&&a.iou==b.iou&&a.rank==b.rank&&a.maskLeft==b.maskLeft&&a.maskTop==b.maskTop&&a.maskRight==b.maskRight&&a.maskBottom==b.maskBottom;
    }
    public static void Run()
    {
        string fixtures=Environment.GetEnvironmentVariable("SUZUME_LEAF_FIXTURES"),output=Environment.GetEnvironmentVariable("SUZUME_LEAF_OPTIMIZATION_OUTPUT");
        if(string.IsNullOrEmpty(fixtures)||string.IsNullOrEmpty(output))throw new Exception("fixture/output path required");Directory.CreateDirectory(output);
        var manifest=JsonUtility.FromJson<DoorLeafRuntimeParityCheck.Manifest>(File.ReadAllText(Path.Combine(fixtures,"manifest.json")));
        var old=new DoorLeafCandidateMathBaseline17.Workspace();var current=new DoorLeafCandidateMath.Workspace();var report=new Report();
        foreach(var c in manifest.cases)foreach(bool local in new[]{false,true})
        {
            int w=local?320:384,h=local?320:216;var values=Read(Path.Combine(fixtures,local?c.localLogits:c.globalLogits));var row=new Row{name=c.name,stage=local?"local":"global"};
            DoorLeafCandidateMathBaseline17.Decode(values,w,h,old);DoorLeafCandidateMath.Decode(values,w,h,current);
            for(int repeat=0;repeat<8;repeat++)
            {
                DoorLeafCandidateMathBaseline17.Decoded a=null;DoorLeafCandidateMath.Decoded b=null;
                for(int order=0;order<2;order++)
                {
                    var watch=System.Diagnostics.Stopwatch.StartNew();if((repeat+order)%2==0){a=DoorLeafCandidateMathBaseline17.Decode(values,w,h,old);row.beforeMs.Add(watch.Elapsed.TotalMilliseconds);}
                    else{b=DoorLeafCandidateMath.Decode(values,w,h,current);row.afterMs.Add(watch.Elapsed.TotalMilliseconds);}
                }
                row.identical&=Same(a,b);
            }
            report.identical&=row.identical;report.rows.Add(row);
        }
        var random=new System.Random(2026120717);
        for(int sample=0;sample<160;sample++)
        {
            int w=random.Next(8,97),h=random.Next(8,97);var data=new float[w*h*5];
            for(int i=0;i<data.Length;i++)data[i]=(float)(random.NextDouble()*50-25);
            // Vary mask topology, component sizes, odd/even centres and ties.
            int x0=random.Next(w),x1=random.Next(w),y0=random.Next(h),y1=random.Next(h);
            if(sample%3!=0)for(int y=0;y<h;y++)for(int x=0;x<w;x++)data[(y*w+x)*5+4]=(x>=Math.Min(x0,x1)&&x<=Math.Max(x0,x1)&&y>=Math.Min(y0,y1)&&y<=Math.Max(y0,y1))?3:-3;
            for(int i=0;i<data.Length;i++)if(sample%4==0)data[i]=(float)Math.Round(data[i]/3)*3;
            report.identical&=Same(DoorLeafCandidateMathBaseline17.Decode(data,w,h,old),DoorLeafCandidateMath.Decode(data,w,h,current));report.randomCases++;
            if(sample%4==0)
            {
                var a=new DoorLeafCandidateMathBaseline17.Mapping{width=Math.Max(1,w-6),height=Math.Max(1,h-4),left=3,top=2,sourceWidth=w,sourceHeight=h};
                var b=new DoorLeafCandidateMath.Mapping{width=a.width,height=a.height,left=a.left,top=a.top,sourceWidth=w,sourceHeight=h};
                report.identical&=Same(DoorLeafCandidateMathBaseline17.Decode(data,w,h,old,a),DoorLeafCandidateMath.Decode(data,w,h,current,b));report.paddingCases++;
            }
        }
        foreach(float value in new[]{-30f,-1e-8f,0f,1e-8f,1e-7f,2e-7f,20f,30f})
        {
            var data=new float[32*32*5];for(int i=0;i<data.Length;i++)data[i]=value;data[50]=value+1;
            report.identical&=Same(DoorLeafCandidateMathBaseline17.Decode(data,32,32,old),DoorLeafCandidateMath.Decode(data,32,32,current));report.numericalCases++;
        }
        foreach(float bad in new[]{float.NaN,float.PositiveInfinity,float.NegativeInfinity})foreach(int channel in new[]{0,4})
        {
            var data=new float[32*32*5];data[30*5+channel]=bad;bool a=false,b=false;
            try{DoorLeafCandidateMathBaseline17.Decode(data,32,32,old);}catch(ArgumentException){a=true;}
            try{DoorLeafCandidateMath.Decode(data,32,32,current);}catch(ArgumentException){b=true;}
            report.identical&=a&&b;report.invalidCases++;
        }
        File.WriteAllText(Path.Combine(output,"重复扫描优化对照.json"),JsonUtility.ToJson(report,true));if(!report.identical)throw new Exception("optimized decoder differs");
        Debug.Log("[DoorLeafDecodeRound17] PASS exact outputs; "+report.rows.Count+" actual model outputs, "+report.randomCases+" random, "+report.paddingCases+" padding, "+report.numericalCases+" numeric, "+report.invalidCases+" invalid cases; desktop decoder timing only");
    }
}
