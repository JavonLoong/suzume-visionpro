using System;
using UnityEngine;

// Current trained model contract: NHWC B,G,R/255,X,Y; no grayscale replication,
// no RGB/BGR swap, row zero at top. Local model is 320, not the old 192 probe.
public static class DoorLeafRound88Input
{
    static int Round(double v)=>(int)Math.Round(v,MidpointRounding.ToEven);
    static readonly float[] GlobalX=Coordinates(384),GlobalY=Coordinates(216),LocalXY=Coordinates(320);
    static float[] Coordinates(int size)
    {
        var values=new float[size];for(int i=0;i<size;i++)values[i]=(float)(-1+2.0*i/(size-1));return values;
    }
    static int AxisIndex(int x,int size,bool border)
    {return border&&(x<0||x>=size)?-1:Math.Max(0,Math.Min(size-1,x));}
    static void SampleBgr(byte[] rgba,int p0,int p1,int p2,int p3,double ax,double ay,float[] target,int at)
    {
        // Shared indices are computed from the same original coordinates.
        // Preserve each channel's original operation order and half-up byte rounding.
        for(int c=0;c<3;c++)
        {
            int channel=2-c;
            double top=(p0<0?100:rgba[p0+channel])*(1-ax)+(p1<0?100:rgba[p1+channel])*ax;
            double bottom=(p2<0?100:rgba[p2+channel])*(1-ax)+(p3<0?100:rgba[p3+channel])*ax;
            // Samples are bytes (or border value 100), ax/ay are finite in [0,1].
            // The convex blend is nonnegative and at most 255 plus roundoff.
            // Add .5 then truncate: same byte rounding, without redundant clamp/floor.
            target[at+c]=(byte)(top*(1-ay)+bottom*ay+.5)/255f;
        }
    }
    static void Validate(byte[] rgba,int w,int h,float[] target,int size)
    {if(w<=0||h<=0||rgba==null||(long)rgba.Length!=(long)w*h*4||target==null||target.Length!=size)throw new ArgumentException("invalid RGBA image or 5-channel buffer");}
    public static DoorLeafCandidateMath.Mapping Global(byte[] rgba,int w,int h,float[] target)
    {
        const int gw=384,gh=216;Validate(rgba,w,h,target,gw*gh*5);
        double scale=Math.Min((double)gw/w,(double)gh/h);int rw=Math.Max(1,Math.Min(gw,Round(w*scale))),rh=Math.Max(1,Math.Min(gh,Round(h*scale))),left=(gw-rw)/2,top=(gh-rh)/2;
        var x0=new int[rw];var x1=new int[rw];var ax=new double[rw];
        for(int x=0;x<rw;x++)
        {
            double u=(x+.5)*w/rw-.5;int ix=(int)Math.Floor(u);ax[x]=u-ix;
            x0[x]=AxisIndex(ix,w,false)*4;x1[x]=AxisIndex(ix+1,w,false)*4;
        }
        for(int y=0;y<gh;y++)
        {
            bool rowInside=y>=top&&y<top+rh;int row0=0,row1=0;double ay=0;
            if(rowInside){double v=((y-top)+.5)*h/rh-.5;int iy=(int)Math.Floor(v);ay=v-iy;row0=AxisIndex(iy,h,false)*w*4;row1=AxisIndex(iy+1,h,false)*w*4;}
            for(int x=0;x<gw;x++)
            {
                int at=(y*gw+x)*5;bool inside=rowInside&&x>=left&&x<left+rw;
                if(inside){int k=x-left;SampleBgr(rgba,row0+x0[k],row0+x1[k],row1+x0[k],row1+x1[k],ax[k],ay,target,at);}
                else target[at]=target[at+1]=target[at+2]=100/255f;
                target[at+3]=GlobalX[x];target[at+4]=GlobalY[y];
            }
        }
        return new DoorLeafCandidateMath.Mapping{width=rw,height=rh,left=left,top=top,sourceWidth=w,sourceHeight=h};
    }
    public static void Local(byte[] rgba,int w,int h,Rect crop,float[] target)
    {
        const int s=320;Validate(rgba,w,h,target,s*s*5);
        if(crop.width<=0||crop.height<=0||float.IsNaN(crop.x+crop.y+crop.width+crop.height)||float.IsInfinity(crop.x+crop.y+crop.width+crop.height))throw new ArgumentException("invalid crop");
        // Reproduce OpenCV's inverse affine and two-stage 10-bit / 5-bit rounding.
        // Directly rounding x*32 differs at interpolation boundaries near sharp rims.
        float forwardX=(float)(s/(double)crop.width),forwardY=(float)(s/(double)crop.height);
        float shiftX=(float)(-crop.x*s/(double)crop.width),shiftY=(float)(-crop.y*s/(double)crop.height);
        double stepX=1.0/forwardX,stepY=1.0/forwardY,originX=-shiftX/(double)forwardX,originY=-shiftY/(double)forwardY;
        int baseX=Round(originX*1024)+16;
        var x0=new int[s];var x1=new int[s];var ax=new double[s];
        for(int x=0;x<s;x++)
        {
            double px=((baseX+Round(x*stepX*1024))>>5)/32.0;int ix=(int)Math.Floor(px);ax[x]=px-ix;
            int a=AxisIndex(ix,w,true),b=AxisIndex(ix+1,w,true);x0[x]=a<0?-1:a*4;x1[x]=b<0?-1:b*4;
        }
        for(int y=0;y<s;y++)
        {
            double py=((Round((originY+y*stepY)*1024)+16)>>5)/32.0;int iy=(int)Math.Floor(py);double ay=py-iy;
            int a=AxisIndex(iy,h,true),b=AxisIndex(iy+1,h,true),row0=a<0?-1:a*w*4,row1=b<0?-1:b*w*4;
            for(int x=0;x<s;x++)
            {
                int at=(y*s+x)*5,xx0=x0[x],xx1=x1[x];
                int p0=row0<0||xx0<0?-1:row0+xx0,p1=row0<0||xx1<0?-1:row0+xx1;
                int p2=row1<0||xx0<0?-1:row1+xx0,p3=row1<0||xx1<0?-1:row1+xx1;
                SampleBgr(rgba,p0,p1,p2,p3,ax[x],ay,target,at);
                target[at+3]=LocalXY[x];target[at+4]=LocalXY[y];
            }
        }
    }
}
