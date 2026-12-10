using System;
using UnityEngine;
public static class DoorBoundaryPrepareRound50Math
{
    public const int Width=96,Height=64;
    static readonly float[] T=MakeT();
    static float[] MakeT(){var a=new float[Width];for(int i=0;i<Width;i++)a[i]=(float)(.05+.90*i/(Width-1));return a;}
    static float Length(Vector2 v)=>(float)Math.Sqrt(v.x*v.x+v.y*v.y);
    static double Cross(double ax,double ay,double bx,double by)=>ax*by-ay*bx;
    static int Reflect(int x,int size){if(size<=1)return 0;int period=2*(size-1);x%=period;if(x<0)x+=period;return x<size?x:period-x;}
    static bool Convex(Vector2[] q){double sign=0;for(int k=0;k<4;k++){var a=q[(k+1)%4]-q[k];var b=q[(k+2)%4]-q[(k+1)%4];double c=Cross(a.x,a.y,b.x,b.y);if(c==0||sign*c<0)return false;sign=c;}return true;}
    public static void Prepare(byte[] rgba,int w,int h,Vector2[] q,float[] input)
    {
        if(w<=0||h<=0||rgba==null||(long)rgba.Length!=(long)w*h*4||q==null||q.Length!=4||input==null||input.Length!=4*Height*Width*6)throw new ArgumentException("invalid boundary input");
        for(int k=0;k<4;k++)if(float.IsNaN(q[k].x+q[k].y)||float.IsInfinity(q[k].x+q[k].y)||Length(q[(k+1)%4]-q[k])<1)throw new ArgumentException("invalid boundary quad");
        if(!Convex(q))throw new ArgumentException("nonconvex boundary quad");
        for(int k=0;k<4;k++)
        {
            var g=DoorBoundaryMath.MakeGeometry(q,k);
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
}
