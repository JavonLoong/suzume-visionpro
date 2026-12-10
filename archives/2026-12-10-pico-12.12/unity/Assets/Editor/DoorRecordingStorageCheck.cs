using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Exercises the actual file writer with synthetic pixels. Does not access a camera,
// Bluetooth device, screen recorder, or training set.
public static class DoorRecordingStorageCheck
{
    static DoorTestRecorder recorder;
    static double deadline;
    static int stage;
    static string first;
    const string Root="D:/suzume-recording-20261203";
    public static void Start()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        recorder=new GameObject("RecordingStorageCheck").AddComponent<DoorTestRecorder>();recorder.Awake();
        deadline=EditorApplication.timeSinceStartup+30;
        EditorApplication.update+=Tick;
        recorder.SaveDiagnosticPhotos=true;recorder.Begin();
    }
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Feed()
    {
        byte[] rgba={255,0,0,255,0,255,0,255,0,0,255,255,255,255,255,255};
        recorder.CameraFrame(new DoorCameraFrame{width=2,height=2,rgba=rgba,gray=new byte[]{76,150,29,255},time=Time.unscaledTime,cameraToWorld=Matrix4x4.identity});
        recorder.VrFrame(rgba,2,2,Time.unscaledTime,"synthetic",recorder.Current.id);
        recorder.Mark();recorder.Event("storage_check","synthetic fixture; not headset footage");
    }
    static void Verify(string reason)
    {
        Check(recorder.State=="partial","missing native screen must be reported as partial");
        var manifest=JsonUtility.FromJson<DoorTestRecorder.Manifest>(File.ReadAllText(Path.Combine(recorder.Root,"manifest.json")));
        Check(manifest.cameraFrames==1&&manifest.vrFrames==1&&!manifest.screenFinalized,"saved channel counts wrong");
        Check(manifest.reason==reason,"stop reason missing");
        Check(manifest.timing.Contains("telemetry.jsonl"),"timestamp index name mismatch");
        foreach(string folder in new[]{"camera","vr"})
        {
            var png=new Texture2D(2,2);
            Check(png.LoadImage(File.ReadAllBytes(Path.Combine(recorder.Root,folder,"00001.png")))&&png.width==2&&png.height==2,"PNG invalid");
            UnityEngine.Object.DestroyImmediate(png);
        }
        string logs=File.ReadAllText(Path.Combine(recorder.Root,"telemetry.jsonl"));
        Check(logs.Contains("camera_frame")&&logs.Contains("vr_frame")&&logs.Contains("user_mark")&&logs.Contains("session_stop"),"recording timeline incomplete");
        Check(File.Exists(Path.Combine(recorder.Root,"camera","00001.json")),"camera pose metadata missing");
    }
    static void Tick()
    {
        try
        {
            if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException("recording storage test timed out");
            if(recorder.State=="failed")throw new Exception(recorder.Current?.reason??"recording failed");
            if(stage==0&&recorder.Recording){Feed();recorder.Stop("user");stage=1;}
            else if(stage==1&&!recorder.Busy)
            {
                Verify("user");first=recorder.Root;
                // A past write failure must not poison a newly requested session.
                var failed=Task.FromException(new IOException("injected past session failure"));var observed=failed.Exception;
                typeof(DoorTestRecorder).GetField("logWrite",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(recorder,failed);
                recorder.SaveDiagnosticPhotos=true;recorder.Begin();stage=2;
            }
            else if(stage==2&&recorder.Recording)
            {
                Check(first!=recorder.Root,"new session overwrote old recording");Feed();
                typeof(DoorTestRecorder).GetMethod("OnApplicationPause",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(recorder,new object[]{true});stage=3;
            }
            else if(stage==3&&!recorder.Busy)
            {
                Verify("application_paused");
                File.WriteAllText(Root+"/storage-check.txt","PASS: camera PNG + metadata, VR PNG, event timeline, user stop, pause stop, partial-channel reporting, distinct session folders, restart after previous write failure. Synthetic pixels only; no native capture, headset display, Bluetooth or recognition accuracy was tested.");
                Debug.Log("[DoorRecordingStorageCheck] PASS");EditorApplication.update-=Tick;EditorApplication.Exit(0);
            }
        }
        catch(Exception e){File.WriteAllText(Root+"/storage-check.txt","FAIL: "+e);Debug.LogException(e);EditorApplication.update-=Tick;EditorApplication.Exit(1);}
    }
}
