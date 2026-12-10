using System;
using UnityEngine;

// Candidate only, not attached to the runtime flow. Points must follow the observed
// perimeter. PixelBound must cover both anchor-projection and observed-corner errors.
// A unique correspondence does not certify calibration or the door angle.
public static class AnchoredDoorCornerOrder
{
    public struct Result
    {
        public bool Available;
        public string Reason;
        public int MatchingOrders,FirstIndex,Step;
        public double MaximumHingeErrorPixels;
    }
    static bool Finite(double v)=>!double.IsNaN(v)&&!double.IsInfinity(v);
    static bool Finite(Vector2 p)=>Finite(p.x)&&Finite(p.y);
    static double Squared(Vector2 a,Vector2 b){double x=(double)a.x-b.x,y=(double)a.y-b.y;return x*x+y*y;}
    static Result Reject(string reason,int count=0)=>new Result{Reason=reason,MatchingOrders=count,MaximumHingeErrorPixels=double.NaN};
    public static Result Resolve(Vector2[] points,Vector2 hingeTop,Vector2 hingeBottom,double pixelBound,bool anchorCurrent,Vector2[] ordered)
    {
        if(!anchorCurrent)return Reject("anchor_not_current");
        if(points==null||points.Length!=4||ordered==null||ordered.Length!=4)return Reject("invalid_shape");
        if(!Finite(pixelBound)||pixelBound<=0||!Finite(hingeTop)||!Finite(hingeBottom))return Reject("invalid_values");
        for(int i=0;i<4;i++)if(!Finite(points[i]))return Reject("invalid_values");
        int sign=0;
        for(int i=0;i<4;i++)
        {
            var a=points[i];var b=points[(i+1)%4];var c=points[(i+2)%4];
            double cross=((double)b.x-a.x)*((double)c.y-b.y)-((double)b.y-a.y)*((double)c.x-b.x);
            int current=cross>1e-5?1:cross< -1e-5?-1:0;
            if(current==0||(sign!=0&&current!=sign))return Reject("not_a_convex_perimeter");sign=current;
        }
        if(Squared(hingeTop,hingeBottom)<=4*pixelBound*pixelBound)return Reject("hinge_endpoints_indistinguishable");
        int count=0,first=0,step=1;double maximum=0,boundSquared=pixelBound*pixelBound;
        for(int direction=-1;direction<=1;direction+=2)for(int start=0;start<4;start++)
        {
            double error=Math.Max(Squared(points[start],hingeTop),Squared(points[(start+3*direction+8)%4],hingeBottom));
            if(error<=boundSquared){count++;first=start;step=direction;maximum=error;}
        }
        if(count!=1)return Reject(count==0?"no_hinge_match":"multiple_hinge_matches",count);
        // Read into temporaries so using the same input/output array cannot change later reads.
        Vector2 p0=points[first],p1=points[(first+step+8)%4],p2=points[(first+2*step+8)%4],p3=points[(first+3*step+8)%4];
        ordered[0]=p0;ordered[1]=p1;ordered[2]=p2;ordered[3]=p3;
        return new Result{Available=true,Reason="unique_current_anchor_match",MatchingOrders=1,FirstIndex=first,Step=step,MaximumHingeErrorPixels=Math.Sqrt(maximum)};
    }
}
