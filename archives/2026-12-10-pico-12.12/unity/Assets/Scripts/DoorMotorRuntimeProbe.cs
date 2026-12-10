using System.Collections;
using UnityEngine;

// Runs only with an explicit installation-test intent; ordinary startup never moves hardware.
public sealed class DoorMotorRuntimeProbe : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        using(var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using(var activity=unity.GetStatic<AndroidJavaObject>("currentActivity"))
        using(var intent=activity.Call<AndroidJavaObject>("getIntent"))
        {bool requested=intent.Call<bool>("getBooleanExtra","com.suzume.MOTOR_WIGGLE_TEST",false);intent.Call("removeExtra","com.suzume.MOTOR_WIGGLE_TEST");if(requested)new GameObject("MotorRuntimeProbe").AddComponent<DoorMotorRuntimeProbe>();}
#endif
    }
    IEnumerator Start()
    {
        float until=Time.unscaledTime+30;
        while(PicoDoorBleLink.Instance?.Motor?.CanTest!=true&&Time.unscaledTime<until)yield return null;
        PortalSettingsPanel.Instance?.OpenPage(0);
        if(PicoDoorBleLink.Instance?.Motor?.CanTest!=true){Debug.Log("[DoorMotorProbe] not ready; no movement requested");yield break;}
        bool accepted=PortalSettingsPanel.Instance.Dispatch("motorTest",default);
        Debug.Log("[DoorMotorProbe] test button accepted="+accepted);
    }
}
