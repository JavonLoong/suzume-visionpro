using System;
using System.Collections;
using System.IO;
using UnityEngine;

public sealed class PlacementRuntimeProbe : MonoBehaviour
{
    public static void Record(string stage)
    {
        if(Application.isEditor)return;
        var camera=Camera.main;
        var portal=FindObjectOfType<PortalManager>();
        string line=DateTime.UtcNow.ToString("O")+" "+stage+" frame="+Time.frameCount+" head="+(camera==null?"none":camera.transform.position.ToString("F4"))+" model="+(portal==null?"none":portal.transform.position.ToString("F4"))+" state="+(DoorCornerMarker.Instance?.PanelState??"none");
        try{File.AppendAllText(Path.Combine(Application.persistentDataPath,"placement-runtime.log"),line+Environment.NewLine);}catch(Exception){}
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        using(var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using(var activity=unity.GetStatic<AndroidJavaObject>("currentActivity"))
        using(var intent=activity.Call<AndroidJavaObject>("getIntent"))
        {
            bool requested=intent.Call<bool>("getBooleanExtra","placement_runtime_probe",false);
            intent.Call("removeExtra","placement_runtime_probe");
            if(requested)new GameObject("PlacementRuntimeProbe").AddComponent<PlacementRuntimeProbe>();
        }
#endif
    }
    IEnumerator Start()
    {
        Record("probe_started");
        float deadline=Time.realtimeSinceStartup+30;
        while((DoorCornerMarker.Instance?.IsInitialized!=true||PortalSettingsPanel.Instance==null||!PortalWorldTracking.HeadPoseValid)&&Time.realtimeSinceStartup<deadline)yield return null;
        var panel=PortalSettingsPanel.Instance;var marker=DoorCornerMarker.Instance;
        if(panel==null||marker?.IsInitialized!=true||!PortalWorldTracking.HeadPoseValid){Record("probe_tracking_unavailable");yield break;}
        yield return new WaitForSecondsRealtime(2);
        for(int attempt=0;attempt<3;attempt++)
        {
            Record("probe_place_"+attempt);
            if(!panel.Dispatch("placeFrame",default)){Record("probe_place_rejected");yield break;}
            var portal=FindObjectOfType<PortalManager>();var camera=Camera.main;
            var centre=portal.portalPosition+portal.transform.up*portal.portalHeight*.5f;
            float error=Vector3.Distance(centre,camera.transform.position+camera.transform.forward*.65f);
            Record("probe_gaze_error_mm="+(error*1000).ToString("F2"));
            for(int sample=0;sample<5;sample++){yield return new WaitForSecondsRealtime(1);Record("probe_alive_"+attempt+"_"+sample);}
            if(!panel.Dispatch("moveRight",default)||!panel.Dispatch("moveDown",default)||!panel.Dispatch("toolFollow",default)){Record("probe_controls_rejected");yield break;}
            yield return new WaitForSecondsRealtime(1);
            if(!panel.Dispatch("freezeView",default)||!panel.Dispatch("cancelFrame",default)){Record("probe_return_rejected");yield break;}
            yield return new WaitForSecondsRealtime(1);
        }
        Record("probe_pass");
    }
}
