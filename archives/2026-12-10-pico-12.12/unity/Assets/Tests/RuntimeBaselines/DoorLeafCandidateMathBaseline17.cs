#if UNITY_EDITOR
using System;
using UnityEngine;

// Moving front-face candidates, clockwise TL/TR/BR/BL, image origin top left.
// This is NOT the fixed inner-aperture detector, a measured angle or a precision certificate.
public static class DoorLeafCandidateMathBaseline17
{
    public const int GlobalWidth=384,GlobalHeight=216,LocalSize=320;
    [Serializable] public sealed class Decoded
    {
        public Vector2[] corners=new Vector2[4];
        public float[] confidence=new float[4];
        public bool hasMask,jointValid;
        public float coverage,recall,iou,rank;
        public int maskLeft,maskTop,maskRight,maskBottom;
    }
    [Serializable] public sealed class Candidate
    {
        public Vector2[] corners;public float[] confidence;public Rect crop;
        public bool available,geometryAvailable;
        public bool precisionVerified=false,hingeIdentityVerified=false,usableAsAngleMeasurement=false;
        public string role="moving_leaf",cornerOrder="TL_TR_BR_BL",reason;
        public float coverage,recall,iou,rank,margin;
    }
    public struct Mapping
    {
        public int width,height,left,top,sourceWidth,sourceHeight;
        public Vector2 Native(Vector2 p)=>new Vector2((p.x-left)*sourceWidth/width,(p.y-top)*sourceHeight/height);
    }
    public sealed class Workspace
    {
        internal float[] probability;
        internal int[] labels,queue;
        internal readonly bool[] target=new bool[6400],polygon=new bool[6400];
        internal readonly Vector2[,] options=new Vector2[4,3];
        internal readonly float[,] scores=new float[4,3];
        internal readonly int[,] peakX=new int[4,3],peakY=new int[4,3];
        internal readonly int[] counts=new int[4],qx=new int[4],qy=new int[4];
        internal readonly Vector2[] quad=new Vector2[4];
        internal void Ensure(int n){if(labels==null||labels.Length!=n){labels=new int[n];queue=new int[n];probability=new float[n*5];}else Array.Clear(labels,0,n);}
    }
    static float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
    static float Probability(float z)=>(float)(1/(1+Math.Exp(-z)));
    static bool MaskPresent(float z)=>z>1e-6f||(z>0&&Probability(z)>.5f);
    public static bool ValidQuad(Vector2[] q,int w,int h)
    {
        if(q==null||q.Length!=4)return false;
        float area=0;
        for(int k=0;k<4;k++)
        {
            Vector2 p=q[k],n=q[(k+1)%4];
            if(float.IsNaN(p.x+p.y)||float.IsInfinity(p.x+p.y)||p.x<0||p.y<0||p.x>=w||p.y>=h)return false;
            if(Cross(n-p,q[(k+2)%4]-n)<=0)return false;
            area+=Cross(p,n);
        }
        return area>100;
    }
    static Vector2 Peak(float[] p,int w,int h,int ch,int at)
    {
        int x=at%w,y=at/w;float maximum=-30;
        for(int j=Math.Max(0,y-2);j<=Math.Min(h-1,y+2);j++)for(int i=Math.Max(0,x-2);i<=Math.Min(w-1,x+2);i++)maximum=Math.Max(maximum,p[(j*w+i)*5+ch]);
        maximum=Probability(maximum);double sx=0,sy=0,sum=0;
        for(int j=Math.Max(0,y-2);j<=Math.Min(h-1,y+2);j++)for(int i=Math.Max(0,x-2);i<=Math.Min(w-1,x+2);i++)
        {float weight=Math.Max(0,Probability(p[(j*w+i)*5+ch])-maximum*.3f);sum+=weight;sx+=weight*i;sy+=weight*j;}
        return new Vector2((float)(sx/Math.Max(sum,1e-8)),(float)(sy/Math.Max(sum,1e-8)));
    }
    static void Raster(Workspace m,int w,int h)
    {
        Array.Clear(m.polygon,0,6400);
        for(int k=0;k<4;k++){m.qx[k]=(int)Math.Round(m.quad[k].x/w*80.0,MidpointRounding.ToEven);m.qy[k]=(int)Math.Round(m.quad[k].y/h*80.0,MidpointRounding.ToEven);}
        // Integer boundary plus inclusive scan lines. Numerical replay compares this raster
        // against the Python/OpenCV decoder; it must not be assumed bit-identical.
        for(int k=0;k<4;k++)
        {
            int j=(k+1)%4,x=m.qx[k],y=m.qy[k],endX=m.qx[j],endY=m.qy[j],dx=Math.Abs(endX-x),dy=-Math.Abs(endY-y),sx=x<endX?1:-1,sy=y<endY?1:-1,error=dx+dy;
            while(true){if(x>=0&&x<80&&y>=0&&y<80)m.polygon[y*80+x]=true;if(x==endX&&y==endY)break;int twice=2*error;if(twice>=dy){error+=dy;x+=sx;}if(twice<=dx){error+=dx;y+=sy;}}
        }
        for(int y=0;y<80;y++)
        {
            double lo=double.PositiveInfinity,hi=double.NegativeInfinity;
            for(int k=0;k<4;k++){int j=(k+1)%4,ya=m.qy[k],yb=m.qy[j];if(ya==yb||y<Math.Min(ya,yb)||y>Math.Max(ya,yb))continue;double x=m.qx[k]+(double)(y-ya)*(m.qx[j]-m.qx[k])/(yb-ya);lo=Math.Min(lo,x);hi=Math.Max(hi,x);}
            if(double.IsInfinity(lo))continue;
            for(int x=Math.Max(0,(int)Math.Ceiling(lo));x<=Math.Min(79,(int)Math.Floor(hi));x++)m.polygon[y*80+x]=true;
        }
    }
    public static Decoded Decode(float[] logits,int w,int h,Workspace m,Mapping? padding=null)
    {
        if(w<8||h<8||logits==null||logits.Length!=w*h*5||m==null)throw new ArgumentException("invalid moving-leaf logits");
        int n=w*h;m.Ensure(n);var p=m.probability;var r=new Decoded();
        for(int i=0;i<n;i++)
        {
            bool pad=padding.HasValue&&(i%w<padding.Value.left||i%w>=padding.Value.left+padding.Value.width||i/w<padding.Value.top||i/w>=padding.Value.top+padding.Value.height);
            // Sigmoid preserves ordering; only evaluate it for the selected 5x5
            // peak patches. Mask probability > .5 is exactly equivalent to logit > 0.
            for(int c=0;c<5;c++){float z=logits[i*5+c];if(float.IsNaN(z)||float.IsInfinity(z))throw new ArgumentException("nonfinite logits");p[i*5+c]=pad?-30:Math.Max(-30,Math.Min(30,z));}
        }
        for(int c=0;c<4;c++){int at=0;for(int i=1;i<n;i++)if(p[i*5+c]>p[at*5+c]&&Probability(p[i*5+c])>Probability(p[at*5+c]))at=i;r.corners[c]=Peak(p,w,h,c,at);r.confidence[c]=Probability(p[at*5+c]);}
        int label=0,bestLabel=0,bestSize=0;
        for(int at=0;at<n;at++)if(MaskPresent(p[at*5+4])&&m.labels[at]==0)
        {
            int head=0,tail=1;label++;m.queue[0]=at;m.labels[at]=label;
            while(head<tail){int v=m.queue[head++],x=v%w,y=v/w;for(int yy=Math.Max(0,y-1);yy<=Math.Min(h-1,y+1);yy++)for(int xx=Math.Max(0,x-1);xx<=Math.Min(w-1,x+1);xx++){int j=yy*w+xx;if(m.labels[j]==0&&MaskPresent(p[j*5+4])){m.labels[j]=label;m.queue[tail++]=j;}}}
            if(tail>bestSize){bestSize=tail;bestLabel=label;}
        }
        if(bestSize<20)return r;
        r.hasMask=true;r.maskLeft=w;r.maskTop=h;
        for(int i=0;i<n;i++)if(m.labels[i]==bestLabel){int x=i%w,y=i/w;r.maskLeft=Math.Min(r.maskLeft,x);r.maskRight=Math.Max(r.maskRight,x);r.maskTop=Math.Min(r.maskTop,y);r.maskBottom=Math.Max(r.maskBottom,y);}
        float cx=(r.maskLeft+r.maskRight)*.5f,cy=(r.maskTop+r.maskBottom)*.5f,mx=Math.Max(5,(r.maskRight-r.maskLeft)*.22f),my=Math.Max(5,(r.maskBottom-r.maskTop)*.22f);
        int radius=Math.Max(4,(int)(Math.Min(w,h)*.025f));
        for(int c=0;c<4;c++)
        {
            int count=0;
            for(int k=0;k<3;k++)
            {
                int at=-1;float maximum=float.NegativeInfinity;
                for(int y=Math.Max(0,(int)Math.Ceiling(r.maskTop-my));y<=Math.Min(h-1,(int)Math.Floor(r.maskBottom+my));y++)for(int x=Math.Max(0,(int)Math.Ceiling(r.maskLeft-mx));x<=Math.Min(w-1,(int)Math.Floor(r.maskRight+mx));x++)
                {
                    if((x<cx)!=(c==0||c==3)||(y<cy)!=(c<2))continue;
                    bool excluded=false;for(int j=0;j<count;j++){int dx=x-m.peakX[c,j],dy=y-m.peakY[c,j];if(dx*dx+dy*dy<=radius*radius){excluded=true;break;}}
                    float v=p[(y*w+x)*5+c];if(!excluded&&(at<0||(v>maximum&&Probability(v)>Probability(maximum)))){maximum=v;at=y*w+x;}
                }
                if(at<0||Probability(maximum)<.015f)break;m.options[c,count]=Peak(p,w,h,c,at);m.scores[c,count]=Probability(p[at*5+c]);m.peakX[c,count]=at%w;m.peakY[c,count]=at/w;count++;
            }
            if(count==0){m.options[c,0]=r.corners[c];m.scores[c,0]=r.confidence[c];count=1;}m.counts[c]=count;
        }
        int targetArea=0;for(int y=0;y<80;y++)for(int x=0;x<80;x++){bool on=m.labels[(y*h/80)*w+x*w/80]==bestLabel;m.target[y*80+x]=on;if(on)targetArea++;}
        double bestRank=-1;
        for(int a=0;a<m.counts[0];a++)for(int b=0;b<m.counts[1];b++)for(int c=0;c<m.counts[2];c++)for(int d=0;d<m.counts[3];d++)
        {
            double upper=Math.Pow(Math.Max(m.scores[0,a],.00001)*Math.Max(m.scores[1,b],.00001)*Math.Max(m.scores[2,c],.00001)*Math.Max(m.scores[3,d],.00001),.25);
            if(upper<bestRank-1e-12)continue;
            m.quad[0]=m.options[0,a];m.quad[1]=m.options[1,b];m.quad[2]=m.options[2,c];m.quad[3]=m.options[3,d];if(!ValidQuad(m.quad,w,h))continue;
            Raster(m,w,h);int inter=0,area=0;for(int i=0;i<6400;i++)if(m.polygon[i]){area++;if(m.target[i])inter++;}
            double iou=(double)inter/Math.Max(1,area+targetArea-inter),rank=iou*iou*upper;
            if(rank<=bestRank)continue;bestRank=rank;r.jointValid=true;r.rank=(float)rank;r.coverage=(float)inter/Math.Max(1,area);r.recall=(float)inter/Math.Max(1,targetArea);r.iou=(float)iou;
            Array.Copy(m.quad,r.corners,4);r.confidence[0]=m.scores[0,a];r.confidence[1]=m.scores[1,b];r.confidence[2]=m.scores[2,c];r.confidence[3]=m.scores[3,d];
        }
        return r;
    }
    public static Rect LocalCrop(Decoded coarse,Mapping map)
    {
        var q=new Vector2[4];for(int k=0;k<4;k++)q[k]=map.Native(coarse.corners[k]);
        Vector2 lo=q[0],hi=q[0];for(int k=1;k<4;k++){lo=Vector2.Min(lo,q[k]);hi=Vector2.Max(hi,q[k]);}
        float side;
        if(coarse.hasMask)
        {
            var a=map.Native(new Vector2(coarse.maskLeft,coarse.maskTop));var b=map.Native(new Vector2(coarse.maskRight,coarse.maskBottom));
            if(ValidQuad(q,map.sourceWidth,map.sourceHeight)){lo=Vector2.Min(lo,a);hi=Vector2.Max(hi,b);}else{lo=a;hi=b;}
            side=Math.Max(64,Math.Max(hi.x-lo.x,hi.y-lo.y)*1.32f);
        }
        else side=Math.Max(64,Math.Max(Math.Max(hi.x-lo.x,hi.y-lo.y)*1.2f,Math.Max(Vector2.Distance(q[3],q[0]),Vector2.Distance(q[2],q[1]))*1.4f));
        var center=(lo+hi)*.5f;return new Rect(center.x-side*.5f,center.y-side*.5f,side,side);
    }
    public static Rect Expand(Rect r,float factor){var c=r.center;float side=r.width*factor;return new Rect(c.x-side/2,c.y-side/2,side,side);}
    public static Candidate ToCandidate(Decoded d,Rect crop,int width,int height)
    {
        var q=new Vector2[4];float margin=float.PositiveInfinity,min=1;
        for(int i=0;i<4;i++){var p=d.corners[i];q[i]=new Vector2(p.x/LocalSize*crop.width+crop.x,p.y/LocalSize*crop.height+crop.y);min=Math.Min(min,d.confidence[i]);margin=Math.Min(margin,Math.Min(Math.Min(p.x,p.y),Math.Min(LocalSize-1-p.x,LocalSize-1-p.y))/LocalSize);}
        bool good=d.jointValid&&ValidQuad(q,width,height)&&min>=.12f&&d.coverage>=.65f&&d.recall>=.80f&&d.iou>=.70f&&margin>=.05f;
        return new Candidate{corners=q,confidence=d.confidence,crop=crop,geometryAvailable=good,available=good&&min>=.35f,coverage=d.coverage,recall=d.recall,iou=d.iou,rank=d.rank,margin=margin,
            reason=!good?"unreliable_corner_or_front_surface":min<.35f?"candidate_not_confirmed_low_corner_confidence":"candidate_not_precision_certified"};
    }
}

#endif
