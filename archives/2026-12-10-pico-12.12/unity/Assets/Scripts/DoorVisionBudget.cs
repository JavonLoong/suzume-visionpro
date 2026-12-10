using UnityEngine;

// Throttle how often work starts, never loosen the image acceptance thresholds.
public sealed class DoorVisionBudget
{
    float renderMs=1000f/72f,analysisMs=3;
    public float RenderMilliseconds=>renderMs;
    public float AnalysisMilliseconds=>analysisMs;
    public float Interval=>ChooseInterval(renderMs,analysisMs);
    public void ObserveRender(float seconds)
    {
        if(seconds<.003f||seconds>.10f)return; // sleep/startup is not steady render load
        renderMs=Mathf.Lerp(renderMs,seconds*1000,.08f);
    }
    public void ObserveAnalysis(float milliseconds)
    {
        if(float.IsNaN(milliseconds)||float.IsInfinity(milliseconds)||milliseconds<0)return;
        analysisMs=Mathf.Lerp(analysisMs,milliseconds,.25f);
    }
    public static float ChooseInterval(float frameMs,float workMs)
    {
        if(frameMs>22||workMs>25)return .25f;
        if(frameMs>16.7f||workMs>10)return .15f;
        if(frameMs>14.5f||workMs>4)return .10f;
        return 1f/15f;
    }
}
