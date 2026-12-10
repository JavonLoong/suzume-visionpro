using System;
using UnityEngine;

// Candidate measurement core only. No MonoBehaviour, servo commands, stored angles,
// temporal interpolation, frame-beam requirement, or automatic runtime activation.
// Corners: hinge top, free top, free bottom, hinge bottom. World units are metres.
// Camera coordinates are Unity x-right/y-up/z-forward; image y increases downwards.
public static class AnchoredDoorAngleSolver
{
    const int Samples=720;
    static readonly double[] Cos=new double[Samples], Sin=new double[Samples];
    static AnchoredDoorAngleSolver()
    {for(int i=0;i<Samples;i++){double r=i*Math.PI/360;Cos[i]=Math.Cos(r);Sin[i]=Math.Sin(r);}}

    public sealed class Anchor
    {
        public readonly Vector3 Top,Bottom,ZeroOffset,QuarterOffset;
        public readonly string Revision;
        Anchor(Vector3 top,Vector3 bottom,Vector3 zero,Vector3 quarter,string revision)
        {Top=top;Bottom=bottom;ZeroOffset=zero;QuarterOffset=quarter;Revision=revision;}
        // The observed/reference pose is zero, not a claim that the door is closed.
        // Quarter point explicitly specifies positive rotation, avoiding handedness
        // assumptions between camera, renderer, Python and left/right door hinges.
        public static bool TryCreate(Vector3 top,Vector3 bottom,Vector3 freeAtZero,
            Vector3 freeAtQuarter,string revision,out Anchor anchor)
        {
            anchor=null;
            if(!Finite(top)||!Finite(bottom)||!Finite(freeAtZero)||!Finite(freeAtQuarter)||string.IsNullOrEmpty(revision))return false;
            Vector3 axis=bottom-top,zero=freeAtZero-top,quarter=freeAtQuarter-top;
            double height=axis.magnitude,width=zero.magnitude;
            if(height<1e-8||width<1e-8)return false;
            axis.Normalize();
            if(Math.Abs(quarter.magnitude-width)>width*.001||Math.Abs(Vector3.Dot(zero,quarter))>width*width*.001||
                Math.Abs(Vector3.Dot(axis,zero))>width*.001||Math.Abs(Vector3.Dot(axis,quarter))>width*.001)return false;
            anchor=new Anchor(top,bottom,zero,quarter,revision);return true;
        }
    }

