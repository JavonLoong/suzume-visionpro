using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;
using UnityEditor;

public static class AnchoredDoorAngleCheck
{
    [Serializable] public class FixtureSet{public Fixture[] fixtures;}
    [Serializable] public class Fixture
    {
        public string name,expectedReason;
        public float[] top,bottom,zero,quarter,matrix,points;
        public double[] intrinsic;
        public bool[] visible;
        public bool expectedAvailable;
        public double focalBound,expectedAngle,trueAngle;
    }
    static readonly List<string> checks=new List<string>();
    static void Check(bool good,string name){if(!good)throw new Exception(name);checks.Add("PASS "+name);}
    static Vector3 V(float[] p){return new Vector3(p[0],p[1],p[2]);}
    static double Difference(double a,double b){double d=(a-b)%360;return Math.Abs(d>180?d-360:d< -180?d+360:d);}
    static void Inputs(Fixture f,out AnchoredDoorAngleSolver.Anchor anchor,out Vector2[] points,out AnchoredDoorAngleSolver.Camera camera)
    {
        if(!AnchoredDoorAngleSolver.Anchor.TryCreate(V(f.top),V(f.bottom),V(f.zero),V(f.quarter),"fixture",out anchor))throw new Exception("invalid fixture anchor "+f.name);
        points=new Vector2[4];for(int i=0;i<4;i++)points[i]=new Vector2(f.points[2*i],f.points[2*i+1]);
        Matrix4x4 m=new Matrix4x4();for(int i=0;i<4;i++)for(int j=0;j<4;j++)m[i,j]=f.matrix[4*i+j];
        camera=new AnchoredDoorAngleSolver.Camera{Width=960,Height=540,Fx=f.intrinsic[0],Fy=f.intrinsic[1],Cx=f.intrinsic[2],Cy=f.intrinsic[3],
            ImageTime=1,PoseTime=1,PoseValid=true,WorldToCamera=m};
    }
    static void GeometryChecks()
    {
        var opening=new[]{new Vector3(0,-.109f,0),new Vector3(.0485f,-.109f,0),new Vector3(0,0,0),new Vector3(.0485f,0,0)};
        var c=new AnchoredDoorAngleSolver.Camera{Width=960,Height=540,Fx=700,Fy=700,Cx=480,Cy=270,ImageTime=1,PoseTime=1,PoseValid=true,
            WorldToCamera=Matrix4x4.TRS(new Vector3(-.02f,.025f,.3f),Quaternion.Euler(-20,20,0),Vector3.one)};
        var w=new AnchoredDoorAngleSolver.Workspace();var vis=new[]{true,true,true,true};
        foreach(bool left in new[]{true,false})foreach(bool toward in new[]{true,false})
        {
            var p0=PhysicalDoorLeafGeometry.Vertices(opening,0,left,toward,0,0);
            var p90=PhysicalDoorLeafGeometry.Vertices(opening,90,left,toward,0,0);
            int ht=left?2:3,hb=left?0:1,ft=left?3:2,fb=left?1:0;
            Check(AnchoredDoorAngleSolver.Anchor.TryCreate(p0[ht],p0[hb],p0[ft],p90[ft],"render",out var a),"renderer hinge handedness "+left+" "+toward);
            int accepted=0;
            foreach(float angle in new[]{0f,23f,60f,100f,179f,270f,359f})
            {
                var world=PhysicalDoorLeafGeometry.Vertices(opening,angle,left,toward,0,0);var q=new Vector2[4];int[] order={ht,ft,fb,hb};
                for(int j=0;j<4;j++){var pc=c.WorldToCamera.MultiplyPoint3x4(world[order[j]]);q[j]=new Vector2((float)(c.Fx*pc.x/pc.z+c.Cx),(float)(c.Cy-c.Fy*pc.y/pc.z));}
                var r=AnchoredDoorAngleSolver.Solve(a,q,vis,c,"render",w,focalRelativeError:0);
                if(r.Available){accepted++;Check(Difference(r.AngleDegrees,angle)<.03,"renderer positive angle "+left+" "+toward+" "+angle);}
                else Check(double.IsNaN(r.AngleDegrees),"ambiguous renderer view has no invented angle");
            }
            Check(accepted>=2,"renderer convention has accepted observations "+left+" "+toward);
        }
    }
    public static void Run()
    {
        checks.Clear();string dir=Environment.GetEnvironmentVariable("SUZUME_ANCHOR_CHECK_OUTPUT");
        if(string.IsNullOrEmpty(dir))throw new Exception("Set SUZUME_ANCHOR_CHECK_OUTPUT outside the old virtual C folder.");
        Directory.CreateDirectory(dir);
        var input=JsonUtility.FromJson<FixtureSet>(File.ReadAllText(Path.Combine(dir,"Unity角度交叉验证输入.json")));
        var w=new AnchoredDoorAngleSolver.Workspace();Fixture acceptedFixture=null;int accepted=0,over5=0;double maxDifference=0,maxTruthError=0;
        var accuracyFailures=new List<string>();
        foreach(var f in input.fixtures)
        {
            Inputs(f,out var a,out var q,out var c);
            var r=AnchoredDoorAngleSolver.Solve(a,q,f.visible,c,"fixture",w,focalRelativeError:f.focalBound);
            if(r.Available!=f.expectedAvailable||r.Reason!=f.expectedReason)throw new Exception("Python/C# decision mismatch "+f.name+" expected="+f.expectedReason+" actual="+r.Reason);
            if(r.Available)
            {
                double d=Difference(r.AngleDegrees,f.expectedAngle),truthError=Difference(r.AngleDegrees,f.trueAngle);maxDifference=Math.Max(maxDifference,d);maxTruthError=Math.Max(maxTruthError,truthError);
                if(truthError>5){over5++;accuracyFailures.Add(f.name+" true="+f.trueAngle.ToString("R")+" estimated="+r.AngleDegrees.ToString("R")+" error="+truthError.ToString("R"));}
                if(d>.02)throw new Exception("Python/C# angle mismatch "+f.name+" "+d);
                accepted++;if(acceptedFixture==null)acceptedFixture=f;
            }
            else if(!double.IsNaN(r.AngleDegrees))throw new Exception("Rejected observation fabricates angle "+f.name);
        }
        Check(accepted>0,"cross-language accepted observations "+accepted);
        // Parity passing is not an accuracy pass. Keep new held-out failures visible.
        File.WriteAllLines(Path.Combine(dir,"Unity超过5度_未通过样本.txt"),accuracyFailures);
        Inputs(acceptedFixture,out var anchor,out var points,out var camera);
        var visible=acceptedFixture.visible;
        Check(!AnchoredDoorAngleSolver.Solve(anchor,points,visible,camera,"old",w).Available,"old spatial anchor rejected");
        var bad=camera;bad.PoseTime=.9;Check(!AnchoredDoorAngleSolver.Solve(anchor,points,visible,bad,"fixture",w).Available,"exposure pose mismatch rejected");
        bad=camera;bad.PoseValid=false;Check(!AnchoredDoorAngleSolver.Solve(anchor,points,visible,bad,"fixture",w).Available,"invalid pose rejected");
        bad=camera;bad.Fx=double.NaN;Check(!AnchoredDoorAngleSolver.Solve(anchor,points,visible,bad,"fixture",w).Available,"nonfinite intrinsics rejected");
        Check(!AnchoredDoorAngleSolver.Solve(anchor,points,new[]{true,false,false,true},camera,"fixture",w).Available,"hinge alone cannot report rotation");
        Check(!AnchoredDoorAngleSolver.Solve(anchor,points,new bool[4],camera,"fixture",w).Available,"hidden observations are not reused");
        Check(!AnchoredDoorAngleSolver.Solve(anchor,points,visible,camera,"fixture",w,focalRelativeError:double.NaN).Available,"invalid focal uncertainty rejected");
        Check(!AnchoredDoorAngleSolver.Solve(anchor,points,visible,camera,"fixture",w,maximumProfileSpan:double.NaN).Available,"invalid angular uncertainty rejected");
        GeometryChecks();
        // Same accepted observation, warmed core only; excludes camera/NN/rendering.
        for(int i=0;i<20;i++)AnchoredDoorAngleSolver.Solve(anchor,points,visible,camera,"fixture",w);
        var timings=new double[1000];var sw=new Stopwatch();
        for(int i=0;i<timings.Length;i++){sw.Restart();AnchoredDoorAngleSolver.Solve(anchor,points,visible,camera,"fixture",w);sw.Stop();timings[i]=sw.Elapsed.TotalMilliseconds;}
        Array.Sort(timings);
        File.WriteAllLines(Path.Combine(dir,"Unity候选模块检查.txt"),checks);
        string summary="fixtures="+input.fixtures.Length+"\naccepted="+accepted+"\npython_csharp_max_difference_deg="+maxDifference.ToString("R")+
            "\nsynthetic_max_error_deg="+maxTruthError.ToString("R")+"\naccepted_errors_over_5deg="+over5+"\nsynthetic_5deg_accuracy_pass="+(over5==0).ToString().ToLowerInvariant()+"\ncore_checks="+checks.Count+"\ndesktop_solver_median_ms="+timings[500].ToString("R")+
            "\ndesktop_solver_p95_ms="+timings[950].ToString("R")+"\nphysical_accuracy_verified=false\npico_latency_verified=false\nruntime_activated=false\n";
        File.WriteAllText(Path.Combine(dir,"Unity候选模块汇总.txt"),summary);
        UnityEngine.Debug.Log("[AnchoredDoorAngleCheck] PASS\n"+summary);
    }
    public static void RunWithVisualRegression()
    {
        Run();string dir=Environment.GetEnvironmentVariable("SUZUME_ANCHOR_CHECK_OUTPUT");
        DoorVisualReleaseCheck.Out=Path.Combine(dir,"现有视觉渲染回归");Directory.CreateDirectory(DoorVisualReleaseCheck.Out);
        foreach(string method in new[]{"ImageChecks","FusionChecks","RenderChecks"})
            typeof(DoorVisualReleaseCheck).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        var previous=(List<string>)typeof(DoorVisualReleaseCheck).GetField("checks",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
        File.WriteAllLines(Path.Combine(DoorVisualReleaseCheck.Out,"检查记录.txt"),previous);
        UnityEngine.Debug.Log("[AnchoredDoorAngleCheck] existing image/render regression count="+previous.Count+". No hardware commands.");
    }
}
