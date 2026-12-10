using System;
using UnityEngine;

// Pure image/geometry check. It has no servo angle input, controller access or placement setter.
// Scores the projected moving free edge plus top/bottom edges over the full 0..120 degree range.
public static class DoorLeafImageCheck
{
    // One instance per in-flight image worker; never shared across concurrent checks.
    public sealed class Workspace
    {
        internal readonly Vector2[] fixedPixels=new Vector2[4],pixels=new Vector2[4],bottom=new Vector2[61],top=new Vector2[61];
        internal readonly float[] frameScores=new float[4],scores=new float[61];
        internal readonly Vector3[] world=new Vector3[8];
        internal readonly float[] offsets=new float[28],weights=new float[28];
    }
    [Serializable] public struct Result
    {
        public bool accepted;public string gate;public float angle,score,runner,runnerAngle,frameSupport,time,milliseconds,coarseAngle,edgeResidualPixels,uncertaintyDegrees;
        public Vector2 bottom,top;
    }
    public static bool Project(DoorCameraFrame f,Vector3 world,out Vector2 pixel)
        =>Project(f,f.cameraToWorld.inverse,world,out pixel);
    static bool Project(DoorCameraFrame f,Matrix4x4 inverse,Vector3 world,out Vector2 pixel)
    {
        var p=inverse.MultiplyPoint3x4(world);pixel=default;
        if(p.z<=.025f)return false;
        pixel=new Vector2(f.fx*p.x/p.z+f.cx,f.cy-f.fy*p.y/p.z);
        return !float.IsNaN(pixel.x+pixel.y)&&!float.IsInfinity(pixel.x+pixel.y);
    }
    static bool Inside(DoorCameraFrame f,Vector2 p)=>p.x>=4&&p.y>=4&&p.x<f.width-4&&p.y<f.height-4;
    static float LineDistance(Vector2 p,Vector2 a,Vector2 b){var d=b-a;return Mathf.Abs(d.x*(p-a).y-d.y*(p-a).x)/Mathf.Max(1,d.magnitude);}
    static float Gray(DoorCameraFrame f,float px,float py)
    {
        int x=(int)px,y=(int)py;float a=px-x,b=py-y;int at=y*f.width+x;
        float upper=f.gray[at]+a*(f.gray[at+1]-f.gray[at]);
        float lower=f.gray[at+f.width]+a*(f.gray[at+f.width+1]-f.gray[at+f.width]);
        return upper+b*(lower-upper);
    }
    static float SegmentDistance(Vector2 p,Vector2 a,Vector2 b)
    {var d=b-a;float t=Mathf.Clamp01(Vector2.Dot(p-a,d)/Mathf.Max(.0001f,d.sqrMagnitude));return Vector2.Distance(p,a+t*d);}
    static bool OnFixedFrame(Vector2 p,Vector2[] frame)
    {return frame!=null&&(SegmentDistance(p,frame[0],frame[1])<6||SegmentDistance(p,frame[2],frame[3])<6||SegmentDistance(p,frame[0],frame[2])<6||SegmentDistance(p,frame[1],frame[3])<6);}
    static float Edge(DoorCameraFrame f,Vector2 a,Vector2 b,Vector2[] exclude=null)
    {
        if(!Inside(f,a)||!Inside(f,b)||Vector2.Distance(a,b)<8)return 0;
        var n=new Vector2(-(b-a).y,(b-a).x).normalized;float total=0;int count=28;
        // Ignore junctions: an unrelated bright screw/corner cannot dominate a whole edge.
        for(int i=0;i<count;i++)
        {
            var p=Vector2.Lerp(a,b,.10f+.80f*(i+.5f)/count);float best=0;
            // A static frame line contributes no evidence for a moving top/bottom edge.
            if(OnFixedFrame(p,exclude))continue;
            for(int shift=-1;shift<=1;shift++)
            {
                var q=p+n*shift;
                float contrast=Mathf.Abs(Gray(f,q.x+n.x*1.6f,q.y+n.y*1.6f)-Gray(f,q.x-n.x*1.6f,q.y-n.y*1.6f));
                best=Mathf.Max(best,Mathf.Clamp01((contrast-12)/48));
            }
            total+=best;
        }
        return total/count;
    }
    // Refine the image edge itself after coarse acceptance. Never admit a rejected candidate.
    static bool Refine(DoorCameraFrame f,Matrix4x4 inverse,Vector3[] opening,bool left,bool toward,float hinge,float depth,Workspace memory,ref Result r)
    {
        var start=r.bottom;var end=r.top;var normal=new Vector2(-(end-start).y,(end-start).x).normalized;
        double sw=0,st=0,so=0,stt=0,sto=0;int found=0;
        for(int i=0;i<28;i++)
        {
            float t=.10f+.80f*(i+.5f)/28;var p=Vector2.Lerp(start,end,t);float peak=0;
            for(int j=-8;j<=8;j++)
            {var q=p+normal*(j*.5f);if(!Inside(f,q))continue;float g=Mathf.Abs(Gray(f,q.x+normal.x*.75f,q.y+normal.y*.75f)-Gray(f,q.x-normal.x*.75f,q.y-normal.y*.75f));peak=Mathf.Max(peak,g);}
            float sum=0,weight=0;
            if(peak>=24)for(int j=-8;j<=8;j++)
            {var q=p+normal*(j*.5f);if(!Inside(f,q))continue;float g=Mathf.Abs(Gray(f,q.x+normal.x*.75f,q.y+normal.y*.75f)-Gray(f,q.x-normal.x*.75f,q.y-normal.y*.75f));if(g>=peak*.85f){sum+=j*.5f*g;weight+=g;}}
            memory.weights[i]=0;if(weight<=0)continue;
            float offset=sum/weight,w=Mathf.Min(peak,128);memory.offsets[i]=offset;memory.weights[i]=w;
            sw+=w;st+=w*t;so+=w*offset;stt+=w*t*t;sto+=w*t*offset;found++;
        }
        if(found<20||sw<1){r.gate="edge_uncertain";return false;}
        double divisor=sw*stt-st*st;if(Math.Abs(divisor)<.0001){r.gate="edge_uncertain";return false;}
        float slope=(float)((sw*sto-st*so)/divisor),intercept=(float)((so-slope*st)/sw);double residual=0;
        for(int i=0;i<28;i++){float t=.10f+.80f*(i+.5f)/28,d=memory.offsets[i]-intercept-slope*t;residual+=memory.weights[i]*d*d;}
        r.edgeResidualPixels=(float)Math.Sqrt(residual/sw);
        if(r.edgeResidualPixels>1.0f){r.gate="edge_uncertain";return false;}
        var fittedStart=start+normal*intercept;var fittedEnd=end+normal*(intercept+slope);
        int bi=left?1:0,ti=left?3:2;
        float Cost(float angle,out Vector2 bottom,out Vector2 top)
        {
            PhysicalDoorLeafGeometry.Fill(opening,angle,left,toward,0,0,hinge,depth,memory.world);
            if(!Project(f,inverse,memory.world[bi],out bottom)||!Project(f,inverse,memory.world[ti],out top)){bottom=top=default;return 1e9f;}
            float a=LineDistance(Vector2.Lerp(bottom,top,.2f),fittedStart,fittedEnd),b=LineDistance(Vector2.Lerp(bottom,top,.8f),fittedStart,fittedEnd);return a*a+b*b;
        }
        float lo=Mathf.Max(0,r.angle-6),hi=Mathf.Min(120,r.angle+6);
        for(int i=0;i<13;i++){float a=lo+(hi-lo)/3,b=hi-(hi-lo)/3;if(Cost(a,out _,out _)<Cost(b,out _,out _))hi=b;else lo=a;}
        float best=(lo+hi)*.5f;Cost(best,out var bottomBest,out var topBest);
        Cost(best-1,out var lower,out _);Cost(best+1,out var upper,out _);
        float pixelsPerDegree=Mathf.Abs(Vector2.Dot(upper-lower,normal))*.5f;
        r.uncertaintyDegrees=Mathf.Max(.75f,r.edgeResidualPixels)/Mathf.Max(.001f,pixelsPerDegree);
        if(r.uncertaintyDegrees>3){r.gate="edge_uncertain";return false;}
        r.angle=best;r.bottom=bottomBest;r.top=topBest;return true;
    }
    public static Result Analyze(DoorCameraFrame f,Vector3[] opening,bool left,bool toward,float hingeOffset=0,float depthOffset=0,Workspace workspace=null)
    {
        long started=System.Diagnostics.Stopwatch.GetTimestamp();
        var r=new Result{gate="invalid_frame",time=f?.time??0};
        if(f==null||f.gray==null||f.width<16||f.height<16||f.gray.Length<f.width*f.height||f.fx<=0||f.fy<=0||!DoorQuadPlacement.HasFourFiniteCorners(opening))return r;
        var memory=workspace??new Workspace();var inverse=f.cameraToWorld.inverse;
        var fixedPixels=memory.fixedPixels;
        for(int i=0;i<4;i++)if(!Project(f,inverse,opening[i],out fixedPixels[i])||!Inside(f,fixedPixels[i])){r.gate="offscreen";return r;}
        if(Mathf.Min(Vector2.Distance(fixedPixels[0],fixedPixels[2]),Vector2.Distance(fixedPixels[1],fixedPixels[3]))<70||Vector2.Distance(fixedPixels[0],fixedPixels[1])<24){r.gate="too_small";return r;}
        var frameScores=memory.frameScores;frameScores[0]=Edge(f,fixedPixels[0],fixedPixels[1]);frameScores[1]=Edge(f,fixedPixels[2],fixedPixels[3]);frameScores[2]=Edge(f,fixedPixels[0],fixedPixels[2]);frameScores[3]=Edge(f,fixedPixels[1],fixedPixels[3]);
        Array.Sort(frameScores);r.frameSupport=(frameScores[1]+frameScores[2]+frameScores[3])/3;
        if(r.frameSupport<.40f){r.gate="frame_mismatch";return r;}
        var scores=memory.scores;Array.Clear(scores,0,scores.Length);var freeBottom=memory.bottom;var freeTop=memory.top;
        Array.Clear(freeBottom,0,freeBottom.Length);Array.Clear(freeTop,0,freeTop.Length);
        int best=0,bi=left?1:0,ti=left?3:2,hi=left?0:1,ht=left?2:3;
        var p=memory.pixels;var world=memory.world;
        for(int k=0;k<=60;k++)
        {
            if(!PhysicalDoorLeafGeometry.Fill(opening,k*2,left,toward,0,0,hingeOffset,depthOffset,world))continue;
            bool valid=true;for(int i=0;i<4;i++)valid&=Project(f,inverse,world[i],out p[i])&&Inside(f,p[i]);
            if(!valid)continue;
            // When the leaf is edge-on its outline does not constrain angle sufficiently.
            if(Vector2.Distance(p[bi],p[hi])<6)continue;
            // Static frame edges are not proof of a moving leaf. Closed frames stay occluded anyway.
            var middle=(p[bi]+p[ti])*.5f;
            if(LineDistance(middle,fixedPixels[hi],fixedPixels[ht])<7)continue;
            if(Vector2.Distance(p[bi],fixedPixels[bi])<5&&Vector2.Distance(p[ti],fixedPixels[ti])<5)continue;
            float free=Edge(f,p[bi],p[ti]);if(free<.50f)continue;
            float bottom=Edge(f,p[bi],p[hi],fixedPixels),top=Edge(f,p[ti],p[ht],fixedPixels);
            scores[k]=free>=.50f&&Mathf.Max(bottom,top)>=.30f?.60f*free+.20f*bottom+.20f*top:0;
            freeBottom[k]=p[bi];freeTop[k]=p[ti];if(scores[k]>scores[best])best=k;
        }
        float runner=0;for(int k=0;k<scores.Length;k++)if(Math.Abs(k-best)>=6&&scores[k]>runner){runner=scores[k];r.runnerAngle=k*2;}
        r.angle=best*2;r.score=scores[best];r.runner=runner;r.bottom=freeBottom[best];r.top=freeTop[best];
        r.accepted=r.score>=.60f&&r.score-runner>=.10f;
        r.gate=r.accepted?"matched":r.score<.60f?"leaf_not_found":"ambiguous";
        r.coarseAngle=r.angle;
        if(r.accepted)r.accepted=Refine(f,inverse,opening,left,toward,hingeOffset,depthOffset,memory,ref r);
        r.milliseconds=(float)((System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency);return r;
    }
}
