using System;
using UnityEngine;

// Pure image/geometry check. It has no servo angle input, controller access or placement setter.
// Scores the projected moving free edge plus top/bottom edges over the full 0..120 degree range.
public static class DoorLeafImageBaseline
{
    [Serializable] public struct Result
    {
        public bool accepted;public string gate;public float angle,score,runner,runnerAngle,frameSupport,time,milliseconds;
        public Vector2 bottom,top;
    }
    public static bool Project(DoorCameraFrame f,Vector3 world,out Vector2 pixel)
    {
        var p=f.cameraToWorld.inverse.MultiplyPoint3x4(world);pixel=default;
        if(p.z<=.025f)return false;
        pixel=new Vector2(f.fx*p.x/p.z+f.cx,f.cy-f.fy*p.y/p.z);
        return !float.IsNaN(pixel.x+pixel.y)&&!float.IsInfinity(pixel.x+pixel.y);
    }
    static bool Inside(DoorCameraFrame f,Vector2 p)=>p.x>=4&&p.y>=4&&p.x<f.width-4&&p.y<f.height-4;
    static float LineDistance(Vector2 p,Vector2 a,Vector2 b){var d=b-a;return Mathf.Abs(d.x*(p-a).y-d.y*(p-a).x)/Mathf.Max(1,d.magnitude);}
    static float Gray(DoorCameraFrame f,Vector2 p)
    {
        int x=(int)p.x,y=(int)p.y;float a=p.x-x,b=p.y-y;int at=y*f.width+x;
        return Mathf.Lerp(Mathf.Lerp(f.gray[at],f.gray[at+1],a),Mathf.Lerp(f.gray[at+f.width],f.gray[at+f.width+1],a),b);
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
                float contrast=Mathf.Abs(Gray(f,q+n*1.6f)-Gray(f,q-n*1.6f));
                best=Mathf.Max(best,Mathf.Clamp01((contrast-12)/48));
            }
            total+=best;
        }
        return total/count;
    }
    public static Result Analyze(DoorCameraFrame f,Vector3[] opening,bool left,bool toward,float hingeOffset=0,float depthOffset=0)
    {
        var timer=System.Diagnostics.Stopwatch.StartNew();
        var r=new Result{gate="invalid_frame",time=f?.time??0};
        if(f==null||f.gray==null||f.width<16||f.height<16||f.gray.Length<f.width*f.height||f.fx<=0||f.fy<=0||!DoorQuadPlacement.HasFourFiniteCorners(opening))return r;
        var fixedPixels=new Vector2[4];
        for(int i=0;i<4;i++)if(!Project(f,opening[i],out fixedPixels[i])||!Inside(f,fixedPixels[i])){r.gate="offscreen";return r;}
        if(Mathf.Min(Vector2.Distance(fixedPixels[0],fixedPixels[2]),Vector2.Distance(fixedPixels[1],fixedPixels[3]))<70||Vector2.Distance(fixedPixels[0],fixedPixels[1])<24){r.gate="too_small";return r;}
        var frameScores=new[]{Edge(f,fixedPixels[0],fixedPixels[1]),Edge(f,fixedPixels[2],fixedPixels[3]),Edge(f,fixedPixels[0],fixedPixels[2]),Edge(f,fixedPixels[1],fixedPixels[3])};
        Array.Sort(frameScores);r.frameSupport=(frameScores[1]+frameScores[2]+frameScores[3])/3;
        if(r.frameSupport<.40f){r.gate="frame_mismatch";return r;}
        var scores=new float[61];var freeBottom=new Vector2[61];var freeTop=new Vector2[61];
        int best=0,bi=left?1:0,ti=left?3:2,hi=left?0:1,ht=left?2:3;
        var p=new Vector2[4];
        for(int k=0;k<=60;k++)
        {
            var world=PhysicalDoorLeafGeometry.Vertices(opening,k*2,left,toward,0,0,hingeOffset,depthOffset);
            bool valid=true;for(int i=0;i<4;i++)valid&=Project(f,world[i],out p[i])&&Inside(f,p[i]);
            if(!valid)continue;
            // When the leaf is edge-on its outline does not constrain angle sufficiently.
            if(Vector2.Distance(p[bi],p[hi])<6)continue;
            float free=Edge(f,p[bi],p[ti]),bottom=Edge(f,p[bi],p[hi],fixedPixels),top=Edge(f,p[ti],p[ht],fixedPixels);
            // Static frame edges are not proof of a moving leaf. Closed frames stay occluded anyway.
            var middle=(p[bi]+p[ti])*.5f;
            if(LineDistance(middle,fixedPixels[hi],fixedPixels[ht])<7)continue;
            if(Vector2.Distance(p[bi],fixedPixels[bi])<5&&Vector2.Distance(p[ti],fixedPixels[ti])<5)continue;
            scores[k]=free>=.50f&&Mathf.Max(bottom,top)>=.30f?.60f*free+.20f*bottom+.20f*top:0;
            freeBottom[k]=p[bi];freeTop[k]=p[ti];if(scores[k]>scores[best])best=k;
        }
        float runner=0;for(int k=0;k<scores.Length;k++)if(Math.Abs(k-best)>=6&&scores[k]>runner){runner=scores[k];r.runnerAngle=k*2;}
        r.angle=best*2;r.score=scores[best];r.runner=runner;r.bottom=freeBottom[best];r.top=freeTop[best];
        r.accepted=r.score>=.60f&&r.score-runner>=.10f;
        r.gate=r.accepted?"matched":r.score<.60f?"leaf_not_found":"ambiguous";
        r.milliseconds=(float)timer.Elapsed.TotalMilliseconds;return r;
    }
}
