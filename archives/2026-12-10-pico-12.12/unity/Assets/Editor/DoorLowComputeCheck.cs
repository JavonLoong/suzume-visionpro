using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using UnityEngine;
using Debug=UnityEngine.Debug;

// Restricted-PC tests, not headset FPS and not independently captured physical ground truth.
public static class DoorLowComputeCheck
{
    static bool holdout;
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool SetProcessAffinityMask(IntPtr process,UIntPtr mask);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetProcessAffinityMask(IntPtr process,out UIntPtr mask,out UIntPtr system);
    public const string Output="D:/Codex输出/铃芽之旅/检查记录/低算力视觉优化_1.19.1_20261204";
    [Serializable] public class Entry
    {
        public string condition,kind,oldGate,newGate;
        public int width;public bool left,toward,oldAccepted,newAccepted;
        public float angle,cameraX,oldAngle,newAngle,oldError,newError,oldMs,newMs,score,runner;
    }
    [Serializable] public class Summary
    {
        public string environment="PC Unity batchmode; single logical CPU affinity; one job worker; NO headset FPS measurement";
        public int cases,positive,negative,baselineAccepted,optimizedAccepted,baselineWrong,optimizedWrong,baselineFalsePositive,optimizedFalsePositive,decisionChanges;
        public double oldMedianMs,newMedianMs,oldP95Ms,newP95Ms,speedup;
        public double pairedOldErrorMedian,pairedNewErrorMedian,pairedOldErrorP95,pairedNewErrorP95;
        public int highResolutionBaselineAccepted,highResolutionOptimizedAccepted;
        public long oldAllocatedBytes,newAllocatedBytes;public bool allocationMeasurementSupported,coreChecksPassed;public string observedAffinity;
    }
    static readonly List<Entry> entries=new List<Entry>();
    static readonly DoorLeafImageCheck.Workspace workspace=new DoorLeafImageCheck.Workspace();
    public static Vector3[] Corners()=>new[]{new Vector3(.054f,-.12f,0),new Vector3(-.054f,-.12f,0),new Vector3(.054f,.12f,0),new Vector3(-.054f,.12f,0)};
    // Independent analytical rotation and projection, not the production geometry helper.
    static Vector2 Projection(DoorCameraFrame f,Vector3 p)
    {p=f.cameraToWorld.inverse.MultiplyPoint3x4(p);return new Vector2(f.fx*p.x/p.z+f.cx,f.cy-f.fy*p.y/p.z);}
    public static DoorCameraFrame Fixture(float angle,int width,bool left,bool toward,float cameraX,string condition,bool leaf=true)
    {
        int height=width*3/4;float scale=width/1280f;
        var f=new DoorCameraFrame{width=width,height=height,fx=900*scale,fy=900*scale,cx=width*.5f,cy=height*.5f,cameraToWorld=Matrix4x4.TRS(new Vector3(cameraX,.015f,.6f),Quaternion.Euler(0,180,0),Vector3.one),gray=new byte[width*height],time=10,poseCorrected=true};
        var rng=new System.Random(20261204+width+(int)angle);
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)f.gray[y*width+x]=(byte)(80+7*Math.Sin(x*.017)+7*Math.Sin(y*.011));
        void Line(Vector2 a,Vector2 b)
        {
            int count=Math.Max(1,(int)Vector2.Distance(a,b)*2),thickness=Math.Max(1,Mathf.RoundToInt(2*scale));
            for(int i=0;i<=count;i++){var p=Vector2.Lerp(a,b,i/(float)count);int x=(int)p.x,y=(int)p.y;for(int dx=-thickness;dx<=thickness;dx++)for(int dy=-thickness;dy<=thickness;dy++)if(x+dx>=0&&x+dx<width&&y+dy>=0&&y+dy<height)f.gray[(y+dy)*width+x+dx]=5;}
        }
        var c=Corners();var frame=c.Select(p=>Projection(f,p)).ToArray();
        Line(frame[0],frame[1]);Line(frame[2],frame[3]);Line(frame[0],frame[2]);Line(frame[1],frame[3]);
        if(leaf)
        {
            float pivot=left?.054f:-.054f;double a=angle*Math.PI/180*(left?1:-1)*(toward?1:-1);
            var p=c.Select(v=>Projection(f,new Vector3(pivot+(float)Math.Cos(a)*(v.x-pivot),v.y,-(float)Math.Sin(a)*(v.x-pivot)))).ToArray();
            int[] ring={0,1,3,2};int minX=Math.Max(0,(int)p.Min(v=>v.x)),maxX=Math.Min(width-1,(int)p.Max(v=>v.x)),minY=Math.Max(0,(int)p.Min(v=>v.y)),maxY=Math.Min(height-1,(int)p.Max(v=>v.y));
            for(int y=minY;y<=maxY;y++)for(int x=minX;x<=maxX;x++)
            {
                bool positive=false,negative=false;var at=new Vector2(x+.5f,y+.5f);
                for(int k=0;k<4;k++){var start=p[ring[k]];var d=p[ring[(k+1)%4]]-start;var q=at-start;float cross=d.x*q.y-d.y*q.x;positive|=cross>0;negative|=cross<0;}
                if(!(positive&&negative))f.gray[y*width+x]=(byte)(217+6*Math.Sin(y*.012));
            }
        }
        if(condition=="blur")
        {
            var src=(byte[])f.gray.Clone();
            for(int y=1;y<height-1;y++)for(int x=1;x<width-1;x++){int sum=0;for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++)sum+=src[(y+dy)*width+x+dx];f.gray[y*width+x]=(byte)((sum+4)/9);}
        }
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
        {
            float g=f.gray[y*width+x];
            if(condition=="dim")g=g*.45f+12;
            if(condition=="shadow")g*=x>width*.52f+.16f*(y-height*.5f)?.45f:1;
            if(condition!="clear")g+=rng.Next(-4,5);
            f.gray[y*width+x]=(byte)Mathf.Clamp(Mathf.RoundToInt(g),0,255);
        }
        return f;
    }
    static double Percentile(List<double> x,double q){x.Sort();return x[Math.Min(x.Count-1,(int)Math.Floor((x.Count-1)*q))];}
    static void Evaluate(float angle,int width,bool left,bool toward,float cameraX,string quality,string kind)
    {
        var f=Fixture(angle,width,left,toward,cameraX,quality,kind!="frame_only");var corners=Corners();
        if(kind=="wrong_anchor")for(int i=0;i<4;i++)corners[i]+=new Vector3(.04f,.03f,0);
        var a=DoorLeafImageBaseline.Analyze(f,corners,left,toward);var b=DoorLeafImageCheck.Analyze(f,corners,left,toward,0,0,workspace);
        entries.Add(new Entry{condition=quality,kind=kind,width=width,left=left,toward=toward,angle=angle,cameraX=cameraX,oldAccepted=a.accepted,newAccepted=b.accepted,oldGate=a.gate,newGate=b.gate,oldAngle=a.angle,newAngle=b.angle,oldError=Math.Abs(a.angle-angle),newError=Math.Abs(b.angle-angle),oldMs=a.milliseconds,newMs=b.milliseconds,score=b.score,runner=b.runner});
    }
    public static void Run()
    {
        if(!GetProcessAffinityMask(new IntPtr(-1),out var previous,out _))throw new Exception("cannot read CPU affinity");
        try{RunRestricted();}finally{SetProcessAffinityMask(new IntPtr(-1),previous);}
    }
    public static void RunHoldout(){holdout=true;try{Run();}finally{holdout=false;}}
    static void RunRestricted()
    {
        Directory.CreateDirectory(Output);entries.Clear();
        // Restrict only this background test process. Do not alter system power or device clocks.
        var process=Process.GetCurrentProcess();process.PriorityClass=ProcessPriorityClass.BelowNormal;
        DoorVisualReleaseCheck.Out=Output+"/原20项复核";DoorVisualReleaseCheck.Run();
        if(!SetProcessAffinityMask(new IntPtr(-1),new UIntPtr(1))||!GetProcessAffinityMask(new IntPtr(-1),out var observed,out _)||observed.ToUInt64()!=1)throw new Exception("single-core affinity was not applied");
        if(DoorVisionBudget.ChooseInterval(13.9f,3)>1f/15f+.0001f||DoorVisionBudget.ChooseInterval(18,3)<.15f||DoorVisionBudget.ChooseInterval(30,3)<.25f||DoorVisionBudget.ChooseInterval(13,30)<.25f)throw new Exception("adaptive work budget failed");
        foreach(int width in holdout?new[]{1536,1024,512}:new[]{1280,640,320})foreach(bool left in new[]{true,false})foreach(bool toward in new[]{true,false})foreach(float x in holdout?new[]{-.085f,.025f}:new[]{-.06f,.04f})foreach(string quality in new[]{"clear","dim","blur","shadow"})
        {
            foreach(float angle in holdout?new[]{87.522f,13.799f,21.450f,91.533f,23.211f,66.851f,70.147f,50.951f,69.246f,47.210f,15.147f,77.015f}:new[]{16f,24f,40f,60f,80f,100f,112f})Evaluate(angle,width,left,toward,x,quality,"positive");
            Evaluate(0,width,left,toward,x,quality,"frame_only");Evaluate(60,width,left,toward,x,quality,"wrong_anchor");
        }
        string prefix=holdout?"预留测试_":"";
        File.WriteAllLines(Output+"/"+prefix+"逐项压力测试.jsonl",entries.Select(e=>JsonUtility.ToJson(e)));
        var summary=new Summary{cases=entries.Count,positive=entries.Count(e=>e.kind=="positive"),negative=entries.Count(e=>e.kind!="positive"),coreChecksPassed=true,observedAffinity=observed.ToUInt64().ToString()};
        foreach(var e in entries)
        {
            if(e.kind=="positive"){if(e.oldAccepted)summary.baselineAccepted++;if(e.newAccepted)summary.optimizedAccepted++;if(e.oldAccepted&&e.oldError>6)summary.baselineWrong++;if(e.newAccepted&&e.newError>6)summary.optimizedWrong++;}
            else{if(e.oldAccepted)summary.baselineFalsePositive++;if(e.newAccepted)summary.optimizedFalsePositive++;}
            if(e.oldAccepted!=e.newAccepted||Math.Abs(e.oldAngle-e.newAngle)>.01f)summary.decisionChanges++;
        }
        var paired=entries.Where(e=>e.kind=="positive"&&e.oldAccepted&&e.newAccepted).ToArray();
        summary.pairedOldErrorMedian=Percentile(paired.Select(e=>(double)e.oldError).ToList(),.5);summary.pairedNewErrorMedian=Percentile(paired.Select(e=>(double)e.newError).ToList(),.5);
        summary.pairedOldErrorP95=Percentile(paired.Select(e=>(double)e.oldError).ToList(),.95);summary.pairedNewErrorP95=Percentile(paired.Select(e=>(double)e.newError).ToList(),.95);
        summary.highResolutionBaselineAccepted=entries.Count(e=>e.kind=="positive"&&e.width>=1024&&e.oldAccepted);summary.highResolutionOptimizedAccepted=entries.Count(e=>e.kind=="positive"&&e.width>=1024&&e.newAccepted);
        var sample=Fixture(60,1280,true,true,.04f,"clear");var c=Corners();
        for(int n=0;n<25;n++){DoorLeafImageBaseline.Analyze(sample,c,true,true);DoorLeafImageCheck.Analyze(sample,c,true,true,0,0,workspace);}
        var oldTimes=new List<double>();var newTimes=new List<double>();long oldAllocation=0,newAllocation=0;
        for(int n=0;n<160;n++)
        {
            void Old(){long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();DoorLeafImageBaseline.Analyze(sample,c,true,true);oldTimes.Add((Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency);oldAllocation+=GC.GetAllocatedBytesForCurrentThread()-bytes;}
            void New(){long bytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();DoorLeafImageCheck.Analyze(sample,c,true,true,0,0,workspace);newTimes.Add((Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency);newAllocation+=GC.GetAllocatedBytesForCurrentThread()-bytes;}
            if(n%2==0){Old();New();}else{New();Old();}
        }
        summary.oldMedianMs=Percentile(oldTimes,.5);summary.newMedianMs=Percentile(newTimes,.5);summary.oldP95Ms=Percentile(oldTimes,.95);summary.newP95Ms=Percentile(newTimes,.95);summary.speedup=summary.oldMedianMs/summary.newMedianMs;summary.allocationMeasurementSupported=oldAllocation>0;summary.oldAllocatedBytes=oldAllocation>0?oldAllocation/160:-1;summary.newAllocatedBytes=oldAllocation>0?newAllocation/160:-1;
        File.WriteAllText(Output+"/"+prefix+"压力测试汇总.json",JsonUtility.ToJson(summary,true));Debug.Log("[DoorLowComputeCheck] "+JsonUtility.ToJson(summary));
    }
    public static void BuildRelease()
    {
        var s=JsonUtility.FromJson<Summary>(File.ReadAllText(Output+"/预留测试_压力测试汇总.json"));
        if(!s.coreChecksPassed||s.observedAffinity!="1"||s.optimizedWrong>s.baselineWrong||s.optimizedFalsePositive>s.baselineFalsePositive||s.pairedNewErrorMedian>s.pairedOldErrorMedian*.8||s.pairedNewErrorP95>s.pairedOldErrorP95*.8||s.highResolutionOptimizedAccepted<s.highResolutionBaselineAccepted*.9||s.speedup<2)throw new Exception("predefined low-compute release conditions NOT passed");
        File.WriteAllText(Output+"/发布条件检查.txt","PASS: original 20 checks; no increased >6deg mistakes or negative false positives; paired median and P95 improved >=20%; high-resolution coverage >=90% of baseline; verified single CPU; median speedup >=2. PC/synthetic only, no headset or physical accuracy claim.");
        BuildPicoApk.BuildSeparateTrial();
    }
}
