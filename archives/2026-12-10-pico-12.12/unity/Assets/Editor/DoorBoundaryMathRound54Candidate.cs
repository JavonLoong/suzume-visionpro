using System;
using UnityEngine;

// Original P24 decode plus corroborated weak-bottom recovery; no labels, frame IDs, or servo operations.
public static class DoorBoundaryMathRound54Candidate
{
    public const int Width=96,Height=64;
    static readonly float[] T=MakeT();
    static float[] MakeT(){var a=new float[Width];for(int i=0;i<Width;i++)a[i]=(float)(.05+.90*i/(Width-1));return a;}
    public struct Geometry {public Vector2 a,v,n;public float radius;}
    [Serializable] public class Edge {public bool valid;public double confidence,support,rms;public double[] offsets=new double[2];}
    static float Length(Vector2 v)=>(float)Math.Sqrt(v.x*v.x+v.y*v.y);
    public static Geometry MakeGeometry(Vector2[] q,int k)
    {
        var v=q[(k+1)%4]-q[k];float length=Math.Max(Length(v),1),width=Math.Min(Length(q[1]-q[0]),Length(q[2]-q[3]));
        return new Geometry{a=q[k],v=v,n=new Vector2(-v.y/length,v.x/length),radius=Math.Max(7,Math.Min(90,width*.30f))};
    }
    static int Reflect(int x,int size){if(size<=1)return 0;int period=2*(size-1);x%=period;if(x<0)x+=period;return x<size?x:period-x;}
    public static void Prepare(byte[] rgba,int w,int h,Vector2[] q,float[] input)
    {
        if(w<=0||h<=0||rgba==null||(long)rgba.Length!=(long)w*h*4||q==null||q.Length!=4||input==null||input.Length!=4*Height*Width*6)throw new ArgumentException("invalid boundary input");
        for(int k=0;k<4;k++)if(float.IsNaN(q[k].x+q[k].y)||float.IsInfinity(q[k].x+q[k].y)||Length(q[(k+1)%4]-q[k])<1)throw new ArgumentException("invalid boundary quad");
        if(!Convex(q))throw new ArgumentException("nonconvex boundary quad");
        for(int k=0;k<4;k++)
        {
            var g=MakeGeometry(q,k);
            for(int y=0;y<Height;y++)
            {
                float offset=(float)(-g.radius+2.25*g.radius*y/(Height-1));
                for(int x=0;x<Width;x++)
                {
                    float bx=g.a.x+T[x]*g.v.x,by=g.a.y+T[x]*g.v.y;
                    float sx=bx+offset*g.n.x,sy=by+offset*g.n.y;
                    int ix=(int)Math.Round(sx*32f),iy=(int)Math.Round(sy*32f),fx=ix&31,fy=iy&31;ix>>=5;iy>>=5;
                    int x0,x1,y0,y1;if(ix>=0&&ix<w-1){x0=ix;x1=ix+1;}else{x0=Reflect(ix,w);x1=Reflect(ix+1,w);}if(iy>=0&&iy<h-1){y0=iy;y1=iy+1;}else{y0=Reflect(iy,h);y1=Reflect(iy+1,h);}
                    int a=(32-fx)*(32-fy),b=fx*(32-fy),c=(32-fx)*fy,d=fx*fy;
                    int p0=(y0*w+x0)*4,p1=(y0*w+x1)*4,p2=(y1*w+x0)*4,p3=(y1*w+x1)*4,at=((k*Height+y)*Width+x)*6;
                    for(int ch=0;ch<3;ch++){int rgb=2-ch;input[at+ch]=((rgba[p0+rgb]*a+rgba[p1+rgb]*b+rgba[p2+rgb]*c+rgba[p3+rgb]*d+512)>>10)/255f;}
                    input[at+3]=x*2f/(Width-1)-1;input[at+4]=y*2f/(Height-1)-1;input[at+5]=k%2==0?-1:1;
                }
            }
        }
    }
    static float Probability(float x){x=Math.Max(-30,Math.Min(30,x));return 1f/(1f+(float)Math.Exp(-x));}
    static double Median(double[] a,int count){Array.Sort(a,0,count);return count%2==1?a[count/2]:(a[count/2-1]+a[count/2])*.5;}
    public static Edge Fit(float[] logits,int k,Geometry g)
    {
        int start=k*Height*Width*2;
        var ys=new double[Width];var weights=new float[Width];var current=new double[Width];var residual=new double[Width];var centers=new float[Width];var eligible=new bool[Width];int count=0;
        for(int x=0;x<Width;x++)
        {
            int peak=0;float maximumLogit=logits[start+x*2],center=Probability(maximumLogit);
            // Probability is nondecreasing. Keep the first probability tie, including float saturation.
            // A NaN first value also keeps the original first-peak behavior.
            for(int y=1;y<Height;y++)
            {
                float value=logits[start+(y*Width+x)*2];
                if(value>maximumLogit){maximumLogit=value;float a=Probability(value);if(a>center){center=a;peak=y;}}
            }
            float left=Probability(logits[start+(Math.Max(0,peak-1)*Width+x)*2]),right=Probability(logits[start+(Math.Min(Height-1,peak+1)*Width+x)*2]),den=left-2*center+right;
            float delta=Math.Abs(den)>1e-6f?.5f*(left-right)/den:0;ys[x]=peak+(double)Math.Max(-.5f,Math.Min(.5f,delta));centers[x]=center;weights[x]=center*center;
            eligible[x]=peak>2&&peak<Height-3&&center>.1f;if(eligible[x])count++;
            float w=eligible[x]?weights[x]:0;float root=(float)Math.Sqrt(w);current[x]=(double)root*root;
        }
        var e=new Edge{rms=99};if(count<24)return e;
        double intercept=0,slope=0;
        for(int iteration=0;iteration<4;iteration++)
        {
            double sw=0,st=0,stt=0,sy=0,sty=0;
            for(int x=0;x<Width;x++){double w=current[x],t=T[x];sw+=w;st+=w*t;stt+=w*t*t;sy+=w*ys[x];sty+=w*t*ys[x];}
            double det=sw*stt-st*st;if(Math.Abs(det)<1e-12)return e;intercept=(sy*stt-st*sty)/det;slope=(sw*sty-st*sy)/det;
            for(int x=0;x<Width;x++){residual[x]=ys[x]-intercept-slope*T[x];current[x]=(eligible[x]?weights[x]:0)*Math.Min(1,1.5/Math.Max(Math.Abs(residual[x]),1e-6));}
        }
        var values=new double[Width];int inliers=0;double squared=0;
        for(int x=0;x<Width;x++)if(eligible[x]&&Math.Abs(residual[x])<2){values[inliers++]=centers[x];squared+=residual[x]*residual[x];}
        e.valid=true;e.confidence=inliers>0?Median(values,inliers):0;e.rms=inliers>0?Math.Sqrt(squared/inliers):99;e.support=(double)inliers/Width;
        e.offsets[0]=intercept/(Height-1)*(g.radius*2.25)-g.radius;e.offsets[1]=(intercept+slope)/(Height-1)*(g.radius*2.25)-g.radius;return e;
    }
    static double Cross(double ax,double ay,double bx,double by)=>ax*by-ay*bx;
    static double Area(Vector2[] q){double a=0;for(int k=0;k<4;k++){int j=(k+1)%4;a+=(double)q[k].x*q[j].y-(double)q[k].y*q[j].x;}return Math.Abs(a*.5);}
    static bool Convex(Vector2[] q){double sign=0;for(int k=0;k<4;k++){var a=q[(k+1)%4]-q[k];var b=q[(k+2)%4]-q[(k+1)%4];double c=Cross(a.x,a.y,b.x,b.y);if(c==0||sign*c<0)return false;sign=c;}return true;}
    public static Vector2[] Decode(float[] logits,Vector2[] q,bool accepted,int w,int h,out Edge[] edges)
    {
        var baseline=DecodeBase(logits,q,accepted,w,h,out edges);
        return DoorBoundaryBottomRescueRound54Candidate.Apply(logits,q,baseline,edges,accepted,w,h,out _);
    }
    static Vector2[] DecodeBase(float[] logits,Vector2[] q,bool accepted,int w,int h,out Edge[] edges)
    {
        var original=(Vector2[])q.Clone();edges=new Edge[4];if(accepted)return original;
        if(logits.Length!=4*Height*Width*2)throw new ArgumentException("boundary logits shape");
        var line=new double[4,4];
        for(int k=0;k<4;k++)
        {
            var g=MakeGeometry(q,k);var e=Fit(logits,k,g);edges[k]=e;
            bool valid=e.valid&&e.confidence>=.35&&e.support>=.85&&e.rms<=1.2&&Math.Max(Math.Abs(e.offsets[0]),Math.Abs(e.offsets[1]))<.9*g.radius;
            double s0=valid?e.offsets[0]:0,s1=valid?e.offsets[1]:0;
            line[k,0]=g.a.x+g.n.x*s0;line[k,1]=g.a.y+g.n.y*s0;line[k,2]=(float)(g.a.x+g.v.x)+g.n.x*s1;line[k,3]=(float)(g.a.y+g.v.y)+g.n.y*s1;
        }
        var candidate=new Vector2[4];
        for(int k=0;k<4;k++)
        {
            int j=(k+3)%4;double ux=line[j,2]-line[j,0],uy=line[j,3]-line[j,1],vx=line[k,2]-line[k,0],vy=line[k,3]-line[k,1];
            double det=Cross(ux,uy,vx,vy);if(Math.Abs(det)<1e-12)return original;
            double s=Cross(line[k,0]-line[j,0],line[k,1]-line[j,1],vx,vy)/det;
            candidate[k]=new Vector2((float)(line[j,0]+s*ux),(float)(line[j,1]+s*uy));
            if(float.IsNaN(candidate[k].x+candidate[k].y)||float.IsInfinity(candidate[k].x+candidate[k].y))return original;
        }
        double ratio=Area(candidate)/Math.Max(Area(q),1);float width=Math.Min(Length(q[1]-q[0]),Length(q[2]-q[3]));
        if(!Convex(candidate)||ratio<=.80||ratio>=1.2)return original;
        for(int k=0;k<4;k++)if(Length(candidate[k]-q[k])>Math.Max(8,width*.30f))return original;
        for(int k=0;k<4;k++){candidate[k]=q[k]+.5f*(candidate[k]-q[k]);if(candidate[k].x<0||candidate[k].y<0||candidate[k].x>=w||candidate[k].y>=h)return original;}
        return candidate;
    }
}
