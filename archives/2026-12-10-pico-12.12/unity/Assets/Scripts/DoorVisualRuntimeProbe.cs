using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

// Explicit read-only installation check. It never confirms placement or sends motor commands.
public sealed class DoorVisualRuntimeProbe : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        using(var u=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))using(var a=u.GetStatic<AndroidJavaObject>("currentActivity"))using(var i=a.Call<AndroidJavaObject>("getIntent"))
        {bool run=i.Call<bool>("getBooleanExtra","com.suzume.VISUAL_READONLY_PROBE",false);i.Call("removeExtra","com.suzume.VISUAL_READONLY_PROBE");if(run)new GameObject("ReadOnlyVisualProbe").AddComponent<DoorVisualRuntimeProbe>();}
#endif
    }
    IEnumerator Start()
    {
        float end=Time.unscaledTime+15;while(DoorAutoLocator.Instance==null&&Time.unscaledTime<end)yield return null;
        if(DoorAutoLocator.Instance==null)yield break;
        for(int n=0;n<3;n++)
        {
            Task<DoorCameraFrame> task=null;
            try{task=DoorAutoLocator.Instance.CapturePhotoAsync();}catch(Exception e){Debug.LogWarning("[VisualProbe] "+e.Message);}
            if(task==null)yield break;while(!task.IsCompleted)yield return null;
            if(task.IsFaulted||task.IsCanceled){Debug.LogWarning("[VisualProbe] camera failed "+task.Exception?.GetBaseException().Message);yield break;}
            var f=task.Result;string path=Path.Combine(Application.persistentDataPath,"visual-readonly-probe");Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path,"frame"+n+".json"),JsonUtility.ToJson(DoorTrainingCapture.Describe(f,"unclassified","readonly-probe",Application.version),true));
            byte[] header=System.Text.Encoding.ASCII.GetBytes("P5\n"+f.width+" "+f.height+"\n255\n");
            using(var file=File.Create(Path.Combine(path,"frame"+n+".pgm"))){file.Write(header,0,header.Length);file.Write(f.gray,0,f.gray.Length);}
            Debug.Log("[VisualProbe] frame="+n+" size="+f.width+"x"+f.height+" poseCorrected="+f.poseCorrected+" age="+f.captureAge+" placementLocked="+(DoorCornerMarker.Instance?.PlacementTrackingValid==true)+" AA="+QualitySettings.antiAliasing+" noMotorCommands=true");
            yield return new WaitForSecondsRealtime(.3f);
        }
        Debug.Log("[VisualProbe] PASS camera/pose capture only; physical placement and leaf accuracy not asserted");
    }
}
