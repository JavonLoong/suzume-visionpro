using System;
using UnityEngine;

// Current trained model contract: NHWC B,G,R/255,X,Y; no grayscale replication,
// no RGB/BGR swap, row zero at top. Local model is 320, not the old 192 probe.
public static class DoorLeafRound82Original
{
    static int Round(double v)=>(int)Math.Round(v,MidpointRounding.ToEven);
    static int PixelIndex(int w,int h,int x,int y,bool border)
    {
        if(border&&(x<0||x>=w||y<0||y>=h))return -1;
        x=Math.Max(0,Math.Min(w-1,x));y=Math.Max(0,Math.Min(h-1,y));return (y*w+x)*4;
    }
    static void SampleBgr(byte[] rgba,int w,int h,double x,double y,bool border,float[] target,int at)
    {
        int ix=(int)Math.Floor(x),iy=(int)Math.Floor(y);double ax=x-ix,ay=y-iy;
        int p0=PixelIndex(w,h,ix,iy,border),p1=PixelIndex(w,h,ix+1,iy,border);
        int p2=PixelIndex(w,h,ix,iy+1,border),p3=PixelIndex(w,h,ix+1,iy+1,border);
        // B,G,R share coordinates and border decisions. Preserve each channel's
        // original interpolation/addition/rounding order and the padding value 100.
        for(int c=0;c<3;c++)
        {
            int channel=2-c;
            double top=(p0<0?100:rgba[p0+channel])*(1-ax)+(p1<0?100:rgba[p1+channel])*ax;
            double bottom=(p2<0?100:rgba[p2+channel])*(1-ax)+(p3<0?100:rgba[p3+channel])*ax;
            target[at+c]=(byte)Math.Max(0,Math.Min(255,Math.Floor(top*(1-ay)+bottom*ay+.5)))/255f;
        }
    }
    static void Validate(byte[] rgba,int w,int h,float[] target,int size)
    {if(w<=0||h<=0||rgba==null||(long)rgba.Length!=(long)w*h*4||target==null||target.Length!=size)throw new ArgumentException("invalid RGBA image or 5-channel buffer");}
    public static DoorLeafCandidateMath.Mapping Global(byte[] rgba,int w,int h,float[] target)
    {
        const int gw=384,gh=216;Validate(rgba,w,h,target,gw*gh*5);
        double scale=Math.Min((double)gw/w,(double)gh/h);int rw=Math.Max(1,Math.Min(gw,Round(w*scale))),rh=Math.Max(1,Math.Min(gh,Round(h*scale))),left=(gw-rw)/2,top=(gh-rh)/2;
        for(int y=0;y<gh;y++)for(int x=0;x<gw;x++)
        {
            int at=(y*gw+x)*5;bool inside=x>=left&&x<left+rw&&y>=top&&y<top+rh;
            if(inside)SampleBgr(rgba,w,h,((x-left)+.5)*w/rw-.5,((y-top)+.5)*h/rh-.5,false,target,at);
            else target[at]=target[at+1]=target[at+2]=100/255f;
            target[at+3]=(float)(-1+2.0*x/(gw-1));target[at+4]=(float)(-1+2.0*y/(gh-1));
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
        for(int y=0;y<s;y++)for(int x=0;x<s;x++)
        {
            double px=((baseX+Round(x*stepX*1024))>>5)/32.0,py=((Round((originY+y*stepY)*1024)+16)>>5)/32.0;int at=(y*s+x)*5;
            SampleBgr(rgba,w,h,px,py,true,target,at);
            target[at+3]=(float)(-1+2.0*x/(s-1));target[at+4]=(float)(-1+2.0*y/(s-1));
        }
    }
}
