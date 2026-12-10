using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Collections.Generic;
using UnityEngine;
public static class WindowedDoorAngleCheck
{
    [Serializable] public class Frame{public float[] points,matrix;public double[] intrinsics;public double time;}
    [Serializable] public class Fixture
    {
        public string name,expectedReason;
        public float[] top,bottom,zero,quarter;
        public Frame[] frames;
        public bool expectedAvailable;
        public double expectedAngle,trueAngle;
    }
    [Serializable] public class FixtureSet{public Fixture[] fixtures;}
    static readonly List<string> Checks=new List<string>();
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);Checks.Add("PASS "+label);}
    static Vector3 V(float[] x){return new Vector3(x[0],x[1],x[2]);}
    static double Difference(double x,double y){double d=(x-y)%360;return Math.Abs(d>180?d-360:d< -180?d+360:d);}
    static void Inputs(Fixture f,out AnchoredDoorAngleSolver.Anchor anchor,out WindowedDoorAngleSolver.Observation[] frames)
    {
        if(!AnchoredDoorAngleSolver.Anchor.TryCreate(V(f.top),V(f.bottom),V(f.zero),V(f.quarter),"window",out anchor))throw new Exception("fixture anchor invalid");
        frames=new WindowedDoorAngleSolver.Observation[f.frames.Length];
        for(int i=0;i<frames.Length;i++)
        {
            var s=f.frames[i];var q=new Vector2[4];for(int j=0;j<4;j++)q[j]=new Vector2(s.points[j*2],s.points[j*2+1]);
            Matrix4x4 m=new Matrix4x4();for(int r=0;r<4;r++)for(int c=0;c<4;c++)m[r,c]=s.matrix[r*4+c];
            frames[i]=new WindowedDoorAngleSolver.Observation{AnchorRevision="window",Points=q,Visible=new[]{true,true,true,true},
                Camera=new AnchoredDoorAngleSolver.Camera{Width=960,Height=540,Fx=s.intrinsics[0],Fy=s.intrinsics[1],Cx=s.intrinsics[2],Cy=s.intrinsics[3],
                    WorldToCamera=m,PoseValid=true,ImageTime=s.time,PoseTime=s.time}};
        }
    }
    public static void Run()
    {
        Checks.Clear();string dir=Environment.GetEnvironmentVariable("SUZUME_WINDOW_CHECK_OUTPUT");if(string.IsNullOrEmpty(dir))throw new Exception("Output directory required");
        var data=JsonUtility.FromJson<FixtureSet>(File.ReadAllText(Path.Combine(dir,"Unity短窗口对照输入.json")));
        var w=new WindowedDoorAngleSolver.Workspace();double maxDifference=0,maxTruthError=0;int accepted=0,over5=0;Fixture usable=null;var failures=new List<string>();
        foreach(var f in data.fixtures)
        {
            Inputs(f,out var anchor,out var frames);var result=WindowedDoorAngleSolver.Solve(anchor,frames,w);
            if(result.Available!=f.expectedAvailable||result.Reason!=f.expectedReason)throw new Exception("decision differs "+f.name+" expected="+f.expectedReason+" actual="+result.Reason);
            if(result.Available)
            {
                double error=Difference(result.AngleDegrees,f.expectedAngle);maxDifference=Math.Max(error,maxDifference);
                if(error>.02)throw new Exception("angle differs "+f.name+" "+error);
                double truth=Difference(result.AngleDegrees,f.trueAngle);maxTruthError=Math.Max(maxTruthError,truth);if(truth>5){over5++;failures.Add(f.name+" error="+truth.ToString("R"));}
                accepted++;if(usable==null)usable=f;
            }
            else if(!double.IsNaN(result.AngleDegrees))throw new Exception("rejected result invented angle "+f.name);
        }
        Check(accepted>0,"Python and C# agree on all "+data.fixtures.Length+" sampled sequences including known precision failures");
        foreach(string mode in new[]{"current_hidden","stale_pose","invalid_pose","wrong_anchor","duplicate_time","bad_intrinsics","current_outlier","only_two_frames","nan_noise"})
        {
            Inputs(usable,out var a,out var f);int n=f.Length-1;double sigma=2;
            if(mode=="current_hidden")f[n].Visible[2]=false;
            if(mode=="stale_pose"){var c=f[n].Camera;c.PoseTime-=.1;f[n].Camera=c;}
            if(mode=="invalid_pose"){var c=f[n].Camera;c.PoseValid=false;f[n].Camera=c;}
            if(mode=="wrong_anchor")f[n].AnchorRevision="old";
            if(mode=="duplicate_time"){var c=f[n].Camera;c.ImageTime=f[n-1].Camera.ImageTime;f[n].Camera=c;}
            if(mode=="bad_intrinsics"){var c=f[n].Camera;c.Fx=0;f[n].Camera=c;}
            if(mode=="current_outlier")f[n].Points[1]+=new Vector2(40,0);
            if(mode=="only_two_frames")f=new[]{f[n-1],f[n]};
            if(mode=="nan_noise")sigma=double.NaN;
            Check(!WindowedDoorAngleSolver.Solve(a,f,w,pixelSigma:sigma).Available,mode+" rejected without reusing old angle");
        }
        Inputs(usable,out var benchmarkAnchor,out var benchmarkFrames);var sw=new Stopwatch();var timing=new double[300];
        for(int i=0;i<20;i++)WindowedDoorAngleSolver.Solve(benchmarkAnchor,benchmarkFrames,w);
        for(int i=0;i<timing.Length;i++){sw.Restart();WindowedDoorAngleSolver.Solve(benchmarkAnchor,benchmarkFrames,w);sw.Stop();timing[i]=sw.Elapsed.TotalMilliseconds;}
        Array.Sort(timing);
        string report="fixtures="+data.fixtures.Length+"\naccepted="+accepted+"\npython_csharp_max_difference_deg="+maxDifference.ToString("R")+
            "\nsampled_max_truth_error_deg="+maxTruthError.ToString("R")+"\nknown_errors_over_5deg="+over5+"\nchecks="+Checks.Count+
            "\ndesktop_median_ms="+timing[150].ToString("R")+"\ndesktop_p95_ms="+timing[285].ToString("R")+
            "\nphysical_accuracy_verified=false\npico_fps_verified=false\nruntime_activated=false\n";
        File.WriteAllText(Path.Combine(dir,"Unity短窗口核对汇总.txt"),report);File.WriteAllLines(Path.Combine(dir,"Unity短窗口检查.txt"),Checks);
        File.WriteAllLines(Path.Combine(dir,"Unity短窗口_已知未达5度样本.txt"),failures);
        DoorVisualReleaseCheck.Out=Path.Combine(dir,"现有视觉渲染回归");Directory.CreateDirectory(DoorVisualReleaseCheck.Out);
        foreach(string method in new[]{"ImageChecks","FusionChecks","RenderChecks"})typeof(DoorVisualReleaseCheck).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        var old=(List<string>)typeof(DoorVisualReleaseCheck).GetField("checks",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
        File.WriteAllLines(Path.Combine(DoorVisualReleaseCheck.Out,"检查记录.txt"),old);
        UnityEngine.Debug.Log("[WindowedDoorAngleCheck] PASS comparison and guards. Accuracy failures retained.\n"+report+"existing_visual_checks="+old.Count);
    }
}
