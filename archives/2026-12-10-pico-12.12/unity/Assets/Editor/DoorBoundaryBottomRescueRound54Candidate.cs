using System;
using UnityEngine;

// Corroborates only a bottom edge rejected by the ordinary decoder. Both heads
// share one network; agreement is not an independent physical measurement.
public static class DoorBoundaryBottomRescueRound54Candidate
{
    const int W=DoorBoundaryMathRound54Candidate.Width,H=DoorBoundaryMathRound54Candidate.Height;
    [Serializable] public class Diagnostics
    {
        public bool applied;public string reason="weak_bottom_not_corroborated";
        public double agreementRows,shift;public double[] quarterSupport;
        public DoorBoundaryMathRound54Candidate.Edge region;
    }
    static float Probability(float x){x=Math.Max(-30,Math.Min(30,x));return 1f/(1f+(float)Math.Exp(-x));}
    static bool Valid(DoorBoundaryMathRound54Candidate.Edge e,double r,double confidence,double support)
    {
        return e!=null&&e.valid&&e.confidence>=confidence&&e.support>=support&&e.rms<=1.2&&
            !double.IsNaN(e.offsets[0])&&!double.IsNaN(e.offsets[1])&&Math.Max(Math.Abs(e.offsets[0]),Math.Abs(e.offsets[1]))<.9*r;
    }
    public static DoorBoundaryMathRound54Candidate.Edge FitRegion(float[] logits,DoorBoundaryMathRound54Candidate.Geometry g)
    {
        int n=H*W,start=2*n*2;var prefix=new float[n];var suffix=new float[n];var heat=new float[n];
        for(int x=0;x<W;x++)
        {
            float sumOutside=0,sumInside=0;
            for(int y=0;y<H;y++)
            {
                int i=y*W+x;float p=Math.Max(.00001f,Math.Min(.99999f,Probability(logits[start+i*2+1])));
                sumOutside+=(float)Math.Log(1f-p);prefix[i]=sumOutside;heat[i]=Probability(logits[start+i*2]);
                int j=(H-1-y)*W+x;float a=Math.Max(.00001f,Math.Min(.99999f,Probability(logits[start+j*2+1])));
                sumInside+=(float)Math.Log(a);suffix[j]=sumInside;
            }
        }
        var pseudo=new float[n*2];
        for(int x=0;x<W;x++)
        {
            int peak=3;float score=prefix[2*W+x]+suffix[3*W+x];
            for(int y=4;y<H-3;y++){float s=prefix[(y-1)*W+x]+suffix[y*W+x];if(s>score){score=s;peak=y;}}
            float evidence=score-Math.Max(prefix[(H-1)*W+x],suffix[x]);
            float left=logits[start+((peak-1)*W+x)*2+1],right=logits[start+(peak*W+x)*2+1];
            float fraction=Math.Abs(right-left)>1e-6f?-left/(right-left):.5f;fraction=Math.Max(0,Math.Min(1,fraction));
            float center=peak-1+fraction,confidence=(heat[(peak-1)*W+x]*(1-fraction)+heat[peak*W+x]*fraction)*Math.Max(0,Math.Min(1,evidence/12));
            for(int y=0;y<H;y++)
            {
                double d=(y-(double)center)/1.2,p=Math.Max(.00001,Math.Min(.99999,confidence*Math.Exp(-.5*d*d)));
                pseudo[(y*W+x)*2]=(float)Math.Log(p/(1-p));
            }
        }
        return DoorBoundaryMathRound54Candidate.Fit(pseudo,0,g);
    }
    static double[] QuarterSupport(float[] logits,DoorBoundaryMathRound54Candidate.Edge edge,double radius)
    {
        var counts=new double[4];int start=2*H*W*2;
        double a=(edge.offsets[0]+radius)/(2.25*radius)*(H-1),b=(edge.offsets[1]+radius)/(2.25*radius)*(H-1);
        for(int x=0;x<W;x++)
        {
            int peak=0;float center=Probability(logits[start+x*2]);
            for(int y=1;y<H;y++){float p=Probability(logits[start+(y*W+x)*2]);if(p>center){center=p;peak=y;}}
            float left=Probability(logits[start+(Math.Max(0,peak-1)*W+x)*2]),right=Probability(logits[start+(Math.Min(H-1,peak+1)*W+x)*2]);
            float den=left-2*center+right,delta=Math.Abs(den)>1e-6f?.5f*(left-right)/den:0;
            double y0=peak+(double)Math.Max(-.5f,Math.Min(.5f,delta)),t=(float)(.05+.90*x/(W-1)),line=a+t*(b-a);
            if(peak>2&&peak<H-3&&center>.1f&&Math.Abs(y0-line)<2)counts[x/24]++;
        }
        for(int i=0;i<4;i++)counts[i]/=24;return counts;
    }
    static double Cross(double ax,double ay,double bx,double by)=>ax*by-ay*bx;
    static bool Intersect(Vector2 a,Vector2 b,double x,double y,double xx,double yy,out Vector2 result)
    {
        var u=b-a;double vx=xx-x,vy=yy-y,det=Cross(u.x,u.y,vx,vy);result=default;
        if(Math.Abs(det)<1e-12)return false;double t=Cross(x-a.x,y-a.y,vx,vy)/det;
        result=new Vector2((float)(a.x+t*u.x),(float)(a.y+t*u.y));return true;
    }
    static double Area(Vector2[] q){double s=0;for(int k=0;k<4;k++){int j=(k+1)%4;s+=(double)q[k].x*q[j].y-(double)q[k].y*q[j].x;}return Math.Abs(s*.5);}
    static bool Convex(Vector2[] q){double sign=0;for(int k=0;k<4;k++){var a=q[(k+1)%4]-q[k];var b=q[(k+2)%4]-q[(k+1)%4];double c=Cross(a.x,a.y,b.x,b.y);if(c==0||sign*c<0)return false;sign=c;}return true;}
    public static Vector2[] Apply(float[] logits,Vector2[] q,Vector2[] baseline,DoorBoundaryMathRound54Candidate.Edge[] edges,bool accepted,int width,int height,out Diagnostics info)
    {
        info=new Diagnostics();if(accepted){info.reason="template_accepted";return baseline;}
        var g=DoorBoundaryMathRound54Candidate.MakeGeometry(q,2);double r=g.radius;
        if(Valid(edges[2],r,.35,.85)){info.reason="bottom_already_accepted";return baseline;}
        if(!Valid(edges[2],r,.70,.75))return baseline;
        foreach(int k in new[]{0,1,3})if(!Valid(edges[k],r,.65,.90)){info.reason="other_edges_uncertain";return baseline;}
        var region=FitRegion(logits,g);info.region=region;if(!Valid(region,r,.65,.75))return baseline;
        info.agreementRows=Math.Max(Math.Abs(edges[2].offsets[0]-region.offsets[0]),Math.Abs(edges[2].offsets[1]-region.offsets[1]))/(2.25*r/(H-1));
        if(info.agreementRows>1.5)return baseline;
        info.quarterSupport=QuarterSupport(logits,edges[2],r);
        // End support protects extrapolated corners; a local middle gap is allowed.
        if(Math.Min(info.quarterSupport[0],info.quarterSupport[3])<.50){info.reason="bottom_end_not_supported";return baseline;}
        double x=g.a.x+g.n.x*edges[2].offsets[0],y=g.a.y+g.n.y*edges[2].offsets[0];
        double xx=(float)(g.a.x+g.v.x)+g.n.x*edges[2].offsets[1],yy=(float)(g.a.y+g.v.y)+g.n.y*edges[2].offsets[1];
        var result=(Vector2[])baseline.Clone();
        if(!Intersect(baseline[1],baseline[2],x,y,xx,yy,out result[2])||!Intersect(baseline[3],baseline[0],x,y,xx,yy,out result[3])){info.reason="intersection_singular";return baseline;}
        double ratio=Area(result)/Math.Max(Area(baseline),1),faceWidth=Math.Min(Vector2.Distance(baseline[0],baseline[1]),Vector2.Distance(baseline[2],baseline[3]));
        info.reason="geometry_rejected";if(!Convex(result)||ratio<=.8||ratio>=1.2)return baseline;
        for(int k=0;k<4;k++)
        {
            if(float.IsNaN(result[k].x+result[k].y)||float.IsInfinity(result[k].x+result[k].y)||result[k].x<0||result[k].y<0||result[k].x>=width||result[k].y>=height)return baseline;
            info.shift=Math.Max(info.shift,Vector2.Distance(result[k],baseline[k]));
        }
        if(info.shift>Math.Max(8,.30*faceWidth))return baseline;
        info.applied=true;info.reason="corroborated_weak_bottom";return result;
    }
}
