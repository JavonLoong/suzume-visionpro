using System;
using UnityEngine;

// Small canonical face image operations. Independent of Unity textures and main thread.
// Row zero is top; caller supplies tight RGBA. This is not the per-render-frame path.
public static class DoorPanelRound99Image
{
    public const int Width=96,Height=216;
    public static readonly Vector2[] Canonical={new Vector2(0,0),new Vector2(95,0),new Vector2(95,215),new Vector2(0,215)};
    static int Round(double v)=>(int)Math.Round(v);
    static int Reflect(int x,int size){if(size<=1)return 0;int period=2*(size-1);x%=period;if(x<0)x+=period;return x<size?x:period-x;}
    public static double[] Homography(Vector2[] from,Vector2[] to)
    {
        if(from==null||to==null||from.Length!=4||to.Length!=4)throw new ArgumentException("four corners required");
        var a=new double[8,9];for(int i=0;i<4;i++){double x=from[i].x,y=from[i].y,u=to[i].x,v=to[i].y;int r=i*2;a[r,0]=x;a[r,1]=y;a[r,2]=1;a[r,6]=-x*u;a[r,7]=-y*u;a[r,8]=u;a[r+1,3]=x;a[r+1,4]=y;a[r+1,5]=1;a[r+1,6]=-x*v;a[r+1,7]=-y*v;a[r+1,8]=v;}
        for(int c=0;c<8;c++){int pivot=c;for(int r=c+1;r<8;r++)if(Math.Abs(a[r,c])>Math.Abs(a[pivot,c]))pivot=r;if(Math.Abs(a[pivot,c])<1e-12)throw new ArgumentException("singular face quad");for(int k=c;k<9;k++){double t=a[c,k];a[c,k]=a[pivot,k];a[pivot,k]=t;}double scale=a[c,c];for(int k=c;k<9;k++)a[c,k]/=scale;for(int r=0;r<8;r++)if(r!=c){double s=a[r,c];for(int k=c;k<9;k++)a[r,k]-=s*a[c,k];}}
        var h=new double[9];for(int i=0;i<8;i++)h[i]=a[i,8];h[8]=1;return h;
    }
    static void SampleCoordinates(int w,int h,double x,double y,out int x0,out int x1,out int y0,out int y1,out int a,out int b,out int c,out int d)
    {
        int sx=Round(x*32),sy=Round(y*32),ix=sx>>5,iy=sy>>5,fx=sx&31,fy=sy&31;
        // Most canonical samples are inside the image. Reflect only at a real edge.
        if(ix>=0&&ix<w-1){x0=ix;x1=ix+1;}else{x0=Reflect(ix,w);x1=Reflect(ix+1,w);}
        if(iy>=0&&iy<h-1){y0=iy;y1=iy+1;}else{y0=Reflect(iy,h);y1=Reflect(iy+1,h);}
        a=(32-fx)*(32-fy);b=fx*(32-fy);c=(32-fx)*fy;d=fx*fy;
    }
    static byte Sample(byte[] data,int w,int h,int channels,int channel,double x,double y)
    {
        SampleCoordinates(w,h,x,y,out int x0,out int x1,out int y0,out int y1,out int a,out int b,out int c,out int d);
        return (byte)((data[(y0*w+x0)*channels+channel]*a+data[(y0*w+x1)*channels+channel]*b+data[(y1*w+x0)*channels+channel]*c+data[(y1*w+x1)*channels+channel]*d+512)>>10);
    }
    static byte SampleGray(byte[] rgba,int w,int h,double x,double y)
    {
        // RGB shares the exact same coordinates and interpolation weights.
        // Round each channel before gray conversion, preserving the old arithmetic.
        SampleCoordinates(w,h,x,y,out int x0,out int x1,out int y0,out int y1,out int a,out int b,out int c,out int d);
        int p0=(y0*w+x0)*4,p1=(y0*w+x1)*4,p2=(y1*w+x0)*4,p3=(y1*w+x1)*4;
        int r=(rgba[p0]*a+rgba[p1]*b+rgba[p2]*c+rgba[p3]*d+512)>>10;
        int g=(rgba[p0+1]*a+rgba[p1+1]*b+rgba[p2+1]*c+rgba[p3+1]*d+512)>>10;
        int blue=(rgba[p0+2]*a+rgba[p1+2]*b+rgba[p2+2]*c+rgba[p3+2]*d+512)>>10;
        return (byte)((r*9798+g*19235+blue*3735+16384)>>15);
    }
    // Buffers belong to one operation. Returned patches never alias this workspace.
    internal readonly struct PreparationWorkspace
    {
        public readonly byte[] gray,equalized,lut;
        public readonly int[] histogram,horizontal;
        public PreparationWorkspace(bool allocate)
        {
            gray=new byte[Width*Height];equalized=new byte[Width*Height];lut=new byte[4*6*256];
            histogram=new int[256];horizontal=new int[Width*Height];
        }
    }
    public static byte[] Prepare(byte[] rgba,int w,int h,Vector2[] quad,out double[] canonicalToImage)
    {return Prepare(rgba,w,h,quad,out canonicalToImage,new PreparationWorkspace(true));}
    internal static byte[] Prepare(byte[] rgba,int w,int h,Vector2[] quad,out double[] canonicalToImage,PreparationWorkspace scratch)
    {
        if(w<=0||h<=0||rgba==null||(long)rgba.Length!=(long)w*h*4||!DoorLeafCandidateMath.ValidQuad(quad,w,h))throw new ArgumentException("invalid image/face quad");
        canonicalToImage=Homography(Canonical,quad);var m=canonicalToImage;var gray=scratch.gray;
        for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)
        {
            double z=m[6]*x+m[7]*y+m[8],u=(m[0]*x+m[1]*y+m[2])/z,v=(m[3]*x+m[4]*y+m[5])/z;
            gray[y*Width+x]=SampleGray(rgba,w,h,u,v);
        }
        Clahe(gray,scratch.equalized,scratch.lut,scratch.histogram);return Blur(scratch.equalized,scratch.horizontal);
    }
    static void Clahe(byte[] input,byte[] result,byte[] lut,int[] hist)
    {
        const int tw=24,th=36,area=tw*th,limit=6;
        for(int ty=0;ty<6;ty++)for(int tx=0;tx<4;tx++)
        {
            Array.Clear(hist,0,256);for(int y=0;y<th;y++)for(int x=0;x<tw;x++)hist[input[(ty*th+y)*Width+tx*tw+x]]++;
            int clipped=0;for(int i=0;i<256;i++)if(hist[i]>limit){clipped+=hist[i]-limit;hist[i]=limit;}
            int batch=clipped/256,residual=clipped-batch*256;for(int i=0;i<256;i++)hist[i]+=batch;
            if(residual>0){int step=Math.Max(256/residual,1);for(int i=0;i<256&&residual>0;i+=step,residual--)hist[i]++;}
            int sum=0,offset=(ty*4+tx)*256;for(int i=0;i<256;i++){sum+=hist[i];lut[offset+i]=(byte)Math.Max(0,Math.Min(255,Round(sum*(255f/area))));}
        }
        for(int y=0;y<Height;y++)
        {
            float yy=y*(1f/th)-.5f;int iy=(int)Math.Floor(yy);float ay=yy-iy;int y0=Math.Max(0,iy),y1=Math.Min(5,iy+1);
            for(int x=0;x<Width;x++)
            {
                float xx=x*(1f/tw)-.5f;int ix=(int)Math.Floor(xx);float ax=xx-ix;int x0=Math.Max(0,ix),x1=Math.Min(3,ix+1),c=input[y*Width+x];
                float top=lut[(y0*4+x0)*256+c]*(1-ax)+lut[(y0*4+x1)*256+c]*ax;
                float bottom=lut[(y1*4+x0)*256+c]*(1-ax)+lut[(y1*4+x1)*256+c]*ax;
                result[y*Width+x]=(byte)Math.Max(0,Math.Min(255,Round(top*(1-ay)+bottom*ay)));
            }
        }
    }
    static byte[] Blur(byte[] input,int[] horizontal)
    {
        // The 3x3 kernel is separable. Keep the horizontal result unrounded so
        // the final integer result is identical to the nine-term convolution.
        var result=new byte[input.Length];
        for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)
        {
            int row=y*Width,left=x==0?1:x-1,right=x==Width-1?Width-2:x+1;
            horizontal[row+x]=input[row+left]*54+input[row+x]*148+input[row+right]*54;
        }
        for(int y=0;y<Height;y++)
        {
            int top=(y==0?1:y-1)*Width,middle=y*Width,bottom=(y==Height-1?Height-2:y+1)*Width;
            for(int x=0;x<Width;x++)result[middle+x]=(byte)((horizontal[top+x]*54+horizontal[middle+x]*148+horizontal[bottom+x]*54+32768)>>16);
        }
        return result;
    }
    public static void WarpMask(byte[] patch,float[] matrix,byte[] values)
    {
        // This path samples a single-channel 96x216 canonical patch only.
        // Keep every addition, division, round-to-even and integer rounding in the old order.
        double m0=matrix[0],m1=matrix[1],m2=matrix[2],m3=matrix[3],m4=matrix[4],m5=matrix[5],m6=matrix[6],m7=matrix[7],m8=matrix[8];
        int at=0;
        for(int y=18;y<198;y++)
        {
            double row0=m1*y,row1=m4*y,row2=m7*y;
            for(int x=8;x<88;x++)
            {
                double z=m6*x+row2+m8,u=(m0*x+row0+m2)/z,v=(m3*x+row1+m5)/z;
                int sx=Round(u*32),sy=Round(v*32),ix=sx>>5,iy=sy>>5,fx=sx&31,fy=sy&31;
                int x0,x1,y0,y1;
                if(ix>=0&&ix<Width-1){x0=ix;x1=ix+1;}else{x0=Reflect(ix,Width);x1=Reflect(ix+1,Width);}
                if(iy>=0&&iy<Height-1){y0=iy;y1=iy+1;}else{y0=Reflect(iy,Height);y1=Reflect(iy+1,Height);}
                int a=(32-fx)*(32-fy),b=fx*(32-fy),c=(32-fx)*fy,d=fx*fy,p0=y0*Width,p1=y1*Width;
                values[at++]=(byte)((patch[p0+x0]*a+patch[p0+x1]*b+patch[p1+x0]*c+patch[p1+x1]*d+512)>>10);
            }
        }
    }
    internal static int WarpMaskAndSum(byte[] patch,float[] matrix,byte[] values)
    {
        // This path samples a single-channel 96x216 canonical patch only.
        // Keep every addition, division, round-to-even and integer rounding in the old order.
        double m0=matrix[0],m1=matrix[1],m2=matrix[2],m3=matrix[3],m4=matrix[4],m5=matrix[5],m6=matrix[6],m7=matrix[7],m8=matrix[8];
        int at=0,sum=0;
        for(int y=18;y<198;y++)
        {
            double row0=m1*y,row1=m4*y,row2=m7*y;
            for(int x=8;x<88;x++)
            {
                double z=m6*x+row2+m8,u=(m0*x+row0+m2)/z,v=(m3*x+row1+m5)/z;
                int sx=Round(u*32),sy=Round(v*32),ix=sx>>5,iy=sy>>5,fx=sx&31,fy=sy&31;
                int x0,x1,y0,y1;
                if(ix>=0&&ix<Width-1){x0=ix;x1=ix+1;}else{x0=Reflect(ix,Width);x1=Reflect(ix+1,Width);}
                if(iy>=0&&iy<Height-1){y0=iy;y1=iy+1;}else{y0=Reflect(iy,Height);y1=Reflect(iy+1,Height);}
                int a=(32-fx)*(32-fy),b=fx*(32-fy),c=(32-fx)*fy,d=fx*fy,p0=y0*Width,p1=y1*Width;
                byte value=(byte)((patch[p0+x0]*a+patch[p0+x1]*b+patch[p1+x0]*c+patch[p1+x1]*d+512)>>10);
                values[at++]=value;sum+=value;
            }
        }
        return sum;
    }
    public static void WarpMask(byte[] patch,float[] matrix,float[] values)
    {
        // This path samples a single-channel 96x216 canonical patch only.
        // Keep every addition, division, round-to-even and integer rounding in the old order.
        double m0=matrix[0],m1=matrix[1],m2=matrix[2],m3=matrix[3],m4=matrix[4],m5=matrix[5],m6=matrix[6],m7=matrix[7],m8=matrix[8];
        int at=0;
        for(int y=18;y<198;y++)
        {
            double row0=m1*y,row1=m4*y,row2=m7*y;
            for(int x=8;x<88;x++)
            {
                double z=m6*x+row2+m8,u=(m0*x+row0+m2)/z,v=(m3*x+row1+m5)/z;
                int sx=Round(u*32),sy=Round(v*32),ix=sx>>5,iy=sy>>5,fx=sx&31,fy=sy&31;
                int x0,x1,y0,y1;
                if(ix>=0&&ix<Width-1){x0=ix;x1=ix+1;}else{x0=Reflect(ix,Width);x1=Reflect(ix+1,Width);}
                if(iy>=0&&iy<Height-1){y0=iy;y1=iy+1;}else{y0=Reflect(iy,Height);y1=Reflect(iy+1,Height);}
                int a=(32-fx)*(32-fy),b=fx*(32-fy),c=(32-fx)*fy,d=fx*fy,p0=y0*Width,p1=y1*Width;
                values[at++]=(byte)((patch[p0+x0]*a+patch[p0+x1]*b+patch[p1+x0]*c+patch[p1+x1]*d+512)>>10);
            }
        }
    }
    public static float[] Descriptor(byte[] patch)
    {
        var result=new float[24*48];double sum=0;
        for(int y=0;y<48;y++)for(int x=0;x<24;x++)
        {
            double u=(x+.5)*80/24-.5,v=(y+.5)*180/48-.5;int ix=(int)Math.Floor(u),iy=(int)Math.Floor(v);double ax=u-ix,ay=v-iy;
            double a=patch[(iy+18)*Width+ix+8]*(1-ax)+patch[(iy+18)*Width+ix+9]*ax,b=patch[(iy+19)*Width+ix+8]*(1-ax)+patch[(iy+19)*Width+ix+9]*ax;
            result[y*24+x]=(float)Math.Floor(a*(1-ay)+b*ay+.5);sum+=result[y*24+x];
        }
        float mean=(float)(sum/result.Length);double norm=0;for(int i=0;i<result.Length;i++){result[i]-=mean;norm+=(double)result[i]*result[i];}float scale=(float)Math.Sqrt(norm);for(int i=0;i<result.Length;i++)result[i]/=Math.Max(scale,1e-6f);return result;
    }
    public static float Correlation(byte[] a,byte[] b,int x,int y,int right,int bottom)
    {
        int n=(right-x)*(bottom-y);double sa=0,sb=0,aa=0,bb=0,ab=0;
        for(int j=y;j<bottom;j++)for(int i=x;i<right;i++){double av=a[j*Width+i],bv=b[j*Width+i];sa+=av;sb+=bv;aa+=av*av;bb+=bv*bv;ab+=av*bv;}
        return (float)((ab-sa*sb/n)/Math.Max(Math.Sqrt(Math.Max(0,aa-sa*sa/n)*Math.Max(0,bb-sb*sb/n)),1e-6));
    }
}
