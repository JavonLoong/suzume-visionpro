using System;
using System.Collections.Generic;
using UnityEngine;

// Offline-validated candidate core. Not activated by this class; no servo access.
// Fits the CURRENT angle and velocity to 3..7 real image observations, <=0.2 s.
// Missing current corners invalidate the result; never extrapolates after loss.
public static class WindowedDoorAngleSolver
{
    public struct Observation
    {
        public AnchoredDoorAngleSolver.Camera Camera;
        public Vector2[] Points;
        public bool[] Visible;
        public string AnchorRevision;
    }
    public struct Result
    {
        public bool Available;
        public string Reason;
        public double AngleDegrees,VelocityDegreesPerSecond,ResidualPixels,CurrentResidualPixels,MaximumAngleDeviation;
        public double ImageTime,WindowSeconds;
    }
    internal struct Prepared
    {
        public Vector3 Top,Bottom,Zero,Quarter;
        public double Fx,Fy,Cx,Cy,Dt,Hx0,Hy0,Hx1,Hy1,Qx0,Qy0,Qx1,Qy1,FreeX0,FreeY0,FreeX1,FreeY1;
    }
    internal struct Candidate{public double Angle,Velocity,Cost;}
    public sealed class Workspace
    {
        internal Prepared[] Frames=new Prepared[7];
        internal double[] Coarse=new double[1560],RowMinimum=new double[120];
        internal int[] BestSpeed=new int[120];
        internal List<Candidate> Fine=new List<Candidate>(10000);
        internal double A,B,Tx,Ty;
    }
    static bool Finite(double v){return !double.IsNaN(v)&&!double.IsInfinity(v);}
    static Result Reject(string reason){return new Result{Available=false,Reason=reason,AngleDegrees=double.NaN};}
    static double Wrap(double x){x%=360;return x<0?x+360:x;}
    static double Offset(double a,double b){return Wrap(a-b+180)-180;}
    static double Distance(double x,double y){return Math.Sqrt(x*x+y*y);}
    static bool Rigid(Matrix4x4 m)
    {
        for(int i=0;i<16;i++)if(!Finite(m[i]))return false;
        if(Math.Abs(m.m30)>1e-6||Math.Abs(m.m31)>1e-6||Math.Abs(m.m32)>1e-6||Math.Abs(m.m33-1)>1e-6)return false;
        for(int i=0;i<3;i++)for(int j=0;j<3;j++)
        {double dot=0;for(int k=0;k<3;k++)dot+=(double)m[i,k]*m[j,k];if(Math.Abs(dot-(i==j?1:0))>1e-4)return false;}
        return Math.Abs(m.determinant-1)<1e-4;
    }
    static Vector3 CameraVector(Matrix4x4 m,Vector3 p,bool direction)
    {var c=direction?m.MultiplyVector(p):m.MultiplyPoint3x4(p);return new Vector3(c.x,-c.y,c.z);}
    static double Evaluate(Workspace w,int count,double theta,double velocity,out double currentRms,out double currentMax)
    {
        double total=0;currentRms=currentMax=double.PositiveInfinity;
        for(int i=0;i<count;i++)
        {
            var f=w.Frames[i];double r=(theta+velocity*f.Dt)*Math.PI/180,c=Math.Cos(r),s=Math.Sin(r),sum=0,mx=0;
            for(int j=0;j<2;j++)
            {
                Vector3 h=j==0?f.Top:f.Bottom;
                double z=h.z+f.Zero.z*c+f.Quarter.z*s;if(z<=0)return double.PositiveInfinity;
                double px=f.Fx*(h.x+f.Zero.x*c+f.Quarter.x*s)/z+f.Cx,py=f.Fy*(h.y+f.Zero.y*c+f.Quarter.y*s)/z+f.Cy;
                double dx=w.A*px-w.B*py+w.Tx-(j==0?f.FreeX0:f.FreeX1),dy=w.B*px+w.A*py+w.Ty-(j==0?f.FreeY0:f.FreeY1);
                double e=dx*dx+dy*dy;sum+=e;mx=Math.Max(mx,e);
            }
            total+=sum*.5;if(i==count-1){currentRms=Math.Sqrt(sum*.5);currentMax=Math.Sqrt(mx);}
        }
        return total/count;
    }
    public static Result Solve(AnchoredDoorAngleSolver.Anchor anchor,Observation[] frames,Workspace w,double pixelSigma=2,double maximumUncertainty=5)
    {
        if(anchor==null||frames==null||w==null)return Reject("missing_input");
        if(!Finite(pixelSigma)||pixelSigma<=0||!Finite(maximumUncertainty)||maximumUncertainty<=0)return Reject("invalid_solver_parameters");
        int n=frames.Length;if(n<3||n>7)return Reject("need_three_to_seven_current_frames");
        double now=frames[n-1].Camera.ImageTime,first=frames[0].Camera.ImageTime;
        if(!Finite(now)||!Finite(first)||now-first>.2)return Reject("invalid_or_stale_image_window");
        double pxMean=0,pyMean=0,qxMean=0,qyMean=0;
        for(int i=0;i<n;i++)
        {
            var o=frames[i];var c=o.Camera;
            if(!Finite(c.ImageTime)||(i>0&&(c.ImageTime<=frames[i-1].Camera.ImageTime||c.ImageTime-frames[i-1].Camera.ImageTime>.06)))return Reject("invalid_or_stale_image_window");
            if(!c.PoseValid||o.AnchorRevision!=anchor.Revision||!Finite(c.PoseTime)||Math.Abs(c.ImageTime-c.PoseTime)>.02)return Reject("invalid_exposure_pose_or_anchor");
            if(o.Points==null||o.Visible==null||o.Points.Length!=4||o.Visible.Length!=4)return Reject("window_requires_current_full_leaf");
            for(int j=0;j<4;j++)if(!o.Visible[j])return Reject("window_requires_current_full_leaf");
            if(!Finite(c.Fx)||!Finite(c.Fy)||!Finite(c.Cx)||!Finite(c.Cy)||c.Fx<=0||c.Fy<=0)return Reject("invalid_intrinsics");
            if(!Rigid(c.WorldToCamera))return Reject("invalid_camera_rotation");
            if(c.Width<=0||c.Height<=0)return Reject("invalid_image_size");
            for(int j=0;j<4;j++)
            {
                var q=o.Points[j];if(!Finite(q.x)||!Finite(q.y))return Reject("invalid_numeric_input");
                if(q.x<0||q.y<0||q.x>=c.Width||q.y>=c.Height)return Reject("current_corner_outside_image");
            }
            var f=new Prepared{Top=CameraVector(c.WorldToCamera,anchor.Top,false),Bottom=CameraVector(c.WorldToCamera,anchor.Bottom,false),
                Zero=CameraVector(c.WorldToCamera,anchor.ZeroOffset,true),Quarter=CameraVector(c.WorldToCamera,anchor.QuarterOffset,true),
                Fx=c.Fx,Fy=c.Fy,Cx=c.Cx,Cy=c.Cy,Dt=c.ImageTime-now,Qx0=o.Points[0].x,Qy0=o.Points[0].y,Qx1=o.Points[3].x,Qy1=o.Points[3].y,
                FreeX0=o.Points[1].x,FreeY0=o.Points[1].y,FreeX1=o.Points[2].x,FreeY1=o.Points[2].y};
            if(f.Top.z<=0||f.Bottom.z<=0)return Reject("hinge_behind_camera");
            f.Hx0=c.Fx*f.Top.x/f.Top.z+c.Cx;f.Hy0=c.Fy*f.Top.y/f.Top.z+c.Cy;
            f.Hx1=c.Fx*f.Bottom.x/f.Bottom.z+c.Cx;f.Hy1=c.Fy*f.Bottom.y/f.Bottom.z+c.Cy;
            double length=Distance(f.Hx1-f.Hx0,f.Hy1-f.Hy0),observedLength=Distance(f.Qx1-f.Qx0,f.Qy1-f.Qy0);
            if(Math.Min(length,observedLength)<50)return Reject("hinge_too_short_in_image");
            if(Math.Max(Distance(f.Hx0-f.Qx0,f.Hy0-f.Qy0),Distance(f.Hx1-f.Qx1,f.Hy1-f.Qy1))>Math.Max(8,.08*length))return Reject("hinge_inconsistent_with_fixed_anchor");
            pxMean+=f.Hx0+f.Hx1;pyMean+=f.Hy0+f.Hy1;qxMean+=f.Qx0+f.Qx1;qyMean+=f.Qy0+f.Qy1;w.Frames[i]=f;
        }
        pxMean/=2*n;pyMean/=2*n;qxMean/=2*n;qyMean/=2*n;
        double real=0,imaginary=0,denominator=0;
        for(int i=0;i<n;i++)for(int j=0;j<2;j++)
        {
            var f=w.Frames[i];double px=(j==0?f.Hx0:f.Hx1)-pxMean,py=(j==0?f.Hy0:f.Hy1)-pyMean,
                qx=(j==0?f.Qx0:f.Qx1)-qxMean,qy=(j==0?f.Qy0:f.Qy1)-qyMean;
            real+=qx*px+qy*py;imaginary+=qy*px-qx*py;denominator+=px*px+py*py;
        }
        w.A=real/denominator;w.B=imaginary/denominator;
        double scale=Distance(w.A,w.B),rotation=Math.Atan2(w.B,w.A)*180/Math.PI;
        if(Math.Abs(scale-1)>.08||Math.Abs(rotation)>3)return Reject("shared_hinge_correction_too_large");
        w.Tx=qxMean-w.A*pxMean+w.B*pyMean;w.Ty=qyMean-w.B*pxMean-w.A*pyMean;
        for(int i=0;i<n;i++)for(int j=0;j<2;j++)
        {
            var f=w.Frames[i];double x=j==0?f.Hx0:f.Hx1,y=j==0?f.Hy0:f.Hy1,
                dx=w.A*x-w.B*y+w.Tx-(j==0?f.Qx0:f.Qx1),dy=w.B*x+w.A*y+w.Ty-(j==0?f.Qy0:f.Qy1);
            if(Distance(dx,dy)>Math.Max(8,4*pixelSigma))return Reject("hinges_do_not_share_image_correction");
        }
        for(int t=0;t<120;t++)
        {
            double best=double.PositiveInfinity;int speed=0;
            for(int v=0;v<13;v++)
            {double cost=Evaluate(w,n,t*3,-360+60*v,out _,out _);w.Coarse[t*13+v]=cost;if(cost<best){best=cost;speed=v;}}
            w.RowMinimum[t]=best;w.BestSpeed[t]=speed;
        }
        w.Fine.Clear();double bestCost=double.PositiveInfinity,bestAngle=double.NaN,bestVelocity=0;
        for(int t=0;t<120;t++)if(Finite(w.RowMinimum[t])&&w.RowMinimum[t]<=w.RowMinimum[(t+119)%120]&&w.RowMinimum[t]<=w.RowMinimum[(t+1)%120])
        {
            double speed=-360+60*w.BestSpeed[t],lo=Math.Max(-360,speed-60),hi=Math.Min(360,speed+60);
            for(int ti=0;ti<25;ti++)for(double v=lo;v<=hi;v+=5)
            {
                double angle=Wrap(t*3-3+ti*.25),cost=Evaluate(w,n,angle,v,out _,out _);
                w.Fine.Add(new Candidate{Angle=angle,Velocity=v,Cost=cost});
                if(cost<bestCost){bestCost=cost;bestAngle=angle;bestVelocity=v;}
            }
        }
        if(w.Fine.Count==0||!Finite(bestCost))return Reject("no_finite_visual_fit");
        Evaluate(w,n,bestAngle,bestVelocity,out double currentRms,out double currentMax);
        double rms=Math.Sqrt(bestCost);
        if(rms>Math.Max(4,3*pixelSigma)||currentRms>Math.Max(6,4*pixelSigma)||currentMax>Math.Max(8,5*pixelSigma))return Reject("images_do_not_fit_short_motion_window");
        if(Math.Abs(bestVelocity)>=355)return Reject("motion_at_search_boundary");
        double threshold=bestCost+9*Math.Pow(1.25*pixelSigma,2)/(2*n),uncertainty=0;
        foreach(var candidate in w.Fine)if(candidate.Cost<=threshold)uncertainty=Math.Max(uncertainty,Math.Abs(Offset(candidate.Angle,bestAngle)));
        for(int t=0;t<120;t++)for(int v=0;v<13;v++)if(w.Coarse[t*13+v]<=threshold)uncertainty=Math.Max(uncertainty,Math.Abs(Offset(t*3,bestAngle)));
        uncertainty+=.125;if(uncertainty>maximumUncertainty)return Reject("multiple_angles_fit_image_window");
        return new Result{Available=true,Reason="short_window_visual_motion_fit",AngleDegrees=bestAngle,VelocityDegreesPerSecond=bestVelocity,
            ResidualPixels=rms,CurrentResidualPixels=currentRms,MaximumAngleDeviation=uncertainty,ImageTime=now,WindowSeconds=now-first};
    }
}
