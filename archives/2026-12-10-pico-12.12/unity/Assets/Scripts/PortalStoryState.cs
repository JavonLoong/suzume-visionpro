using UnityEngine;

public enum PortalStoryLine { Suzume, TsinghuaHistory }

// Two independent narratives. This class never controls a motor or calibration.
public sealed class PortalStoryState
{
    public PortalStoryLine Line {get;private set;}
    public string AssetKey => Line==PortalStoryLine.Suzume?"suzume":"history";
    public int Chapter {get;private set;}
    public float VisibleSeconds {get;private set;}
    public bool Paused {get;private set;}
    public bool Active => Chapter>0;
    public bool Complete => Chapter==5;
    float narrationSeconds;
    public bool CanAdvance => Chapter>=1&&Chapter<=4&&VisibleSeconds>=Mathf.Max(MinimumSeconds(Chapter),narrationSeconds);
    public static float MinimumSeconds(int chapter) => chapter==1?22:chapter==2?18:chapter==3?26:18;
    public void Select(PortalStoryLine line){if(Line!=line)Stop();Line=line;}
    public void SetNarrationDuration(float seconds){narrationSeconds=float.IsNaN(seconds)||float.IsInfinity(seconds)?0:Mathf.Max(0,seconds);}
    public void Begin(){Chapter=1;VisibleSeconds=0;Paused=false;narrationSeconds=0;}
    public void Stop(){Chapter=0;VisibleSeconds=0;Paused=false;narrationSeconds=0;}
    public void TogglePause(){if(Active)Paused=!Paused;}
    public void Tick(float seconds,bool visible,bool focused)
    {if(Active&&!Complete&&!Paused&&visible&&focused&&seconds>0&&!float.IsNaN(seconds)&&!float.IsInfinity(seconds))VisibleSeconds+=Mathf.Min(seconds,.1f);}
    public bool Advance(bool visible)
    {if(!visible||Paused||!CanAdvance)return false;Chapter++;VisibleSeconds=0;narrationSeconds=0;return true;}
}
