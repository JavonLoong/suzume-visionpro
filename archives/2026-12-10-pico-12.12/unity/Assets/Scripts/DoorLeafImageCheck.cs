using System;
using UnityEngine;

// Pure image/geometry check. It has no servo angle input, controller access or placement setter.
// Scores the projected moving free edge plus top/bottom edges over the full 0..120 degree range.
public static class DoorLeafImageCheck
{
    // One instance per in-flight image worker; never shared across concurrent checks.
    public sealed class Workspace
    {
        internal const int MaxSteps=241;
        internal readonly Vector2[] fixedPixels=new Vector2[4],pixels=new Vector2[4],bottom=new Vector2[MaxSteps],top=new Vector2[MaxSteps];
        internal readonly float[] frameScores=new float[4],scores=new float[MaxSteps];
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
    static bool InBounds(DoorCameraFrame f,float x,float y)=>x>=0&&y>=0&&x<f.width-1&&y<f.height-1;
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
    static bool OnFixedFrame(Vector2 p,Vector2[] frame,float margin)
    {return frame!=null&&(SegmentDistance(p,frame[0],frame[1])<margin||SegmentDistance(p,frame[2],frame[3])<margin||SegmentDistance(p,frame[0],frame[2])<margin||SegmentDistance(p,frame[1],frame[3])<margin);}
    static float Edge(DoorCameraFrame f,Vector2 a,Vector2 b,Vector2[] exclude=null,int maxShift=1,float shiftStep=1f,float frameMargin=6f,float probeOffset=1.6f)
    {
        if(!Inside(f,a)||!Inside(f,b)||Vector2.Distance(a,b)<8)return 0;
        var n=new Vector2(-(b-a).y,(b-a).x).normalized;float total=0;int count=28;
        float nx=n.x*probeOffset,ny=n.y*probeOffset;
        // Ignore junctions: an unrelated bright screw/corner cannot dominate a whole edge.
        for(int i=0;i<count;i++)
        {
            var p=Vector2.Lerp(a,b,.10f+.80f*(i+.5f)/count);float best=0;
            // A static frame line contributes no evidence for a moving top/bottom edge.
            if(OnFixedFrame(p,exclude,frameMargin))continue;
            for(int shift=-maxShift;shift<=maxShift;shift++)
            {
                var q=p+n*(shift*shiftStep);
                float x1=q.x+nx,y1=q.y+ny,x2=q.x-nx,y2=q.y-ny;
                if(!InBounds(f,x1,y1)||!InBounds(f,x2,y2))continue;
                float contrast=Mathf.Abs(Gray(f,x1,y1)-Gray(f,x2,y2));
                best=Mathf.Max(best,Mathf.Clamp01((contrast-12)/48));
            }
            total+=best;
        }
        return total/count;
    }
    // Refine the image edge itself after coarse acceptance. Never admit a rejected candidate.
    static bool Refine(DoorCameraFrame f,Matrix4x4 inverse,Vector3[] opening,bool left,bool toward,float hinge,float depth,float halfStepPx,Workspace memory,ref Result r)
    {
        var start=r.bottom;var end=r.top;var normal=new Vector2(-(end-start).y,(end-start).x).normalized;
        float refineStep=Mathf.Clamp(Mathf.Max(.5f,halfStepPx*.16f),.5f,1.25f);
        float resScale=Mathf.Clamp(f.width/1280f,1f,2f);
        float gxOff=normal.x*(.75f*resScale),gyOff=normal.y*(.75f*resScale);
        double sw=0,st=0,so=0,stt=0,sto=0;int found=0;
        for(int i=0;i<28;i++)
        {
            float t=.10f+.80f*(i+.5f)/28;var p=Vector2.Lerp(start,end,t);float peak=0;
            for(int j=-8;j<=8;j++)
            {
                var q=p+normal*(j*refineStep);
                float x1=q.x+gxOff,y1=q.y+gyOff,x2=q.x-gxOff,y2=q.y-gyOff;
                if(!InBounds(f,x1,y1)||!InBounds(f,x2,y2))continue;
                float g=Mathf.Abs(Gray(f,x1,y1)-Gray(f,x2,y2));peak=Mathf.Max(peak,g);
            }
            float sum=0,weight=0;
            if(peak>=24)for(int j=-8;j<=8;j++)
            {
                var q=p+normal*(j*refineStep);
                float x1=q.x+gxOff,y1=q.y+gyOff,x2=q.x-gxOff,y2=q.y-gyOff;
                if(!InBounds(f,x1,y1)||!InBounds(f,x2,y2))continue;
                float g=Mathf.Abs(Gray(f,x1,y1)-Gray(f,x2,y2));if(g>=peak*.85f){sum+=j*refineStep*g;weight+=g;}
            }
            memory.weights[i]=0;if(weight<=0)continue;
            float offset=sum/weight,w=Mathf.Min(peak,128);memory.offsets[i]=offset;memory.weights[i]=w;
            sw+=w;st+=w*t;so+=w*offset;stt+=w*t*t;sto+=w*t*offset;found++;
        }
        if(found<20||sw<1){r.gate="edge_uncertain";return false;}
        double divisor=sw*stt-st*st;if(Math.Abs(divisor)<.0001){r.gate="edge_uncertain";return false;}
        float slope=(float)((sw*sto-st*so)/divisor),intercept=(float)((so-slope*st)/sw);double residual=0;
        for(int i=0;i<28;i++){float t=.10f+.80f*(i+.5f)/28,d=memory.offsets[i]-intercept-slope*t;residual+=memory.weights[i]*d*d;}
        r.edgeResidualPixels=(float)Math.Sqrt(residual/sw);
        float maxResidualPx=Mathf.Clamp(f.width/1280f,1.0f,2.0f);
        if(r.edgeResidualPixels>maxResidualPx){r.gate="edge_uncertain";return false;}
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
        float resScale=Mathf.Clamp(f.width/1280f,1f,2f);
        float probeOffset=1.6f*resScale;
        int frameShift=Mathf.Clamp(Mathf.RoundToInt(resScale),1,2);
        int bi=left?1:0,ti=left?3:2,hi=left?0:1,ht=left?2:3;
        var frameScores=memory.frameScores;
        frameScores[0]=Edge(f,fixedPixels[0],fixedPixels[1],null,frameShift,1f,6f,probeOffset);
        frameScores[1]=Edge(f,fixedPixels[2],fixedPixels[3],null,frameShift,1f,6f,probeOffset);
        frameScores[2]=Edge(f,fixedPixels[0],fixedPixels[2],null,frameShift,1f,6f,probeOffset);
        frameScores[3]=Edge(f,fixedPixels[1],fixedPixels[3],null,frameShift,1f,6f,probeOffset);
        float hingeSupport=left?frameScores[2]:frameScores[3];
        Array.Sort(frameScores);r.frameSupport=(frameScores[1]+frameScores[2]+frameScores[3])/3;
        bool hasFullFrame=r.frameSupport>=.40f;
        bool hasHingeOnly=!hasFullFrame&&hingeSupport>=.40f;
        if(!hasFullFrame&&!hasHingeOnly){r.gate="frame_mismatch";return r;}
        if(hasHingeOnly)r.frameSupport=Math.Max(r.frameSupport,hingeSupport);
        // Adapt coarse angular step and normal search reach to projected door width so
        // close-up 2048px full-scale or miniature doors never miss sharp edges between steps.
        float frameWidthPx=Mathf.Max(Vector2.Distance(fixedPixels[0],fixedPixels[1]),Vector2.Distance(fixedPixels[2],fixedPixels[3]));
        float stepDeg=frameWidthPx>320f?.5f:frameWidthPx>170f?1f:2f;
        int stepCount=frameWidthPx>320f?241:frameWidthPx>170f?121:61;
        float halfStepPx=.5f*stepDeg*frameWidthPx*.022f;
        int freeShift=halfStepPx<=2.1f?1:halfStepPx<=3.3f?2:halfStepPx<=5.2f?3:4;
        float freeShiftStep=halfStepPx>5.2f?1.5f:1f;
        int sideShift=Mathf.Max(1,(freeShift+1)/2);
        float frameMargin=Mathf.Clamp(frameWidthPx*.02f,6f,12f);
        float staticGuardPx=5f+(freeShift*freeShiftStep-1f)*1.5f+probeOffset-1.6f;
        var scores=memory.scores;Array.Clear(scores,0,stepCount);var freeBottom=memory.bottom;var freeTop=memory.top;
        Array.Clear(freeBottom,0,stepCount);Array.Clear(freeTop,0,stepCount);
        int best=0;
        var p=memory.pixels;var world=memory.world;
        var sideExclude=hasHingeOnly?null:fixedPixels;
        float minFree=hasHingeOnly?.55f:.50f;
        for(int k=0;k<stepCount;k++)
        {
            if(!PhysicalDoorLeafGeometry.Fill(opening,k*stepDeg,left,toward,0,0,hingeOffset,depthOffset,world))continue;
            bool valid=true;for(int i=0;i<4;i++)valid&=Project(f,inverse,world[i],out p[i])&&Inside(f,p[i]);
            if(!valid)continue;
            // When the leaf is edge-on its outline does not constrain angle sufficiently.
            if(Vector2.Distance(p[bi],p[hi])<6)continue;
            // Static frame edges are not proof of a moving leaf. Closed frames stay occluded anyway.
            var middle=(p[bi]+p[ti])*.5f;
            if(LineDistance(middle,fixedPixels[hi],fixedPixels[ht])<7)continue;
            if(Vector2.Distance(p[bi],fixedPixels[bi])<staticGuardPx&&Vector2.Distance(p[ti],fixedPixels[ti])<staticGuardPx)continue;
            float free=Edge(f,p[bi],p[ti],null,freeShift,freeShiftStep,frameMargin,probeOffset);if(free<minFree)continue;
            float bottom=Edge(f,p[bi],p[hi],sideExclude,sideShift,1f,frameMargin,probeOffset),top=Edge(f,p[ti],p[ht],sideExclude,sideShift,1f,frameMargin,probeOffset);
            bool sidesOk=hasHingeOnly?(bottom>=.30f&&top>=.30f):Mathf.Max(bottom,top)>=.30f;
            scores[k]=sidesOk?.60f*free+.20f*bottom+.20f*top:0;
            freeBottom[k]=p[bi];freeTop[k]=p[ti];if(scores[k]>scores[best])best=k;
        }
        int minRunnerSteps=Mathf.Max(1,Mathf.RoundToInt(12f/stepDeg));
        float runner=0;for(int k=0;k<stepCount;k++)if(Math.Abs(k-best)>=minRunnerSteps&&scores[k]>runner){runner=scores[k];r.runnerAngle=k*stepDeg;}
        r.angle=best*stepDeg;r.score=scores[best];r.runner=runner;r.bottom=freeBottom[best];r.top=freeTop[best];
        r.accepted=r.score>=.60f&&r.score-runner>=.10f;
        r.gate=r.accepted?"matched":r.score<.60f?"leaf_not_found":"ambiguous";
        r.coarseAngle=r.angle;
        if(r.accepted)r.accepted=Refine(f,inverse,opening,left,toward,hingeOffset,depthOffset,halfStepPx,memory,ref r);
        r.milliseconds=(float)((System.Diagnostics.Stopwatch.GetTimestamp()-started)*1000.0/System.Diagnostics.Stopwatch.Frequency);return r;
    }
}