    public struct Camera
    {
        public int Width,Height;
        public double Fx,Fy,Cx,Cy,ImageTime,PoseTime;
        public Matrix4x4 WorldToCamera;
        public bool PoseValid;
    }
    public struct Result
    {
        public bool Available;
        public string Reason;
        // NaN whenever unavailable. Consumers must check Available.
        public double AngleDegrees,CandidateAngleDegrees,ResidualPixels,ProfileSpanDegrees;
        public double ImageTime,FocalRelativeErrorBound;
    }
    public sealed class Workspace
    {
        internal readonly double[] Costs=new double[Samples], MaxErrors=new double[Samples],FocalCosts=new double[Samples];
        internal readonly double[] Px=new double[4],Py=new double[4];
    }
    static bool Finite(double n){return !double.IsNaN(n)&&!double.IsInfinity(n);}
    static bool Finite(Vector3 p){return Finite(p.x)&&Finite(p.y)&&Finite(p.z);}
    static Result Reject(string reason,double candidate=double.NaN,double residual=double.NaN,double span=double.NaN)
    {return new Result{Available=false,Reason=reason,AngleDegrees=double.NaN,CandidateAngleDegrees=candidate,ResidualPixels=residual,ProfileSpanDegrees=span};}
    static double Wrap(double d){d%=360;if(d<0)d+=360;return d;}
    static double Offset(double a,double b){return Wrap(a-b+180)-180;}
    static bool Rigid(Matrix4x4 m)
    {
        for(int i=0;i<16;i++)if(!Finite(m[i]))return false;
        if(Math.Abs(m.m30)>1e-6||Math.Abs(m.m31)>1e-6||Math.Abs(m.m32)>1e-6||Math.Abs(m.m33-1)>1e-6)return false;
        for(int i=0;i<3;i++)for(int j=0;j<3;j++)
        {double dot=0;for(int k=0;k<3;k++)dot+=(double)m[i,k]*m[j,k];if(Math.Abs(dot-(i==j?1:0))>1e-4)return false;}
        return Math.Abs(m.determinant-1)<1e-4;
    }
    static bool Project(Camera c,Vector3 origin,Vector3 zero,Vector3 quarter,double cosine,double sine,bool moving,out double x,out double y)
    {
        double px=origin.x,py=origin.y,pz=origin.z;
        if(moving){px+=zero.x*cosine+quarter.x*sine;py+=zero.y*cosine+quarter.y*sine;pz+=zero.z*cosine+quarter.z*sine;}
        x=y=0;if(pz<=0)return false;
        x=c.Fx*px/pz+c.Cx;y=c.Cy-c.Fy*py/pz;return Finite(x)&&Finite(y);
    }
    static double Cost(Camera c,Vector3 top,Vector3 bottom,Vector3 zero,Vector3 quarter,
        Vector2[] points,bool[] visible,double cosine,double sine,Workspace w,double focalError,out double maximum,out double focalCost)
    {
        double sum=0,maxSquared=0,denominator=0,numerator=0;int count=0;
        for(int j=0;j<4;j++)if(visible[j])
        {
            if(!Project(c,j<2?top:bottom,zero,quarter,cosine,sine,j==1||j==2,out double x,out double y))
            {maximum=focalCost=double.PositiveInfinity;return double.PositiveInfinity;}
            double dx=x-points[j].x,dy=y-points[j].y,e=dx*dx+dy*dy;sum+=e;maxSquared=Math.Max(maxSquared,e);count++;
            w.Px[j]=x-c.Cx;w.Py[j]=y-c.Cy;
            denominator+=w.Px[j]*w.Px[j]+w.Py[j]*w.Py[j];
            numerator+=w.Px[j]*(points[j].x-c.Cx)+w.Py[j]*(points[j].y-c.Cy);
        }
        maximum=Math.Sqrt(maxSquared);focalCost=double.PositiveInfinity;
        if(focalError>0)
        {
            double scale=Math.Max(1/(1+focalError),Math.Min(1/(1-focalError),numerator/Math.Max(denominator,1e-12))),fs=0;
            for(int j=0;j<4;j++)if(visible[j])
            {double dx=w.Px[j]*scale-(points[j].x-c.Cx),dy=w.Py[j]*scale-(points[j].y-c.Cy);fs+=dx*dx+dy*dy;}
            focalCost=fs/count;
        }
        return sum/count;
    }

