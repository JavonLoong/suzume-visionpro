using System;
using System.Threading.Tasks;
using UnityEngine;

// Read-only verification: owns image work and rendering permission, never motor commands or anchors.
public sealed class DoorVisualVerification : MonoBehaviour
{
    public static DoorVisualVerification Instance {get;private set;}
    public readonly DoorAngleEvidence Evidence=new DoorAngleEvidence();
    public string State=>Evidence.State;
    public DoorLeafImageCheck.Result Latest {get;private set;}
    public int Checks {get;private set;}
    public float FrameInterval=>budget.Interval;
    public float Residual=>Evidence.Residual;
    public bool Verified(float now)=>Evidence.Verified(now);
    public bool WantsFrames=>DoorCornerMarker.Instance?.PlacementTrackingValid==true&&!paused&&focused&&work==null&&Time.unscaledTime>=nextFrameTime;
    float lastPositionTime=float.NegativeInfinity,nextLog,nextFrameTime,lastRateTime;int lastRateChecks;
    int revision=-1;bool paused,focused=true;Task<DoorLeafImageCheck.Result> work;
    readonly DoorCameraFrame copy=new DoorCameraFrame();
    readonly Vector3[] jobCorners=new Vector3[4],currentCorners=new Vector3[4];int jobRevision,jobGeneration;
    readonly DoorLeafImageCheck.Workspace workspace=new DoorLeafImageCheck.Workspace();
    readonly DoorVisionBudget budget=new DoorVisionBudget();
    PortalManager portal;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot(){if(!Application.isEditor&&Application.platform==RuntimePlatform.Android&&(Application.identifier=="com.suzume.portal.bletrial"||Application.identifier=="com.suzume.portal.dec1210"||Application.identifier=="com.suzume.portal.dec1212"))new GameObject("DoorVisualVerification").AddComponent<DoorVisualVerification>();}
    void Awake(){Instance=this;}
    void ResetVerification(string reason){Evidence.InvalidateVision(reason);}
    public void CameraFailure(string reason){ResetVerification(reason);}
    void Update()
    {
        budget.ObserveRender(Time.unscaledDeltaTime);
        var marker=DoorCornerMarker.Instance;var b=PicoDoorBleLink.Instance;var physical=PhysicalDoorOcclusion.Instance;
        var settings=physical?.Settings;
        bool placed=marker!=null&&marker.PlacementTrackingValid&&!paused&&focused;
        bool connected=b!=null&&b.IsServo&&b.Servo.Ready&&!b.Servo.Fault;
        if(settings!=null&&Evidence.SetContext(connected?b.DeviceAddress:"",connected?b.Servo.Mode:0,placed?marker.PlacementRevision:-1,settings.left,settings.toward,settings.hingeOffsetMm,settings.depthOffsetMm))
        {lastPositionTime=float.NegativeInfinity;}
        if(b!=null&&placed&&b.Servo.PositionFresh(Time.unscaledTime)&&b.Servo.PositionTime!=lastPositionTime)
        {
            lastPositionTime=b.Servo.PositionTime;
            Evidence.ObservePosition(lastPositionTime,b.Servo.Position);
            if(DoorTestRecorder.Instance?.Recording==true)DoorTestRecorder.Instance.Event("door_position",JsonUtility.ToJson(new PositionEvidence{receivedAt=lastPositionTime,position=b.Servo.Position,mode=b.Servo.Mode,address=b.DeviceAddress,placementRevision=marker.PlacementRevision}));
        }
        if(marker==null||!marker.PlacementTrackingValid||paused||!focused){ResetVerification(marker?.IsBrowsing==true?"tracking_lost":"not_locked");}
        else if(revision!=marker.PlacementRevision){revision=marker.PlacementRevision;ResetVerification("checking");}
        if(work!=null&&work.IsCompleted)
        {
            var done=work;work=null;
            if(done.IsFaulted){ResetVerification("image_error");}
            else if(placed&&jobRevision==revision&&jobGeneration==Evidence.Generation&&CurrentCornersMatch())
            {
                budget.ObserveAnalysis(done.Result.milliseconds);AcceptObservation(done.Result,Time.unscaledTime);
            }
            else ResetVerification("placement_changed");
        }
        Evidence.Process(Time.unscaledTime);
        if(marker?.IsBrowsing==true&&Time.unscaledTime>=nextLog)
        {
            float now=Time.unscaledTime,actualHz=(Checks-lastRateChecks)/Mathf.Max(.001f,now-lastRateTime);
            nextLog=now+2;lastRateTime=now;lastRateChecks=Checks;
            Debug.Log("[DoorDual] state="+State+" revision="+revision+" independentAngle="+Latest.angle+" residual="+Residual+" edgeScore="+Latest.score+" frameScore="+Latest.frameSupport+" checks="+Checks+" imageMs="+Latest.milliseconds+" age="+(now-Latest.time)+" targetCheckHz="+(1f/FrameInterval)+" actualCheckHz="+actualHz+" frameMs="+budget.RenderMilliseconds);
        }
    }
    [Serializable] sealed class PositionEvidence {public float receivedAt;public int position,mode,placementRevision;public string address;}
    public bool AngleAt(float time,out float angle)=>Evidence.AngleAt(time,out angle);
    void AcceptObservation(DoorLeafImageCheck.Result result,float now)
    {
        if(result.time<=Latest.time&&Checks>0)return;
        Latest=result;Checks++;
        Evidence.SubmitVision(Latest.time,Latest.angle,Latest.accepted,Latest.gate,now);
        if(DoorTestRecorder.Instance?.Recording==true)DoorTestRecorder.Instance.Event("door_visual",JsonUtility.ToJson(Latest));
    }
    public static bool CornersMatch(Vector3[] a,Vector3[] b){if(a==null||b==null||a.Length!=4||b.Length!=4)return false;for(int i=0;i<4;i++)if((a[i]-b[i]).sqrMagnitude>.000004f)return false;return true;}
    bool CurrentCornersMatch(){if(portal==null)return false;portal.CopyWorldCorners(currentCorners);return CornersMatch(jobCorners,currentCorners);}
    public bool Observe(DoorCameraFrame f)
    {
        if(!WantsFrames)return false;
        nextFrameTime=Time.unscaledTime+FrameInterval;
        if(portal==null)portal=FindObjectOfType<PortalManager>();var s=PhysicalDoorOcclusion.Instance?.Settings;
        if(portal==null||s==null)return false;
        if(!f.poseCorrected||f.captureAge>.25f){ResetVerification("camera_pose");return false;}
        if(Time.unscaledTime-f.time>.45f){ResetVerification("image_stale");return false;}
        if(copy.gray==null||copy.gray.Length!=f.width*f.height)copy.gray=new byte[f.width*f.height];
        Buffer.BlockCopy(f.gray,0,copy.gray,0,copy.gray.Length);
        copy.width=f.width;copy.height=f.height;copy.fx=f.fx;copy.fy=f.fy;copy.cx=f.cx;copy.cy=f.cy;copy.cameraToWorld=f.cameraToWorld;copy.time=f.time;
        portal.CopyWorldCorners(jobCorners);jobRevision=DoorCornerMarker.Instance.PlacementRevision;jobGeneration=Evidence.Generation;
        bool left=s.left,toward=s.toward;float hinge=s.hingeOffsetMm*.001f,depth=s.depthOffsetMm*.001f;
        work=Task.Run(()=>DoorLeafImageCheck.Analyze(copy,jobCorners,left,toward,hinge,depth,workspace));return true;
    }
    public string Summary
    {
        get
        {
            switch(State)
            {
                case "verified":return "门框已固定 · 角度与画面一致";
                case "disagree":return "门框已固定 · 角度与画面不一致";
                case "offscreen":case "too_small":return "门框已固定 · 请靠近并看向整扇门";
                case "frame_mismatch":return DoorLeafCameraBridge.Instance?.CandidateFresh==true?"已找到门板候选 · 空间贴合尚未通过":"位置已固定 · 正在寻找门板轮廓";
                case "leaf_not_found":case "ambiguous":case "edge_uncertain":return "门框已固定 · 门扇边缘尚不清楚";
                case "camera_pose":case "image_stale":case "image_error":return "门框已固定 · 等待有效相机画面";
                case "tracking_lost":return "空间跟踪暂时丢失，画面已隐藏";
                case "angle_history":return "门框已固定 · 等待同步角度";
                case "position_unavailable":return Evidence.IndependentAngle(Time.unscaledTime,out _,out _)?"视觉跟随门板":"等待门板识别";
                case "aligning":case "aligned":return "门框已固定 · 正在对齐画面与位置反馈";
                default:return "门框已固定 · 正在核对角度和画面";
            }
        }
    }
    void OnApplicationPause(bool value){paused=value;if(value)ResetVerification("tracking_lost");}
    void OnApplicationFocus(bool value){focused=value;if(!value)ResetVerification("tracking_lost");}
    void OnDestroy(){if(Instance==this)Instance=null;}
}
