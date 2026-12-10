using System;
using UnityEngine;

// Three absolute targets share one origin. Inexact settled endpoints remain visibly inexact.
public sealed class DoorMotorControls : MonoBehaviour
{
    public bool Testing {get;private set;}
    public string Message {get;private set;}="小角度测试：左右各约 10°，最后回到起点";
    public string Result {get;private set;}="idle";
    PicoDoorBleLink link;int origin,step,target,leg;float timeout,maxTravel,positive,negative;bool exact,timed;
    public bool CanTest=>link!=null&&link.CanServoStart&&!Testing&&link.Servo.HasPositionFeedback&&link.Servo.TelemetryFresh(Time.unscaledTime,1.2f);
    public void Initialize(PicoDoorBleLink value){link=value;}
    public bool StartTest()
    {
        if(!CanTest)return false;
        link.ClearDoorFeedback();
        origin=link.Servo.Position;float span=link.Servo.Mode<3?270:180;step=Mathf.RoundToInt(10*2000/span);
        if(origin-step<500||origin+step>2500){Finish("range","当前位置靠近行程边界，无法左右各转 10°");return false;}
        timed=false;
        leg=0;maxTravel=positive=negative=0;exact=true;Testing=true;Result="running";Next(Time.unscaledTime);return true;
    }
    void Next(float now)
    {
        if(timed)
        {
            if(!link.Servo.StartTimed(leg!=1,leg==1?2:1,now)){Finish("rejected","主控忙碌，测试未继续");return;}
            timeout=now+20;Message="小幅往返：顺 1 秒、逆 2 秒、顺 1 秒\n连续模式不回角度，不保证 ±10°";return;
        }
        int sign=(link.Servo.Mode==1||link.Servo.Mode==3)?1:-1;
        target=leg==0?origin+sign*step:leg==1?origin-sign*step:origin;
        if(!link.Servo.StartSmallMove(target,now,leg>0)){Finish("rejected","主控忙碌，测试未继续");return;}
        timeout=now+7;Message=(leg==0?"目标 +10°":leg==1?"目标 −10°（相对最初位置）":"正在回最初位置")+" · 可立即停止";
        Debug.Log("[DoorMotorTest] leg="+leg+" origin="+origin+" target="+target);
    }
    public void Cancel()
    {
        if(link!=null&&link.IsServo&&link.Servo.Busy)link.StopServo();
        if(Testing)Finish("stopped","测试已停止，不会自动继续转动");
    }
    void Finish(string result,string message){Testing=false;Result=result;Message=message;Debug.Log("[DoorMotorTest] "+result+" "+message+" origin="+origin+" position="+(link?.Servo.Position??0)+" maxTravelDeg="+maxTravel);}
    void Update(){Evaluate(Time.unscaledTime);}
    public void Evaluate(float now)
    {
        if(!Testing)return;
        if(link==null||!link.IsServo||!link.Servo.Ready||link.Servo.Fault){Finish("disconnected","主控连接中断，测试已结束");return;}
        float span=link.Servo.Mode<3?270:180;
        if(link.Servo.PositionFresh(now,1.2f))maxTravel=Mathf.Max(maxTravel,Mathf.Abs(link.Servo.Position-origin)*span/2000);
        if(now>timeout){Cancel();Finish("timeout","没有收到到位反馈，已发送停止");return;}
        if(link.Servo.Busy)return;
        if(timed)
        {
            if(link.Servo.Status!="timed_unverified"){Finish("missed","往返中断，角度未验证");return;}
            if(++leg<3)Next(now);else Finish("unverified","按时长往返已结束\n角度与回起点均未验证");return;
        }
        bool stopped=link.Servo.Status=="ended"||link.Servo.Status=="settled"||(leg==2&&link.Servo.Status=="nomotion");
        if(!stopped||!link.Servo.PositionFresh(now,1.2f)||Mathf.Abs(link.Servo.Position-target)*span/2000>4)
        {Finish("missed","未到目标，测试已停止\n主控反馈最大偏移 "+maxTravel.ToString("F1")+"°（目标 10°）");return;}
        float signed=(link.Servo.Position-origin)*span/2000*((link.Servo.Mode==1||link.Servo.Mode==3)?1:-1);
        if(leg==0)positive=signed;if(leg==1)negative=signed;
        exact&=Mathf.Abs(link.Servo.Position-target)*span/2000<=(leg==2?.6f:1f);
        if(++leg<3)Next(now);
        else Finish(exact?"passed":"inexact","反馈 "+positive.ToString("+0.0;-0.0;0.0")+"° / "+negative.ToString("+0.0;-0.0;0.0")+"°\n回起点偏差 "+signed.ToString("+0.0;-0.0;0.0")+"°"+(exact?"":"，未精确到位"));
    }
    void OnApplicationPause(bool value){if(value)Cancel();}
    void OnApplicationFocus(bool value){if(!value)Cancel();}
}