    // Caller supplies undistorted current-image points and exposure-time camera pose.
    // The uncertainty bound is a supplied assumption, not a calibration measurement.
    // Default 5% focal uncertainty is conservative and deliberately rejects many views.
    public static Result Solve(Anchor anchor,Vector2[] points,bool[] visible,Camera camera,string revision,Workspace workspace,
        double pixelSigma=2,double maximumProfileSpan=15,double focalRelativeError=.05)
    {
        if(anchor==null||workspace==null)return Reject("missing_anchor_or_workspace");
        if(!camera.PoseValid)return Reject("camera_pose_invalid");
        if(anchor.Revision!=revision)return Reject("anchor_revision_mismatch");
        if(!Finite(camera.ImageTime)||!Finite(camera.PoseTime)||Math.Abs(camera.ImageTime-camera.PoseTime)>.020)return Reject("camera_pose_not_at_image_time");
        if(points==null||visible==null||points.Length!=4||visible.Length!=4)return Reject("invalid_input_shape");
        if(!Finite(pixelSigma)||pixelSigma<=0)return Reject("invalid_pixel_error_scale");
        if(!Finite(focalRelativeError)||focalRelativeError<0||focalRelativeError>=.5)return Reject("invalid_focal_error_bound");
        if(!Finite(maximumProfileSpan)||maximumProfileSpan<=0||maximumProfileSpan>180)return Reject("invalid_angle_error_limit");
        if(!Finite(camera.Fx)||!Finite(camera.Fy)||!Finite(camera.Cx)||!Finite(camera.Cy)||camera.Fx<=0||camera.Fy<=0)return Reject("invalid_intrinsics");
        if(!Rigid(camera.WorldToCamera))return Reject("invalid_camera_rotation");
        if(camera.Width<=0||camera.Height<=0)return Reject("invalid_image_size");
        int count=0;
        for(int j=0;j<4;j++)if(visible[j])
        {
            if(!Finite(points[j].x)||!Finite(points[j].y))return Reject("nonfinite_input");
            if(points[j].x<0||points[j].x>=camera.Width||points[j].y<0||points[j].y>=camera.Height)return Reject("visible_point_outside_image");
            count++;
        }
        if(count<2)return Reject("too_few_observed_corners");
        if(!visible[1]&&!visible[2])return Reject("no_observed_moving_corner");
        var m=camera.WorldToCamera;
        Vector3 top=m.MultiplyPoint3x4(anchor.Top),bottom=m.MultiplyPoint3x4(anchor.Bottom),
            zero=m.MultiplyVector(anchor.ZeroOffset),quarter=m.MultiplyVector(anchor.QuarterOffset);
        for(int j=0;j<4;j+=3)if(visible[j])
        {
            if(!Project(camera,j==0?top:bottom,zero,quarter,1,0,false,out double x,out double y))return Reject("hinge_behind_camera");
            double dx=x-points[j].x,dy=y-points[j].y;
            if(Math.Sqrt(dx*dx+dy*dy)>Math.Max(4,3*pixelSigma))return Reject("observed_hinge_does_not_match_anchor");
        }
        double bestCost=double.PositiveInfinity;int index=0;
        for(int i=0;i<Samples;i++)
        {
            double cost=Cost(camera,top,bottom,zero,quarter,points,visible,Cos[i],Sin[i],workspace,focalRelativeError,out double mx,out double fc);
            workspace.Costs[i]=cost;workspace.MaxErrors[i]=mx;workspace.FocalCosts[i]=fc;
            if(cost<bestCost){bestCost=cost;index=i;}
        }
        if(!Finite(bestCost))return Reject("observations_behind_camera");
        double best=index*.5,left=workspace.Costs[(index+Samples-1)%Samples],right=workspace.Costs[(index+1)%Samples],den=left-2*bestCost+right;
        if(Finite(den)&&den>1e-12)best=Wrap(best+.5*Math.Max(-1,Math.Min(1,.5*(left-right)/den)));
        double r=best*Math.PI/180;
        double fit=Cost(camera,top,bottom,zero,quarter,points,visible,Math.Cos(r),Math.Sin(r),workspace,0,out double maxError,out _),rms=Math.Sqrt(fit);
        if(!Finite(fit)||rms>Math.Max(3,2*pixelSigma)||maxError>Math.Max(5,3*pixelSigma))return Reject("current_image_does_not_fit_fixed_leaf",best,rms);
        double threshold=Math.Min(bestCost,fit)+2*pixelSigma*pixelSigma,envelope=Math.Max(5,4*pixelSigma),lo=double.PositiveInfinity,hi=double.NegativeInfinity;
        for(int i=0;i<Samples;i++)if(workspace.Costs[i]<=threshold||workspace.MaxErrors[i]<=envelope||workspace.FocalCosts[i]<=envelope*envelope)
        {double d=Offset(i*.5,best);lo=Math.Min(lo,d);hi=Math.Max(hi,d);}
        double span=Finite(lo)&&Finite(hi)?Math.Round((hi-lo)*2)/2:0;
        if(span>maximumProfileSpan)return Reject("multiple_angles_fit_current_image",best,rms,span);
        return new Result{Available=true,Reason="fixed_anchor_current_visible_corners",AngleDegrees=best,CandidateAngleDegrees=best,
            ResidualPixels=rms,ProfileSpanDegrees=span,ImageTime=camera.ImageTime,FocalRelativeErrorBound=focalRelativeError};
    }
}
