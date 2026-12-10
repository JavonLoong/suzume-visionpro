using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;

public sealed class DoorTestRecorder : MonoBehaviour
{
    [Serializable] public class Manifest
    {
        public int schema=3,requestedSeconds,cameraFrames,vrFrames,droppedFrames,cameraVideoFrames,vrVideoFrames;
        public bool cameraVideoFinalized,vrVideoFinalized,diagnosticPhotos;public string cameraVideoError="",vrVideoError="";
        public string id,utc,version,state="preparing",reason="",screenError="",screen="",camera="camera.mp4",virtualView="virtual.mp4",telemetry="telemetry.jsonl";
        public string timing="Live MP4 PTS are relative to startTime; telemetry.jsonl maps frames to capture times. No interpolated frames. Optional compositor zero is screenStartTime.";
        public string limits="camera.mp4: live left RGB sensor. virtual.mp4: application eye buffer without passthrough. These are separate video channels, not final composited eye view. Target15fps, actual capture timestamps preserved. No eye tracking or automatic training labels.";
        public string angleLimits="door_visual contains independent image estimates, not physical ground truth. door_position times are host receive times. vision_aligned_position assumes a direct 1:1 linkage and nominal mode scale. angleAvailable=false means doorAngle is not a measurement; never treat its numeric default as zero degrees.";
        public float startTime,endTime,screenStartTime;public long screenBytes;public bool screenFinalized;
    }
    [Serializable] class Entry {public float time;public string kind,payload;}
    [Serializable] class PoseData
    {
        public float time,deltaTime,doorAngle;public Vector3 headPosition;public Quaternion headRotation;public PortalControllerInput.Hand left,right;
        public string doorState,ble,occlusion,story,gate;public int servoPosition;public bool servoPositionFresh,failClosed,sceneHidden;public Vector3[] corners;
        public bool angleAvailable,visualAccepted,visualReference;public string angleSource,visualState;
        public float angleSampleTime,servoPositionTime,visualTime,visualAngle,visualResidual,visualReferenceTime;public int servoMode;
    }
    public static DoorTestRecorder Instance {get;private set;}
    public bool Recording {get;private set;}
    public bool Busy {get;private set;}
    public string State {get;private set;}="ready";
    public string Root {get;private set;}="";
    public Manifest Current {get;private set;}
    public int Duration=60;
    public bool SaveDiagnosticPhotos=false;
    public bool AttemptCompositorRecording=false;
    PortalFrameVideo cameraVideo,vrVideo;
    public int Remaining=>Current==null?Duration:Mathf.Max(0,Mathf.CeilToInt(Current.requestedSeconds-(Time.unscaledTime-Current.startTime)));
    public bool WantsColor=>Recording;
    public float NextVr;public bool VrPending;
    float nextCamera,nextPose,nextFlush;bool destroyed,focused=true,paused;
    PortalScreenRecorder screen;PortalManager portal;
    readonly List<Task> writes=new List<Task>();readonly List<string> telemetry=new List<string>();
    readonly ConcurrentQueue<string> logs=new ConcurrentQueue<string>();
    Task logWrite=Task.CompletedTask;
    public void Awake(){Instance=this;}
    public async void Begin()
    {
        if(Busy||Recording||paused||!focused)return;Busy=true;State="preparing";
        try
        {
            screen=null;cameraVideo=null;vrVideo=null;Current=null;logWrite=Task.CompletedTask;while(logs.TryDequeue(out _)){};
            string id=DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff")+"_"+Guid.NewGuid().ToString("N").Substring(0,6);
            Root=Path.Combine(Application.persistentDataPath,"TestSessions",id);Directory.CreateDirectory(Root);if(SaveDiagnosticPhotos){Directory.CreateDirectory(Path.Combine(Root,"camera"));Directory.CreateDirectory(Path.Combine(Root,"vr"));}
            Current=new Manifest{id=id,utc=DateTime.UtcNow.ToString("o"),version=Application.version,requestedSeconds=Mathf.Clamp(Duration,5,120),diagnosticPhotos=SaveDiagnosticPhotos,startTime=Time.unscaledTime};
            await Task.Run(()=>File.WriteAllText(Path.Combine(Root,"session-start.txt"),id));
            if(destroyed||paused||!focused)throw new OperationCanceledException("session interrupted before start");
            if(AttemptCompositorRecording&&!Application.isEditor){Current.screen="headset.mp4";var bind=PicoEnterpriseConnection.EnsureAsync();if(await Task.WhenAny(bind,Task.Delay(7000))==bind&&await bind){screen=new PortalScreenRecorder();Current.screenStartTime=Time.unscaledTime;if(!screen.Start(Path.Combine(Root,"headset.mp4")))Current.screenError=screen.Error;}else Current.screenError="screen service timeout";}
            else Current.screenError=AttemptCompositorRecording?"editor: no headset screen":"compositor capture disabled: separate camera and application videos";
            if(destroyed||paused||!focused){screen?.Dispose();throw new OperationCanceledException("session interrupted during start");}
            Current.startTime=Time.unscaledTime;Current.state="recording";State="recording";Recording=true;Busy=false;nextCamera=nextPose=NextVr=0;nextFlush=Time.unscaledTime+1;writes.Clear();telemetry.Clear();
            portal=FindObjectOfType<PortalManager>();var cam=Camera.main;if(cam!=null&&cam.GetComponent<DoorVrFrameCapture>()==null)cam.gameObject.AddComponent<DoorVrFrameCapture>();
            DoorAutoLocator.Instance?.PrepareInspection();
            Application.logMessageReceivedThreaded+=Log;Event("session_start",JsonUtility.ToJson(Current));SaveManifest();
        }
        catch(Exception e){screen?.Dispose();State="failed";Busy=false;if(Current!=null){Current.state="failed";Current.reason=e.Message;SaveManifest();}Debug.LogWarning("[DoorRecording] start failed "+e.Message);}
    }
    public void Event(string kind,string payload)
    {if(Recording)telemetry.Add(JsonUtility.ToJson(new Entry{time=Time.unscaledTime,kind=kind,payload=payload}));}
    void Log(string message,string stack,LogType type){if(logs.Count<1000)logs.Enqueue(type+" "+message+(type==LogType.Exception?"\n"+stack:""));}
    public void Mark(){Event("user_mark","识别或场景异常，重点复查此时刻");}
    public void CameraFrame(DoorCameraFrame f)
    {
        if(!Recording||f.rgba==null||Time.unscaledTime<nextCamera)return;nextCamera=Time.unscaledTime+1f/15f;
        if(cameraVideo==null)cameraVideo=new PortalFrameVideo(Path.Combine(Root,"camera.mp4"),640,480);
        bool submitted=cameraVideo.Offer(f.rgba,f.width,f.height,f.time-Current.startTime);
        if(!submitted&&!Application.isEditor){Current.droppedFrames++;return;}
        int index=++Current.cameraFrames;string name="camera/"+index.ToString("00000"),root=Root;
        Event("camera_frame","camera.mp4 frame="+index+" time="+f.time.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
        if(index==1||index%15==0){var info=DoorTrainingCapture.Describe(f,"unclassified",Current.id,Application.version);info.purpose="live_video_metadata";Event("camera_metadata",JsonUtility.ToJson(info));}
        if(!SaveDiagnosticPhotos)return;
        writes.RemoveAll(t=>t.IsCompletedSuccessfully);if(writes.Count>=4){Current.droppedFrames++;return;}
        byte[] rgba=(byte[])f.rgba.Clone();int w=f.width,h=f.height;
        var meta=DoorTrainingCapture.Describe(f,"unclassified",Current.id,Application.version);meta.purpose="optional_video_diagnostic";string json=JsonUtility.ToJson(meta);
        writes.Add(Task.Run(()=>{File.WriteAllBytes(Path.Combine(root,name+".png"),DoorTrainingCapture.EncodeTopDown(rgba,w,h));File.WriteAllText(Path.Combine(root,name+".json"),json);}));
    }
    public void VrFrame(byte[] bytes,int width,int height,float captured,string eye,string session)
    {
        if(!Recording||Current.id!=session)return;
        if(vrVideo==null){int h=Mathf.Max(2,Mathf.RoundToInt(640f*height/width)/2*2);vrVideo=new PortalFrameVideo(Path.Combine(Root,"virtual.mp4"),640,h);}
        bool submitted=vrVideo.Offer(bytes,width,height,captured-Current.startTime);
        if(!submitted&&!Application.isEditor){Current.droppedFrames++;return;}
        int index=++Current.vrFrames;
        Event("vr_frame","virtual.mp4 frame="+index+" time="+captured.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+" eye="+eye+" "+width+"x"+height);
        if(!SaveDiagnosticPhotos)return;
        writes.RemoveAll(t=>t.IsCompletedSuccessfully);if(writes.Count>=4){Current.droppedFrames++;return;}
        string file="vr/"+index.ToString("00000")+".png",root=Root;
        writes.Add(Task.Run(()=>File.WriteAllBytes(Path.Combine(root,file),ImageConversion.EncodeArrayToPNG(bytes,GraphicsFormat.R8G8B8A8_UNorm,(uint)width,(uint)height))));
    }
    void Update()
    {
        if(!Recording)return;float now=Time.unscaledTime;
        if(now-Current.startTime>=Current.requestedSeconds){Stop("duration");return;}
        if(now>=nextPose)
        {
            nextPose=now+.05f;var cam=Camera.main;var ble=PicoDoorBleLink.Instance;var occ=PhysicalDoorOcclusion.Instance;var vision=DoorVisualVerification.Instance;
            Event("pose",JsonUtility.ToJson(new PoseData{time=now,deltaTime=Time.unscaledDeltaTime,headPosition=cam==null?Vector3.zero:cam.transform.position,headRotation=cam==null?Quaternion.identity:cam.transform.rotation,left=PortalControllerInput.Read(false),right=PortalControllerInput.Read(true),doorState=DoorCornerMarker.Instance?.PanelState??"missing",ble=ble?.Status??"missing",servoPosition=ble?.Servo.Position??0,servoPositionFresh=ble!=null&&ble.Servo.PositionFresh(now),doorAngle=occ?.DoorAngle??0,angleAvailable=occ?.AngleAvailable??false,angleSource=occ?.AngleSource??"unavailable",angleSampleTime=occ?.AngleSampleTime??-1,servoMode=ble?.Servo.Mode??0,servoPositionTime=ble==null||float.IsInfinity(ble.Servo.PositionTime)?-1:ble.Servo.PositionTime,visualAccepted=vision?.Latest.accepted??false,visualTime=vision?.Latest.time??-1,visualAngle=vision?.Latest.angle??0,visualState=vision?.State??"missing",visualResidual=vision?.Residual??0,visualReference=vision?.Evidence.HasReference??false,visualReferenceTime=vision?.Evidence.ReferenceTime??-1,failClosed=occ?.FailClosed??true,occlusion=occ?.State??"missing",story=PortalStoryDirector.Instance?.Status??"missing",gate=DoorVisionDiagnostics.Instance?.Latest.gate??"missing",sceneHidden=portal==null||portal.calibrationHidden,corners=portal?.GetWorldCorners()}));
        }
        while(logs.TryDequeue(out var line))Event("log",line);
        if(now>=nextFlush){Flush();nextFlush=now+1;}
        if(writes.Exists(t=>t.IsFaulted)||logWrite.IsFaulted){Stop("storage_error");}
        if(!Application.isEditor&&((cameraVideo!=null&&cameraVideo.Error!="")||(vrVideo!=null&&vrVideo.Error!="")))Stop("video_error");
        if(!Application.isEditor&&now-Current.startTime>8&&(Current.cameraFrames==0||Current.vrFrames==0))Stop("video_frames_timeout");
    }
    void Flush(){if(telemetry.Count==0)return;string batch=string.Join("\n",telemetry)+"\n";telemetry.Clear();string path=Path.Combine(Root,"telemetry.jsonl");Task prior=logWrite;logWrite=Task.Run(async()=>{await prior;File.AppendAllText(path,batch);});}
    void SaveManifest(){if(Current==null||Root=="")return;try{string path=Path.Combine(Root,"manifest.json");File.WriteAllText(path+".tmp",JsonUtility.ToJson(Current,true));if(File.Exists(path))File.Delete(path);File.Move(path+".tmp",path);}catch(Exception e){Debug.LogWarning("[DoorRecording] manifest "+e.Message);}}
    public async void Stop(string reason="user")
    {
        if(!Recording)return;Event("session_stop",reason);Recording=false;Busy=true;State="saving";Application.logMessageReceivedThreaded-=Log;
        Current.endTime=Time.unscaledTime;Current.reason=reason;screen?.Dispose();Current.screenError=screen?.Error??Current.screenError;
        try
        {
            Flush();
            // Finalize both codecs even if a diagnostic-file or telemetry write failed.
            var pending=new List<Task>(writes){logWrite,cameraVideo?.FinishAsync()??Task.CompletedTask,vrVideo?.FinishAsync()??Task.CompletedTask};
            await Task.WhenAll(pending);
            Current.cameraVideoFrames=cameraVideo?.Frames??0;Current.vrVideoFrames=vrVideo?.Frames??0;
            Current.cameraVideoError=cameraVideo?.Error??"no camera video frames";Current.vrVideoError=vrVideo?.Error??"no application video frames";
            Current.cameraVideoFinalized=cameraVideo?.Valid??false;Current.vrVideoFinalized=vrVideo?.Valid??false;
            string video=Path.Combine(Root,"headset.mp4");Current.screenBytes=File.Exists(video)?new FileInfo(video).Length:0;
            Current.screenFinalized=AttemptCompositorRecording&&Current.screenBytes>4096&&string.IsNullOrEmpty(Current.screenError)&&PortalFrameVideo.Validate(video)=="";
            Current.state=Current.cameraVideoFinalized&&Current.vrVideoFinalized&&(!AttemptCompositorRecording||Current.screenFinalized)?"complete":"partial";State=Current.state;
        }
        catch(Exception e){Current.state=State="failed";Current.reason+="; "+e.Message;}
        finally{Busy=false;SaveManifest();Debug.Log("[DoorRecording] saved "+Root+" state="+Current.state+" camera="+Current.cameraFrames+" vr="+Current.vrFrames+" screen="+Current.screenBytes);}
    }
    void OnApplicationPause(bool v){paused=v;if(v)Stop("application_paused");}
    void OnApplicationFocus(bool v){focused=v;if(!v)Stop("focus_lost");}
    void OnDestroy(){destroyed=true;Stop("destroyed");screen?.Dispose();Application.logMessageReceivedThreaded-=Log;if(Instance==this)Instance=null;}
}

// Application video excludes passthrough; camera.mp4 is the separately timestamped real camera stream.
public sealed class DoorVrFrameCapture : MonoBehaviour
{
    void OnRenderImage(RenderTexture source,RenderTexture destination)
    {
        Graphics.Blit(source,destination);
        var r=DoorTestRecorder.Instance;if(r==null||!r.Recording||r.VrPending||Time.unscaledTime<r.NextVr||!SystemInfo.supportsAsyncGPUReadback)return;
        r.NextVr=Time.unscaledTime+1f/15f;r.VrPending=true;float time=Time.unscaledTime;string session=r.Current.id,eye=GetComponent<Camera>().stereoActiveEye.ToString();
        int w=640,h=Mathf.Max(2,Mathf.RoundToInt(w*source.height/(float)source.width));var temp=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32);Graphics.Blit(source,temp);
        AsyncGPUReadback.Request(temp,0,TextureFormat.RGBA32,request=>{try{if(!request.hasError&&r!=null)r.VrFrame(request.GetData<byte>().ToArray(),w,h,time,eye,session);}finally{RenderTexture.ReleaseTemporary(temp);if(r!=null)r.VrPending=false;}});
    }
}
