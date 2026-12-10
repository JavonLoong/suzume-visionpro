using System;

// Read-only measurement alignment. No command, control zero, target, or elapsed-motion input.
// Position timestamps are host receive times, not a claim of hardware capture synchronization.
public sealed class DoorAngleEvidence
{
    const float ServoFreshSeconds=1.2f;
    const float PositionSpanSeconds=.8f;
    const float PositionExtrapolateSeconds=.20f;
    const float IndependentVisionFreshSeconds=1.5f;
    const float ConsecutiveVisionGapSeconds=.75f;
    const float VisionProcessFreshSeconds=1.8f;
    const float AlignmentCandidateGapSeconds=1.2f;
    const float QuasiStationaryWindowSeconds=.45f;
    const float QuasiStationaryMaxDeltaDegrees=1.2f;
    const float AgreementThresholdDegrees=6f;
    const float LargeDisputeThresholdDegrees=15f;
    const int OverrideDisputeFrames=3;
    const float OverrideMinSpanSeconds=.45f;

    readonly float[] times=new float[128],positions=new float[128];
    readonly float[] calTimes=new float[64],calAngles=new float[64];
    int count,calCount,mode,revision,consistent,visualConsistent;string address="";
    bool left,toward,contextSet,pending,candidate;
    float hinge,depth,candidateOffset,candidateTime,referencePosition,referenceAngle;
    float calibratedBias,referenceBias,lastAcceptedVisionTime=-1,disputeStartTime=-1,lastDisputeTime=-1;
    public string State {get;private set;}="not_locked";
    public int Generation {get;private set;}
    public bool HasReference {get;private set;}
    public bool ReferenceDisputed {get;private set;}
    public float ReferenceTime {get;private set;}=-1;
    public float Residual {get;private set;}
    public float VisionTime {get;private set;}=-1;
    public float VisionAngle {get;private set;}
    public bool VisionAccepted {get;private set;}
    public float BiasDegrees {get;private set;}
    public int ConsecutiveDisputeCount {get;private set;}
    string visionGate="waiting";
    public bool HasPositionMode=>mode>=1&&mode<=4&&!string.IsNullOrEmpty(address);
    float DegreesPerTick=>(mode<3?270f:180f)/2000f*((mode==1||mode==3)?1:-1)*(DoorMotionSettings.Clockwise?1f:-1f);
    static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
    static float Clamp(float value,float min,float max)=>value<min?min:value>max?max:value;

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
        Generation++;count=calCount=consistent=visualConsistent=ConsecutiveDisputeCount=0;
        HasReference=ReferenceDisputed=candidate=pending=false;
        ReferenceTime=VisionTime=lastAcceptedVisionTime=disputeStartTime=lastDisputeTime=-1;VisionAccepted=false;
        Residual=BiasDegrees=calibratedBias=referenceBias=0;State=reason;
    }
    public bool ObservePosition(float receivedAt,int position)
    {
        if(!HasPositionMode||!Finite(receivedAt)||receivedAt<0||position<500||position>2500||(count>0&&receivedAt<=times[count-1]))return false;
        if(count==times.Length){Array.Copy(times,1,times,0,count-1);Array.Copy(positions,1,positions,0,count-1);count--;}
        times[count]=receivedAt;positions[count++]=position;return true;
    }
    public bool ObserveCalibratedAngle(float receivedAt,float openDegrees)
    {
        if(!Finite(receivedAt)||receivedAt<0||!Finite(openDegrees)||openDegrees<-20f||openDegrees>140f||(calCount>0&&receivedAt<=calTimes[calCount-1]))return false;
        if(calCount==calTimes.Length){Array.Copy(calTimes,1,calTimes,0,calCount-1);Array.Copy(calAngles,1,calAngles,0,calCount-1);calCount--;}
        calTimes[calCount]=receivedAt;calAngles[calCount++]=openDegrees;return true;
    }
    public bool TryCalibratedServoAngle(float now,out float angle,out float receivedAt)
    {
        angle=0;receivedAt=-1;
        if(calCount==0||!Finite(now))return false;
        receivedAt=calTimes[calCount-1];
        if(now<receivedAt||now-receivedAt>ServoFreshSeconds)return false;
        angle=calAngles[calCount-1]+calibratedBias;
        return Finite(angle);
    }
    public void ResetCalibratedChannel()
    {
        calCount=0;calibratedBias=0f;BiasDegrees=HasReference?referenceBias:0f;
    }
    static bool TrySampleBuffer(float[] ts,float[] vals,int n,float capturedAt,float minVal,float maxVal,out float value)
    {
        value=0;if(!Finite(capturedAt)||n==0)return false;
        if(capturedAt<ts[0])
        {
            float dt=ts[0]-capturedAt;if(dt>PositionExtrapolateSeconds)return false;
            if(n>=2)
            {
                float span=ts[1]-ts[0];
                value=span>0f&&span<=PositionSpanSeconds?Clamp(vals[0]-(vals[1]-vals[0])*(dt/span),minVal,maxVal):vals[0];
            }
            else value=vals[0];
            return Finite(value);
        }
        if(capturedAt>ts[n-1])
        {
            float dt=capturedAt-ts[n-1];if(dt>PositionExtrapolateSeconds)return false;
            if(n>=2)
            {
                float span=ts[n-1]-ts[n-2];
                value=span>0f&&span<=PositionSpanSeconds?Clamp(vals[n-1]+(vals[n-1]-vals[n-2])*(dt/span),minVal,maxVal):vals[n-1];
            }
            else value=vals[n-1];
            return Finite(value);
        }
        for(int i=0;i<n;i++)
        {
            if(capturedAt==ts[i]){value=vals[i];return Finite(value);}
            if(i>0&&capturedAt<ts[i])
            {
                float span=ts[i]-ts[i-1];if(span>PositionSpanSeconds)return false;
                value=vals[i-1]+(vals[i]-vals[i-1])*(capturedAt-ts[i-1])/span;return Finite(value);
            }
        }
        return false;
    }
    public bool PositionAt(float capturedAt,out float position)=>TrySampleBuffer(times,positions,count,capturedAt,500f,2500f,out position);
    public bool AngleAt(float capturedAt,out float angle)
    {
        angle=0;if(!HasReference||!PositionAt(capturedAt,out var position))return false;
        angle=referenceAngle+(position-referencePosition)*DegreesPerTick+referenceBias;return Finite(angle);
    }
    public bool CurrentAngle(float now,out float angle,out float receivedAt)
    {
        angle=0;receivedAt=-1;
        if(!HasReference||ReferenceDisputed||!HasPositionMode||count==0||!Finite(now))return false;
        receivedAt=times[count-1];if(now<receivedAt||now-receivedAt>ServoFreshSeconds)return false;
        angle=referenceAngle+(positions[count-1]-referencePosition)*DegreesPerTick+referenceBias;return Finite(angle);
    }
    public bool TryAlignedAngleIgnoringDispute(float now,out float angle,out float receivedAt)
    {
        angle=0;receivedAt=-1;
        if(!HasReference||!HasPositionMode||count==0||!Finite(now))return false;
        receivedAt=times[count-1];if(now<receivedAt||now-receivedAt>ServoFreshSeconds)return false;
        angle=referenceAngle+(positions[count-1]-referencePosition)*DegreesPerTick+referenceBias;return Finite(angle);
    }
    public bool SubmitVision(float capturedAt,float angle,bool accepted,string gate,float now)
    {
        if(!Finite(now)||!Finite(capturedAt)||capturedAt<0||capturedAt>now||capturedAt<=VisionTime)return false;
        if(lastAcceptedVisionTime>=0&&(capturedAt<lastAcceptedVisionTime||capturedAt-lastAcceptedVisionTime>VisionProcessFreshSeconds))
        {
            ConsecutiveDisputeCount=0;ReferenceDisputed=false;disputeStartTime=lastDisputeTime=-1;
        }
        bool consecutive=VisionAccepted&&capturedAt-VisionTime<=ConsecutiveVisionGapSeconds;
        VisionTime=capturedAt;VisionAngle=angle;VisionAccepted=accepted&&Finite(angle)&&angle>=0&&angle<=120;visionGate=accepted&&!VisionAccepted?"invalid_visual_angle":gate;
        if(VisionAccepted)lastAcceptedVisionTime=capturedAt;
        visualConsistent=VisionAccepted?(consecutive?Math.Min(visualConsistent+1,2):1):0;
        pending=true;Process(now);return true;
    }
    public bool IndependentAngle(float now,out float angle,out float capturedAt)
    {
        angle=0;capturedAt=-1;
        if(!contextSet||revision<0||visualConsistent<2||!VisionAccepted||ReferenceDisputed||!Finite(now)||now<VisionTime||now-VisionTime>IndependentVisionFreshSeconds)return false;
        angle=VisionAngle;capturedAt=VisionTime;return true;
    }
    public bool VisionOverride(float now,out float angle,out float capturedAt)
    {
        angle=0;capturedAt=-1;
        if(!contextSet||revision<0||!VisionAccepted||State!="vision_override"||ConsecutiveDisputeCount<OverrideDisputeFrames||disputeStartTime<0||lastDisputeTime<0||lastDisputeTime-disputeStartTime<OverrideMinSpanSeconds||!Finite(now)||now<lastDisputeTime||now-lastDisputeTime>IndependentVisionFreshSeconds)return false;
        angle=VisionAngle;capturedAt=lastDisputeTime;return true;
    }
    public bool VisionFresh(float now,float maxAge=VisionProcessFreshSeconds)
        =>VisionAccepted&&Finite(now)&&VisionTime>=0&&now>=VisionTime&&now-VisionTime<=maxAge;
    public void InvalidateVision(string reason)
    {
        Generation++;visualConsistent=0;VisionAccepted=false;ConsecutiveDisputeCount=0;ReferenceDisputed=false;lastAcceptedVisionTime=disputeStartTime=lastDisputeTime=-1;Reject(reason);
    }
    public void Reject(string reason){pending=candidate=false;consistent=0;State=reason;}
    static bool IsQuasiStationary(float[] ts,float[] vals,int n,float atTime,float scaleToDeg)
    {
        if(n<2||!Finite(atTime))return false;
        float windowStart=atTime-QuasiStationaryWindowSeconds;
        if(ts[0]>windowStart+.02f||ts[n-1]<atTime-PositionExtrapolateSeconds)return false;
        float minVal=float.PositiveInfinity,maxVal=float.NegativeInfinity,lastT=float.NegativeInfinity;
        int samples=0;
        for(int i=0;i<n;i++)
        {
            float t=ts[i];
            if(t>atTime+PositionExtrapolateSeconds)break;
            if(t<windowStart)
            {
                if(i+1<n&&ts[i+1]>=windowStart)
                {
                    float span=ts[i+1]-t;if(span<=0f||span>PositionSpanSeconds)return false;
                    float interp=vals[i]+(vals[i+1]-vals[i])*(windowStart-t)/span;
                    minVal=maxVal=interp;lastT=windowStart;samples=1;
                }
                continue;
            }
            if(samples>0&&t-lastT>PositionSpanSeconds)return false;
            if(vals[i]<minVal)minVal=vals[i];
            if(vals[i]>maxVal)maxVal=vals[i];
            lastT=t;samples++;
        }
        if(samples<2||lastT-windowStart<QuasiStationaryWindowSeconds-PositionExtrapolateSeconds)return false;
        return Math.Abs(maxVal-minVal)*Math.Abs(scaleToDeg)<=QuasiStationaryMaxDeltaDegrees;
    }
    void UpdateQuasiStationaryBias(float capturedAt,float visionAngle)
    {
        if(calCount>=2&&TrySampleBuffer(calTimes,calAngles,calCount,capturedAt,-20f,140f,out var calAtCapture)
            &&IsQuasiStationary(calTimes,calAngles,calCount,capturedAt,1f))
        {
            float error=visionAngle-(calAtCapture+calibratedBias);
            if(Math.Abs(error)<=LargeDisputeThresholdDegrees)
            {
                calibratedBias=Clamp(calibratedBias+.25f*error,-12f,12f);
                BiasDegrees=calibratedBias;
            }
        }
        if(HasReference&&count>=2&&PositionAt(capturedAt,out var posAtCapture)
            &&IsQuasiStationary(times,positions,count,capturedAt,DegreesPerTick))
        {
            float predicted=referenceAngle+(posAtCapture-referencePosition)*DegreesPerTick+referenceBias;
            float error=visionAngle-predicted;
            if(Math.Abs(error)<=AgreementThresholdDegrees)
            {
                referenceBias=Clamp(referenceBias+.25f*error,-6f,6f);
                if(calCount==0)BiasDegrees=referenceBias;
            }
        }
    }
    public void Process(float now)
    {
        if(!Finite(now))return;
        if(lastAcceptedVisionTime>=0&&(now<lastAcceptedVisionTime||now-lastAcceptedVisionTime>VisionProcessFreshSeconds))
        {
            ConsecutiveDisputeCount=0;ReferenceDisputed=false;disputeStartTime=lastDisputeTime=-1;
        }
        if(VisionTime>=0&&(now<VisionTime||now-VisionTime>VisionProcessFreshSeconds))
        {
            ConsecutiveDisputeCount=0;ReferenceDisputed=false;disputeStartTime=lastDisputeTime=-1;
            Reject("image_stale");return;
        }
        if(!pending)return;
        if(!VisionAccepted){Reject(visionGate??"invalid_image");return;}
        if(!HasPositionMode)
        {
            if(calCount>0&&TrySampleBuffer(calTimes,calAngles,calCount,VisionTime,-20f,140f,out var calAt))
            {
                Residual=VisionAngle-(calAt+calibratedBias);
                if(Math.Abs(Residual)>LargeDisputeThresholdDegrees)
                {
                    ReferenceDisputed=true;
                    if(ConsecutiveDisputeCount==0)disputeStartTime=VisionTime;
                    lastDisputeTime=VisionTime;
                    ConsecutiveDisputeCount++;pending=false;
                    bool overrideReady=ConsecutiveDisputeCount>=OverrideDisputeFrames&&disputeStartTime>=0&&lastDisputeTime-disputeStartTime>=OverrideMinSpanSeconds;
                    State=overrideReady?"vision_override":"disagree";
                    return;
                }
                ConsecutiveDisputeCount=0;ReferenceDisputed=false;disputeStartTime=lastDisputeTime=-1;
                UpdateQuasiStationaryBias(VisionTime,VisionAngle);
            }
            Reject("position_unavailable");return;
        }
        // Bracket or bounded-extrapolate real servo position replies at image capture time.
        if(!PositionAt(VisionTime,out var atCapture)){consistent=0;State="angle_history";return;}
        pending=false;
        if(!HasReference)
        {
            if(calCount>0&&TrySampleBuffer(calTimes,calAngles,calCount,VisionTime,-20f,140f,out var calAt))
            {
                float calError=VisionAngle-(calAt+calibratedBias);
                if(Math.Abs(calError)<=LargeDisputeThresholdDegrees)UpdateQuasiStationaryBias(VisionTime,VisionAngle);
            }
            float offset=VisionAngle-atCapture*DegreesPerTick;
            if(candidate&&VisionTime-candidateTime<=AlignmentCandidateGapSeconds&&Math.Abs(offset-candidateOffset)<=AgreementThresholdDegrees)
            {
                referencePosition=atCapture;referenceAngle=atCapture*DegreesPerTick+(offset+candidateOffset)*.5f;
                ReferenceTime=VisionTime;HasReference=true;candidate=false;consistent=0;referenceBias=0f;
                ConsecutiveDisputeCount=0;ReferenceDisputed=false;disputeStartTime=lastDisputeTime=-1;State="aligned";
            }
            else{candidate=true;candidateOffset=offset;candidateTime=VisionTime;State="aligning";}
            return;
        }
        Residual=VisionAngle-(referenceAngle+(atCapture-referencePosition)*DegreesPerTick+referenceBias);
        if(Math.Abs(Residual)>AgreementThresholdDegrees)
        {
            consistent=0;ReferenceDisputed=true;
            if(Math.Abs(Residual)>LargeDisputeThresholdDegrees)
            {
                if(ConsecutiveDisputeCount==0)disputeStartTime=VisionTime;
                lastDisputeTime=VisionTime;
                ConsecutiveDisputeCount++;
                bool overrideReady=ConsecutiveDisputeCount>=OverrideDisputeFrames&&disputeStartTime>=0&&lastDisputeTime-disputeStartTime>=OverrideMinSpanSeconds;
                State=overrideReady?"vision_override":"disagree";
            }
            else{ConsecutiveDisputeCount=0;disputeStartTime=lastDisputeTime=-1;State="disagree";}
        }
        else
        {
            consistent++;ConsecutiveDisputeCount=0;ReferenceDisputed=false;disputeStartTime=lastDisputeTime=-1;
            UpdateQuasiStationaryBias(VisionTime,VisionAngle);
            State=consistent>=2?"verified":"checking";
        }
    }
    public bool Verified(float now)=>State=="verified"&&Finite(now)&&now>=VisionTime&&now-VisionTime<=VisionProcessFreshSeconds;
}
