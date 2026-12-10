using System;

// Read-only measurement alignment. No command, control zero, target, or elapsed-motion input.
// Position timestamps are host receive times, not a claim of hardware capture synchronization.
public sealed class DoorAngleEvidence
{
    readonly float[] times=new float[128],positions=new float[128];
    int count,mode,revision,consistent,visualConsistent;string address="";
    bool left,toward,contextSet,pending,candidate;
    float hinge,depth,candidateOffset,candidateTime,referencePosition,referenceAngle;
    public string State {get;private set;}="not_locked";
    public int Generation {get;private set;}
    public bool HasReference {get;private set;}
    public bool ReferenceDisputed {get;private set;}
    public float ReferenceTime {get;private set;}=-1;
    public float Residual {get;private set;}
    public float VisionTime {get;private set;}=-1;
    public float VisionAngle {get;private set;}
    public bool VisionAccepted {get;private set;}
    string visionGate="waiting";
    public bool HasPositionMode=>mode>=1&&mode<=4&&!string.IsNullOrEmpty(address);
    float DegreesPerTick=>(mode<3?270f:180f)/2000f*((mode==1||mode==3)?1:-1)*-1;
    static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);

    // Re-zeroing the controls is deliberately absent from the measurement context.
    public bool SetContext(string board,int currentMode,int placement,bool hingeLeft,bool opensToward,float hingeOffset,float depthOffset)
    {
        board=board??"";
        if(contextSet&&string.Equals(board,address,StringComparison.OrdinalIgnoreCase)&&mode==currentMode&&revision==placement&&left==hingeLeft&&toward==opensToward&&hinge==hingeOffset&&depth==depthOffset)return false;
        contextSet=true;address=board;mode=currentMode;revision=placement;left=hingeLeft;toward=opensToward;hinge=hingeOffset;depth=depthOffset;
        Clear("context_changed");return true;
    }
    public void Clear(string reason)
    {
        Generation++;count=consistent=visualConsistent=0;HasReference=ReferenceDisputed=candidate=pending=false;ReferenceTime=VisionTime=-1;VisionAccepted=false;Residual=0;State=reason;
    }
    public bool ObservePosition(float receivedAt,int position)
    {
        if(!HasPositionMode||!Finite(receivedAt)||receivedAt<0||position<500||position>2500||(count>0&&receivedAt<=times[count-1]))return false;
        if(count==times.Length){Array.Copy(times,1,times,0,count-1);Array.Copy(positions,1,positions,0,count-1);count--;}
        times[count]=receivedAt;positions[count++]=position;return true;
    }
    public bool PositionAt(float capturedAt,out float position)
    {
        position=0;if(!Finite(capturedAt)||count==0||capturedAt<times[0]||capturedAt>times[count-1])return false;
        for(int i=0;i<count;i++)
        {
            if(capturedAt==times[i]){position=positions[i];return true;}
            if(i>0&&capturedAt<times[i])
            {
                float span=times[i]-times[i-1];if(span>.35f)return false;
                position=positions[i-1]+(positions[i]-positions[i-1])*(capturedAt-times[i-1])/span;return true;
            }
        }
        return false;
    }
    public bool AngleAt(float capturedAt,out float angle)
    {
        angle=0;if(!HasReference||!PositionAt(capturedAt,out var position))return false;
        angle=referenceAngle+(position-referencePosition)*DegreesPerTick;return Finite(angle);
    }
    public bool CurrentAngle(float now,out float angle,out float receivedAt)
    {
        angle=0;receivedAt=-1;
        if(!HasReference||ReferenceDisputed||!HasPositionMode||count==0||!Finite(now))return false;
        receivedAt=times[count-1];if(now<receivedAt||now-receivedAt>.25f)return false;
        angle=referenceAngle+(positions[count-1]-referencePosition)*DegreesPerTick;return Finite(angle);
    }
    public bool SubmitVision(float capturedAt,float angle,bool accepted,string gate,float now)
    {
        if(!Finite(now)||!Finite(capturedAt)||capturedAt<0||capturedAt>now||capturedAt<=VisionTime)return false;
        bool consecutive=VisionAccepted&&capturedAt-VisionTime<=.35f;
        VisionTime=capturedAt;VisionAngle=angle;VisionAccepted=accepted&&Finite(angle)&&angle>=0&&angle<=120;visionGate=accepted&&!VisionAccepted?"invalid_visual_angle":gate;
        visualConsistent=VisionAccepted?(consecutive?Math.Min(visualConsistent+1,2):1):0;
        pending=true;Process(now);return true;
    }
    public bool IndependentAngle(float now,out float angle,out float capturedAt)
    {
        angle=0;capturedAt=-1;
        if(!contextSet||revision<0||visualConsistent<2||!VisionAccepted||ReferenceDisputed||!Finite(now)||now<VisionTime||now-VisionTime>.25f)return false;
        angle=VisionAngle;capturedAt=VisionTime;return true;
    }
    public void InvalidateVision(string reason)
    {
        Generation++;visualConsistent=0;VisionAccepted=false;Reject(reason);
    }
    public void Reject(string reason){pending=candidate=false;consistent=0;State=reason;}
    public void Process(float now)
    {
        if(!Finite(now))return;
        if(VisionTime>=0&&(now<VisionTime||now-VisionTime>.6f)){Reject("image_stale");return;}
        if(!pending)return;
        if(!VisionAccepted){Reject(visionGate??"invalid_image");return;}
        if(!HasPositionMode){Reject("position_unavailable");return;}
        // Wait for the following real reply instead of holding a previous value at image time.
        if(!PositionAt(VisionTime,out var atCapture)){consistent=0;State="angle_history";return;}
        pending=false;
        if(!HasReference)
        {
            float offset=VisionAngle-atCapture*DegreesPerTick;
            if(candidate&&VisionTime-candidateTime<=.6f&&Math.Abs(offset-candidateOffset)<=6)
            {
                referencePosition=atCapture;referenceAngle=atCapture*DegreesPerTick+(offset+candidateOffset)*.5f;
                ReferenceTime=VisionTime;HasReference=true;candidate=false;consistent=0;State="aligned";
            }
            else{candidate=true;candidateOffset=offset;candidateTime=VisionTime;State="aligning";}
            return;
        }
        Residual=VisionAngle-(referenceAngle+(atCapture-referencePosition)*DegreesPerTick);
        if(Math.Abs(Residual)>6){consistent=0;ReferenceDisputed=true;State="disagree";}
        else{consistent++;State=consistent>=2?"verified":"checking";if(consistent>=2)ReferenceDisputed=false;}
    }
    public bool Verified(float now)=>State=="verified"&&Finite(now)&&now>=VisionTime&&now-VisionTime<=.6f;
}
