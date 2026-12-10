using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// One request at a time. Reconnect is read-only; only Start can arm motion.
public sealed class ServoDeskProtocol
{
    public struct Sample { public float time,angle,speed; public Sample(float t,float a,float s){time=t;angle=a;speed=s;} }
    public readonly List<Sample> Samples=new List<Sample>();
    bool traceActive;int traceOrigin,settled,lastPosition,motionProgressPos;float traceBegin,settledSince,lastProgressTime;
    public float FeedbackAngle=>HasPositionFeedback&&Position>=500&&Position<=2500?(Position-traceOrigin)*span/2000*sign:float.NaN;
    public bool HasPositionFeedback=>Mode>=1&&Mode<=4;
    public bool HasSessionZero {get;private set;}
    public int ZeroPosition {get;private set;}
    public bool ZeroUncalibratedNearLimit {get;private set;}
    public bool ZeroProvisional {get;private set;}
    public int StaleReplyCount {get;private set;}
    public float CalibratedOpenDegrees=>HasPositionFeedback&&HasSessionZero&&Position>=500&&Position<=2500?(Position-ZeroPosition)*(Mode<3?270f:180f)/2000f*((Mode==1||Mode==3)?1f:-1f)*(DoorMotionSettings.Clockwise?1f:-1f):float.NaN;
    public float TimedOffsetSeconds {get;private set;}
    public bool LastMotionUnverified {get;private set;}
    public bool RangeLimited {get;private set;}
    public int PositionMode {get;private set;}=1;
    public float PlannedDegrees {get;private set;}
    bool forceRelative,timedClockwise,waitFreshOriginQuery;int motorMode;float timedSeconds;
    public bool TelemetryFresh(float now,float age=1.2f)=>Ready&&!Fault&&now>=PositionTime&&now-PositionTime<=age;
    public bool SetCurrentZero(float now)
    {
        if(Busy||!HasPositionFeedback||!TelemetryFresh(now))return false;
        HasSessionZero=true;ZeroPosition=Position;ZeroProvisional=false;ZeroUncalibratedNearLimit=false;TimedOffsetSeconds=0;ResetTrace();return true;
    }
    public bool RestoreSessionZero(int position,float now)
    {
        if(Busy||!HasPositionFeedback||position<500||position>2500||!TelemetryFresh(now))return false;
        HasSessionZero=true;ZeroPosition=position;ZeroProvisional=false;ZeroUncalibratedNearLimit=false;TimedOffsetSeconds=0;ResetTrace();return true;
    }
    public bool TryAutoAdoptZeroIfSafe(float now,float minRequiredDegrees=60f,bool cw=false)
    {
        if(Busy||HasSessionZero||!HasPositionFeedback||Position<500||Position>2500||!TelemetryFresh(now))return false;
        if(AvailableOpenDegrees(Mode,Position,cw)>=minRequiredDegrees)
        {
            ZeroPosition=Position;HasSessionZero=true;ZeroProvisional=true;ZeroUncalibratedNearLimit=false;TimedOffsetSeconds=0;ResetTrace();return true;
        }
        ZeroUncalibratedNearLimit=true;return false;
    }
    public void ConfirmSessionZero()
    {
        if(HasSessionZero){ZeroProvisional=false;ZeroUncalibratedNearLimit=false;}
    }
    void ResetTrace(){Samples.Clear();traceActive=false;}
    void RecordFeedback(float now)
    {
        if(!traceActive||!HasPositionFeedback)return;
        float t=now-traceBegin,a=FeedbackAngle,speed=0;
        if(Samples.Count>0){var last=Samples[Samples.Count-1];speed=(a-last.angle)/Math.Max(.01f,t-last.time);}
        if(Samples.Count>=600)Samples.RemoveAt(0);
        Samples.Add(new Sample(t,a,speed));
    }
    public event Action<string> Transmit;
    public bool Ready {get;private set;} public bool Busy {get;private set;} public bool Fault {get;private set;}
    public string Status {get;private set;}="disconnected";
    public int Position {get;private set;}=-1; public int Mode {get;private set;}
    public float PositionTime {get;private set;}=float.NegativeInfinity;
    public bool TrackPosition;
    public bool PositionFresh(float now,float age=.25f)=>HasPositionFeedback&&TelemetryFresh(now,age);
    public float Difference {get;private set;}
    public bool CanStart=>Ready&&!Busy&&!Fault&&(pending==0||op=="Q");
    bool doorPreset,smallAbsolute;int doorClosed,absoluteTarget;bool doorOpening,doorClockwise;float doorDegrees=100;
    public int Target=>target;
    public static int OpeningTarget(int mode,int closed,float degrees,bool cw)
    {float s=mode<3?270:180,sign=(mode==1||mode==3)?1:-1;return closed+(int)Math.Round((cw?1:-1)*sign*degrees*2000/s);}
    public static float AvailableOpenDegrees(int mode,int closed,bool cw)
    {
        if(mode<1||mode>4||closed<500||closed>2500)return 0f;
        float s=mode<3?270f:180f,sign=(mode==1||mode==3)?1f:-1f;
        int availTicks=(cw?1:-1)*sign>0?(2500-closed):(closed-500);
        return Math.Max(0f,availTicks*s/2000f);
    }
    int seq=(Environment.TickCount&0x3FFF)+100;
    int pending,origin,target,ms,stable,stage;
    readonly StringBuilder buffer=new StringBuilder(128);
    string op="",ending="ended";
    float deadline,nextPoll,begin,span=270,sign=1; bool clockwise; double requestedAngle;
    public static bool Calculate(int method,ref double angle,ref double speed,ref double seconds)
    {
        bool Positive(double v)=>!double.IsNaN(v)&&!double.IsInfinity(v)&&v>0;
        if(method==0){if(!Positive(angle)||!Positive(seconds))return false;speed=angle/seconds;}
        else if(method==1){if(!Positive(angle)||!Positive(speed))return false;seconds=angle/speed;}
        else if(method==2){if(!Positive(speed)||!Positive(seconds))return false;angle=speed*seconds;}
        else return false;
        return Positive(angle)&&Positive(speed)&&Positive(seconds)&&angle<=90&&seconds>=.05&&seconds<=9.999;
    }
    public void Connected(float now){Disconnect();Status="connecting";Send("H",now);}
    public void Disconnect()
    {
        Ready=Busy=Fault=false;Mode=0;Position=-1;Difference=0;ZeroPosition=0;
        HasSessionZero=false;ZeroProvisional=false;ZeroUncalibratedNearLimit=false;
        RangeLimited=false;TimedOffsetSeconds=0;LastMotionUnverified=false;PlannedDegrees=0;
        PositionTime=float.NegativeInfinity;stage=0;pending=0;op="";
        doorPreset=smallAbsolute=forceRelative=waitFreshOriginQuery=false;
        buffer.Clear();Status="disconnected";ResetTrace();
    }
    public void TransportError()
    {
        Fault=true;Ready=Busy=false;pending=0;op="";stage=0;waitFreshOriginQuery=false;buffer.Clear();Status="error";
    }
    void Send(string command,float now)
    {
        seq=seq>=65535?1:seq+1;
        pending=seq;op=command.Split('|')[0];
        deadline=now+(op=="T"?8f:op=="S"?2.5f:2.6f);
        Transmit?.Invoke(seq.ToString(CultureInfo.InvariantCulture)+"|1|"+command+"\n");
    }
    public bool Start(bool cw,int method,double angle,double speed,double seconds,float now)
    {
        if(!CanStart||!Calculate(method,ref angle,ref speed,ref seconds))return false;
        if(!HasPositionFeedback){Status="need_position_mode";return false;}
        RangeLimited=false;
        doorPreset=smallAbsolute=forceRelative=false;LastMotionUnverified=false;
        clockwise=cw;requestedAngle=angle;ms=(int)Math.Round(seconds*1000);Busy=true;Status="running";stage=1;
        ResetTrace();stable=0;
        if(pending==0){waitFreshOriginQuery=false;Send("Q",now);}else waitFreshOriginQuery=true;
        return true;
    }
    public bool StartDoor(bool opening,int closed,float now,float degrees=100,bool cw=false)
    {
        if(!CanStart)return false;
        if(!HasPositionFeedback)
        {
            Status="need_position_mode";return false;
        }
        if(!HasSessionZero)return false;
        RangeLimited=false;
        if(float.IsNaN(degrees)||float.IsInfinity(degrees)||degrees<=0)return false;
        if(closed<500||closed>2500)return false;
        target=opening?OpeningTarget(Mode,closed,degrees,cw):closed;
        doorPreset=true;smallAbsolute=forceRelative=false;LastMotionUnverified=false;doorClosed=closed;doorOpening=opening;doorDegrees=degrees;doorClockwise=cw;ms=9999; // Wire maximum; action remains locked for 10 seconds.
        Busy=true;stage=1;Status=opening?"opening":"closing";ResetTrace();stable=0;
        if(pending==0){waitFreshOriginQuery=false;Send("Q",now);}else waitFreshOriginQuery=true;
        return true;
    }
    public bool StartForceOpen(float now)
    {
        if(!CanStart)return false;
        if(!HasPositionFeedback){Status="need_position_mode";return false;}
        RangeLimited=false;
        doorPreset=smallAbsolute=false;forceRelative=true;LastMotionUnverified=false;
        clockwise=false;requestedAngle=100;ms=9999;Busy=true;stage=1;Status="opening";ResetTrace();stable=0;
        if(pending==0){waitFreshOriginQuery=false;Send("Q",now);}else waitFreshOriginQuery=true;
        return true;
    }
    // Mode 7/8 returns a constant position on the installed servo. This path is timed,
    // never reported as measured degrees or exact arrival. N carries a board-side stop timer.
    public bool StartTimed(bool cw,float seconds,float now)
    {
        if(!CanStart||float.IsNaN(seconds)||float.IsInfinity(seconds)||seconds<=0)return false;
        BeginTimed(cw,seconds,now);return true;
    }
    void BeginTimed(bool cw,float seconds,float now)
    {
        if(HasPositionFeedback&&HasSessionZero)TimedOffsetSeconds=(Position-ZeroPosition)*span/2000*sign/10f;
        LastMotionUnverified=true;waitFreshOriginQuery=false;ResetTrace();timedClockwise=cw;
        timedSeconds=Math.Min(seconds,300);motorMode=cw?7:8;Busy=true;stage=10;Status="timed_preparing";
        Send("S",now);
    }
    public bool StartSmallMove(int position,float now,bool continueTrace=false)
    {
        if(!CanStart||!HasPositionFeedback||position<500||position>2500)return false;
        RangeLimited=false;
        doorPreset=forceRelative=false;LastMotionUnverified=false;smallAbsolute=true;absoluteTarget=position;ms=1200;
        Busy=true;stage=1;Status="running";if(!continueTrace)ResetTrace();stable=0;settled=0;settledSince=now;
        if(pending==0){waitFreshOriginQuery=false;Send("Q",now);}else waitFreshOriginQuery=true;
        return true;
    }
    public bool RestorePositionControl(float now)
    {
        if(!CanStart||HasPositionFeedback)return false;
        Busy=true;HasSessionZero=false;ZeroProvisional=false;ZeroUncalibratedNearLimit=false;waitFreshOriginQuery=false;
        ResetTrace();stage=15;Status="restoring_position";Send("S",now);return true;
    }
    public void Stop(float now,string reason="ended")
    {
        if(!Ready&&!Busy)return;
        // New sequence invalidates any outstanding move/query reply. Never replay motion.
        if(stage==14)TimedOffsetSeconds+=(timedClockwise?1:-1)*Math.Min(timedSeconds,Math.Max(0,now-begin));
        ending=reason;stage=0;waitFreshOriginQuery=false;Status="stopping";Busy=true;Send("S",now);
    }
    public void Tick(float now)
    {
        if(Busy&&stage==14&&now-begin>=timedSeconds){Stop(now,"timed_unverified");return;}
        if(pending!=0&&now>=deadline){TransportError();return;}
        if(!Ready||pending!=0)return;
        if(Busy&&stage==4&&now-begin>ms/1000f+3){Stop(now,"missed");return;}
        if(now>=nextPoll){nextPoll=now+(TrackPosition?.1f:Busy?.22f:.7f);Send("Q",now);}
    }
    public void Feed(string chunk,float now)
    {
        Tick(now);
        if(Fault||string.IsNullOrEmpty(chunk))return;
        for(int i=0;i<chunk.Length;i++)
        {
            char c=chunk[i];
            if(c=='\r')continue;
            if(c=='\n')
            {
                string line=buffer.ToString();
                buffer.Clear();
                ProcessLine(line,now);
                if(Fault)return;
                continue;
            }
            if(buffer.Length>=1024){buffer.Clear();TransportError();return;}
            buffer.Append(c);
        }
    }
    void ProcessLine(string line,float now)
    {
        if(string.IsNullOrEmpty(line))return;
        var fields=line.Split('|');
        if(fields.Length<2||!int.TryParse(fields[0],NumberStyles.None,CultureInfo.InvariantCulture,out int id))
        {
            StaleReplyCount++;return;
        }
        if(pending==0||id!=pending)
        {
            StaleReplyCount++;return;
        }
        string responseOp=op;pending=0;op="";
        if(fields.Length!=3||fields[1]!="OK"){TransportError();return;}
        string value=fields[2];
        if(responseOp=="H")
        {if(value!="ServoDesk2"&&value!="ServoDesk1"){TransportError();return;}Send("R",now);}
        else if(responseOp=="R")
        {
            if(!int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out int mode)||mode<1||mode>8){TransportError();return;}
            Mode=mode;span=mode<3?270:180;sign=(mode==1||mode==3)?1:-1;Send("Q",now);
            if(mode<=4)PositionMode=mode;
        }
        else if(responseOp=="Q")
        {
            if(!int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out int position)||position<500||position>2500){TransportError();return;}
            Position=position;PositionTime=now;
            if(Busy&&stage==17)
            {
                Busy=false;stage=0;LastMotionUnverified=false;RangeLimited=false;TimedOffsetSeconds=0;
                Status="position_restored";nextPoll=now+.1f;return;
            }
            if(Busy&&stage==1&&waitFreshOriginQuery)
            {
                waitFreshOriginQuery=false;
                Send("Q",now);
                return;
            }
            if(Busy&&stage==1&&!traceActive){traceActive=true;traceOrigin=position;traceBegin=now;}
            RecordFeedback(now); // Every plotted point is a Q reply, never an inferred command position.
            if(!Ready){Ready=true;Status="ready";nextPoll=now+(TrackPosition?.05f:.7f);}
            if(Busy&&stage==1)
            {
                origin=position;
                int rawTarget=smallAbsolute?absoluteTarget:doorPreset?(doorOpening?OpeningTarget(Mode,doorClosed,doorDegrees,doorClockwise):doorClosed):position+(int)Math.Round((clockwise?1:-1)*sign*requestedAngle*2000/span);
                target=rawTarget;
                if(smallAbsolute&&Math.Abs(target-origin)*span/2000f>25f){Busy=false;stage=0;Status="range";nextPoll=now+(TrackPosition?.05f:.7f);return;}
                if(doorPreset&&doorOpening)
                {
                    if(target<515||target>2485)
                    {
                        RangeLimited=true;
                        if((rawTarget<origin&&origin<=515)||(rawTarget>origin&&origin>=2485))
                        {
                            PlannedDegrees=0;Busy=false;stage=0;Status="range";nextPoll=now+(TrackPosition?.05f:.7f);return;
                        }
                        target=Math.Max(515,Math.Min(2485,target));
                    }
                }
                else if(target<500||target>2500)
                {
                    if(!doorPreset&&!forceRelative){Busy=false;stage=0;Status="range";nextPoll=now+(TrackPosition?.05f:.7f);return;}
                    target=Math.Max(500,Math.Min(2500,target));RangeLimited=true;
                }
                PlannedDegrees=Math.Abs(target-origin)*span/2000f;
                if(doorPreset&&doorOpening&&!RangeLimited&&Math.Abs(origin-target)<=35){Busy=false;stage=0;Status="opened";nextPoll=now+(TrackPosition?.05f:.7f);return;}
                if(doorPreset&&!doorOpening&&Math.Abs(origin-target)<=20){Busy=false;stage=0;Status="closed";nextPoll=now+(TrackPosition?.05f:.7f);return;}
                if(RangeLimited&&Math.Abs(origin-target)<=2){Busy=false;stage=0;Status="range";nextPoll=now+(TrackPosition?.05f:.7f);return;}
                int low=Math.Max(500,Math.Min(515,Math.Min(origin,target)));
                int high=Math.Min(2500,Math.Max(2485,Math.Max(origin,target)));
                stage=2;Send("A|"+low+"|"+high,now);
            }
            else if(Busy&&stage==4)
            {
                float t=now-begin;
                Difference=Math.Abs(position-target)*span/2000f;
                int exactTol=smallAbsolute?4:15;
                stable=Math.Abs(position-target)<=exactTol?stable+1:0;
                if(Math.Abs(position-motionProgressPos)>=4){motionProgressPos=position;lastProgressTime=now;}
                bool still=Math.Abs(position-lastPosition)<=2;
                if(smallAbsolute)
                {
                    if(t>=ms/1000f&&still)settled++;
                    else {settled=0;settledSince=now;}
                }
                else
                {
                    if(still)settled++;
                    else {settled=0;settledSince=now;}
                }
                lastPosition=position;
                float minExactTime=(doorPreset||forceRelative)?1.0f:ms/1000f;
                if(stable>=2&&t>=minExactTime)
                {
                    string reason=(Math.Abs(position-origin)<=2&&Math.Abs(origin-target)>exactTol)?"nomotion":RangeLimited?"limited":forceRelative?"opened":doorPreset?(doorOpening?"opened":"closed"):"ended";
                    Stop(now,reason);return;
                }
                if(t>=2.5f&&Math.Abs(position-origin)<=3){Stop(now,"nomotion");return;}
                if((doorPreset||forceRelative)&&t>=1.5f&&Math.Abs(position-target)<=35&&still&&now-settledSince>=.8f&&(Math.Abs(position-origin)>=10||Math.Abs(origin-target)<=35))
                {
                    Stop(now,RangeLimited?"limited":forceRelative?"opened":(doorOpening?"opened":"closed"));return;
                }
                if(smallAbsolute&&stable<2&&settled>=3&&now-settledSince>=.8f&&Difference<=4f)
                {
                    Stop(now,"settled");return;
                }
                if(t>=3.0f&&Math.Abs(position-origin)>3&&now-lastProgressTime>=2.0f&&Math.Abs(position-target)>35)
                {
                    Stop(now,"stalled");return;
                }
            }
        }
        else if(responseOp=="A")
        {if(stage!=2||value!="ARMED"){TransportError();return;}stage=3;Send("L",now);}
        else if(responseOp=="L")
        {if(stage!=3||(value!="ACK"&&value!="SENT_UNCONFIRMED")){TransportError();return;}Send("M|"+target+"|"+ms,now);}
        else if(responseOp=="M")
        {if(stage!=3||value!="SENT"){TransportError();return;}stage=4;begin=now;stable=0;settled=0;settledSince=now;lastPosition=Position;motionProgressPos=Position;lastProgressTime=now;nextPoll=now+.22f;}
        else if(responseOp=="S")
        {
            if(value!="ACK"&&value!="SENT_UNCONFIRMED"){TransportError();return;}
            if(stage==15){stage=16;Send("T|"+PositionMode,now);}
            else if(stage==10){stage=11;Send("T|"+motorMode,now);}
            else {Busy=false;stage=0;Status=ending;nextPoll=now+(TrackPosition?.05f:.7f);}
        }
        else if(responseOp=="T")
        {
            if(stage==16)
            {
                if(value!=PositionMode.ToString(CultureInfo.InvariantCulture)){TransportError();return;}
                Mode=PositionMode;span=Mode<3?270:180;sign=(Mode==1||Mode==3)?1:-1;
                PositionTime=float.NegativeInfinity;stage=17;Send("Q",now);return;
            }
            if(stage!=11||value!=motorMode.ToString(CultureInfo.InvariantCulture)){TransportError();return;}
            Mode=motorMode;PositionTime=float.NegativeInfinity;stage=12;Send("G|"+motorMode,now);
        }
        else if(responseOp=="G")
        {if(stage!=12||value!="ARMED_MOTOR"){TransportError();return;}stage=13;Send("N|1600|"+(int)Math.Ceiling(timedSeconds)+"|"+(int)Math.Ceiling(timedSeconds*1000),now);}
        else if(responseOp=="N")
        {if(stage!=13||value!="SENT"){TransportError();return;}stage=14;begin=now;nextPoll=now+.22f;Status="timed_running";}
    }
}
