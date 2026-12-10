using UnityEngine;

// A visible-time transition. It has no camera motion, calibration or hardware commands.
public sealed class PortalStoryTransition
{
    public bool Active{get;private set;}
    public bool Swapped{get;private set;}
    public int From{get;private set;}
    public int To=>From+1;
    public float FromSeconds{get;private set;}
    public float Elapsed{get;private set;}
    public float Duration{get;private set;}
    public float Progress=>Duration>0?Mathf.Clamp01(Elapsed/Duration):0;
    public bool SwapDue=>Active&&!Swapped&&Progress>=.38f;
    public bool Finished=>Active&&Progress>=1;
    public static float Ease(float a,float b,float value)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,value));
    public static float VeilAt(float p)=>Ease(0,.30f,p)*(1-Ease(.48f,1,p));
    public static float CaptionAt(float p)=>Ease(.08f,.23f,p)*(1-Ease(.68f,.88f,p));
    public bool Begin(int from,float fromSeconds,float voiceDuration)
    {
        if(Active||from<1||from>3)return false;
        From=from;FromSeconds=fromSeconds;Duration=Mathf.Max(5.6f,voiceDuration+.9f);Elapsed=0;Swapped=false;Active=true;return true;
    }
    public void Tick(float delta,bool viewRunning)
    {if(Active&&viewRunning&&delta>0&&!float.IsNaN(delta)&&!float.IsInfinity(delta))Elapsed=Mathf.Min(Duration,Elapsed+Mathf.Min(.1f,delta));}
    public void MarkSwapped(){if(SwapDue)Swapped=true;}
    public void Clear(){Active=false;Swapped=false;Elapsed=0;Duration=0;From=0;FromSeconds=0;}
}
