using System.Collections;
using UnityEngine;

// Explicit installation check only; never emits a motor command or stores a placement.
public sealed class DoorRecordingRuntimeProbe : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        using(var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using(var activity=unity.GetStatic<AndroidJavaObject>("currentActivity"))
        using(var intent=activity.Call<AndroidJavaObject>("getIntent"))
        {bool requested=intent.Call<bool>("getBooleanExtra","com.suzume.RECORDING_TEST",false);intent.Call("removeExtra","com.suzume.RECORDING_TEST");if(requested)new GameObject("RecordingRuntimeProbe").AddComponent<DoorRecordingRuntimeProbe>();}
#endif
    }
    IEnumerator Start()
    {
        float until=Time.unscaledTime+30;
        while((DoorTestRecorder.Instance==null||PortalSettingsPanel.Instance==null)&&Time.unscaledTime<until)yield return null;
        if(DoorTestRecorder.Instance==null)yield break;
        yield return new WaitForSecondsRealtime(4);
        PortalSettingsPanel.Instance.OpenPage(8);var r=DoorTestRecorder.Instance;r.Duration=8;r.Begin();
        yield return new WaitForSecondsRealtime(3);r.Mark();
        var cam=Camera.main;var marker=DoorCornerMarker.Instance;
        if(cam!=null&&marker!=null)marker.PanelAction("recognize",new Ray(cam.transform.position,cam.transform.forward));
        yield return new WaitForSecondsRealtime(14);r.Stop("probe_timeout");r.Duration=60;
        if(marker?.PanelCan("cancel")==true)marker.PanelAction("cancel",default);
        DoorAutoLocator.Instance?.CancelGuided();
        Debug.Log("[DoorRecordingProbe] ended; inspect manifest and actual media before claiming PASS");
    }
}
