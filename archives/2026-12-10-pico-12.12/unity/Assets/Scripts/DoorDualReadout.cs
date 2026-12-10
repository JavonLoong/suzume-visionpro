using UnityEngine;

public static class DoorDualReadout
{
    public static bool Fresh(float now,float time,float maximumAge)=>DoorFrameAdjustment.Finite(now)&&
        DoorFrameAdjustment.Finite(time)&&time>=0&&now>=time&&now-time<=maximumAge;
    public static string Vision(DoorAngleEvidence evidence,bool placed,float now)
    {
        if(!placed)return "待锁定";
        if(evidence==null||!Fresh(now,evidence.VisionTime,1.8f))return "暂无新画面";
        if(!evidence.VisionAccepted||!DoorFrameAdjustment.Finite(evidence.VisionAngle))return "未识别成功";
        return evidence.VisionAngle.ToString("0.0")+"° · 画面估计";
    }
    public static string Received(DoorAngleEvidence evidence,bool placed,bool positionFresh,float relativeAngle,float now)
    {
        if(!positionFresh)return "暂无有效回传";
        if(placed&&evidence!=null&&evidence.CurrentAngle(now,out var angle,out _))return angle.ToString("0.0")+"° · 已对齐";
        if(!DoorFrameAdjustment.Finite(relativeAngle))return "待设零位";
        return relativeAngle.ToString("+0.0;-0.0;0.0")+"° · 相对电机零位";
    }
    public static string Agreement(DoorAngleEvidence evidence,bool placed,float now)
    {
        if(!placed||evidence==null)return "";
        if(!Fresh(now,evidence.VisionTime,1.8f))return "";
        if(!evidence.VisionAccepted)return "";
        if(evidence.VisionOverride(now,out _,out _))return "视觉主导 · 差 "+Mathf.Abs(evidence.Residual).ToString("0.0")+"°";
        if(evidence.State=="disagree")return "两路不一致 · 差 "+Mathf.Abs(evidence.Residual).ToString("0.0")+"°";
        if(evidence.Verified(now)&&evidence.CurrentAngle(now,out _,out _))return "两路一致";
        if(evidence.IndependentAngle(now,out _,out _))return "视觉跟随";
        return "待对齐";
    }
}
