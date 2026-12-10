using System;
using UnityEngine;

[DefaultExecutionOrder(2000)]
public sealed class PhysicalDoorOcclusion : MonoBehaviour
{
    [Serializable] public class Calibration
    {
        public string address="";public int mode,closed,open90;public bool hasClosed,hasOpen,left=true,toward=true;
        public float thicknessMm=2,marginMm=.5f;
        public float hingeOffsetMm,depthOffsetMm;
        public bool directDrive,directClockwise;
        public bool Valid=>hasClosed&&(hasOpen||directDrive)&&!string.IsNullOrEmpty(address)&&mode>=1&&mode<=4&&closed>=500&&closed<=2500&&(directDrive||(open90>=500&&open90<=2500&&Math.Abs(open90-closed)>=20));
        public bool TryAngle(string board,int currentMode,int position,out float angle)
        {
            angle=0;if(!Valid||!string.Equals(address,board,StringComparison.OrdinalIgnoreCase)||mode!=currentMode)return false;
            angle=directDrive?(position-closed)*(mode<3?270f:180f)/2000f*((mode==1||mode==3)?1:-1)*(directClockwise?1:-1):(position-closed)*90f/(open90-closed);
            return !float.IsNaN(angle)&&!float.IsInfinity(angle)&&angle>=-5&&angle<=125;
        }
    }
    public static PhysicalDoorOcclusion Instance {get;private set;}
    public Calibration Settings=new Calibration();
    public string State {get;private set;}="need_closed";
    public float DoorAngle {get;private set;}
    public bool AngleAvailable {get;private set;}
    public float AngleSampleTime {get;private set;}=-1;
    public string AngleSource {get;private set;}="unavailable";
    public bool FailClosed {get;private set;}=true;
    public bool RequireVisualVerification=false;
    public bool ForceServoOnly {get;set;}
    const string Key="SuzumePortal.PhysicalLeafSync.V1";
    const float ServoFreshSeconds=1.2f;
    const float ClosedAngleThreshold=2f;
    PortalManager portal;Mesh mesh;MeshRenderer renderer;Material material;
    readonly Vector3[] renderCorners=new Vector3[4];
    readonly PhysicalDoorLeafMeshBuffer leafMesh=new PhysicalDoorLeafMeshBuffer();
    bool notice,maskStateSet,lastMaskClosed;float noticeUntil;
    string lastVisualState,visualStateText;
    int lastObservedZero=-1;bool hadObservedZero;
    float prevServoDeg,prevServoTime=-1f,servoVelocityDegPerSec;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if(!Application.isEditor&&Application.platform==RuntimePlatform.Android&&(Application.identifier=="com.suzume.portal.bletrial"||Application.identifier=="com.suzume.portal.dec1210"||Application.identifier=="com.suzume.portal.dec1212"||Application.identifier=="com.suzume.portal.fix1212"))
            new GameObject("PhysicalDoorOcclusion").AddComponent<PhysicalDoorOcclusion>();
    }
    void Awake()
    {
        Instance=this;
        try{if(PlayerPrefs.HasKey(Key))Settings=JsonUtility.FromJson<Calibration>(PlayerPrefs.GetString(Key))??new Calibration();}catch(Exception){Settings=new Calibration();}
        Settings.thicknessMm=Safe(Settings.thicknessMm,.5f,10,2);Settings.marginMm=Safe(Settings.marginMm,0,3,.5f);
        Settings.hingeOffsetMm=Safe(Settings.hingeOffsetMm,-10,10,0);Settings.depthOffsetMm=Safe(Settings.depthOffsetMm,-10,10,0);
        EnsureRenderResources();
        if(renderer!=null)renderer.enabled=false;
    }
    void EnsureRenderResources()
    {
        if(mesh==null){mesh=new Mesh{name="Physical door leaf occlusion"};mesh.MarkDynamic();}
        var filter=GetComponent<MeshFilter>()??gameObject.AddComponent<MeshFilter>();
        filter.sharedMesh=mesh;
        if(renderer==null)renderer=GetComponent<MeshRenderer>()??gameObject.AddComponent<MeshRenderer>();
        if(material==null)
        {
            var source=Resources.Load<Material>("DoorMark/PhysicalDoorLeafMask");
            if(source!=null)material=new Material(source);
            else
            {
                var shader=Shader.Find("Suzume/PhysicalDoorLeafMask");
                if(shader!=null)material=new Material(shader);
            }
            if(material!=null)renderer.sharedMaterial=material;
        }
        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
    }
    public void Initialize(PortalManager manager){portal=manager;}
    static float Safe(float v,float min,float max,float fallback)=>float.IsNaN(v)||float.IsInfinity(v)?fallback:Mathf.Clamp(v,min,max);
    static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
    public bool ToggleHingeSide(){Settings.left=!Settings.left;Save();return Settings.left;}
    public bool ToggleOpensToward(){Settings.toward=!Settings.toward;Save();return Settings.toward;}
    public bool ToggleForceServoOnly(){ForceServoOnly=!ForceServoOnly;return ForceServoOnly;}
    public bool CanCapture
    {
        get{var b=PicoDoorBleLink.Instance;return b!=null&&b.IsServo&&!b.Servo.Busy&&b.Servo.HasPositionFeedback&&b.Servo.TelemetryFresh(Time.unscaledTime,ServoFreshSeconds);}
    }
    public bool Capture(bool open)
    {
        if(!CanCapture)return false;
        var b=PicoDoorBleLink.Instance;
        if(!string.Equals(Settings.address,b.DeviceAddress,StringComparison.OrdinalIgnoreCase)||Settings.mode!=b.Servo.Mode)
        {Settings.hasClosed=Settings.hasOpen=false;Settings.address=b.DeviceAddress;Settings.mode=b.Servo.Mode;}
        if(open)
        {
            if(!Settings.hasClosed||Math.Abs(b.Servo.Position-Settings.closed)<20){notice=true;noticeUntil=Time.unscaledTime+3;return false;}
            Settings.open90=b.Servo.Position;Settings.hasOpen=true;
        }
        else {Settings.closed=b.Servo.Position;Settings.hasClosed=true;Settings.hasOpen=false;Settings.directDrive=false;}
        notice=false;prevServoDeg=0f;prevServoTime=-1f;servoVelocityDegPerSec=0f;Save();return true;
    }
    public bool CaptureSimpleBaseline(bool clockwise)
    {
        var b=PicoDoorBleLink.Instance;
        if(!CanCapture||!b.Servo.SetCurrentZero(Time.unscaledTime))return false;
        // The UI labels this action "current position = 0". It proves no physical closed pose.
        // Keep it exclusively in the control domain; visual registration is image-derived.
        hadObservedZero=true;lastObservedZero=b.Servo.ZeroPosition;
        prevServoDeg=0f;prevServoTime=-1f;servoVelocityDegPerSec=0f;
        DoorVisualVerification.Instance?.Evidence.ResetCalibratedChannel();
        DoorMotionSettings.SetDirection(clockwise);b.SaveDoorZero();return true;
    }
    public void Save(){PlayerPrefs.SetString(Key,JsonUtility.ToJson(Settings));PlayerPrefs.Save();}
    void ApplyMaskState(bool closed)
    {
        if(material==null)return;
        if(!maskStateSet||lastMaskClosed!=closed)
        {
            // Always replace aperture stencil (Ref 0) wherever the real leaf prism covers the opening:
            // closed uses Always (8) to mask the entire aperture; open uses LEqual (4) for the 3D leaf prism.
            material.SetFloat("_StencilPass",2f);
            material.SetFloat("_DepthTest",closed?8f:4f);
            maskStateSet=true;lastMaskClosed=closed;
        }
    }
    public void ApplyManualAngleForTest(Vector3[] opening,float angleDegrees,bool left,bool toward,float thicknessMeters,float marginMeters,float hingeOffsetMeters,float depthOffsetMeters)
    {
        EnsureRenderResources();
        if(material==null||renderer==null){if(renderer!=null)renderer.enabled=false;return;}
        bool validAngle=Finite(angleDegrees);
        float clamped=validAngle?Mathf.Clamp(angleDegrees,0f,120f):0f;
        FailClosed=!validAngle||clamped<=ClosedAngleThreshold;
        DoorAngle=FailClosed?0f:clamped;
        AngleAvailable=validAngle;
        AngleSampleTime=Time.unscaledTime;
        AngleSource="manual_test";
        State=FailClosed?"door_closed":"manual_test";
        ApplyMaskState(FailClosed);
        renderer.enabled=leafMesh.Update(mesh,opening,FailClosed?0f:DoorAngle,left,toward,
            FailClosed?0f:thicknessMeters,marginMeters,FailClosed?0f:hingeOffsetMeters,
            FailClosed?0f:depthOffsetMeters,false,0f);
    }
    void LateUpdate(){Evaluate(Time.unscaledTime);}
    public void Evaluate(float now)
    {
        if(portal==null)portal=FindObjectOfType<PortalManager>();
        var b=PicoDoorBleLink.Instance;
        if(b!=null)b.Servo.TrackPosition=true;
        // Enforce aperture-only rendering even if a legacy full-world flag was restored.
        if(portal!=null&&(!portal.physicalOpeningOnly||portal.fullMeadowView))
        {portal.physicalOpeningOnly=true;portal.fullMeadowView=false;portal.UpdatePortalState();}
        FailClosed=true;DoorAngle=0;AngleAvailable=false;AngleSampleTime=-1;AngleSource="unavailable";
        bool includeVisual=false;float visualUnionAngle=0;
        var verification=DoorVisualVerification.Instance;
        var evidence=verification?.Evidence;
        if(b!=null&&b.IsServo&&b.Servo.HasSessionZero)
        {
            if(!hadObservedZero||lastObservedZero!=b.Servo.ZeroPosition)
            {
                if(hadObservedZero)evidence?.ResetCalibratedChannel();
                prevServoDeg=0f;prevServoTime=-1f;servoVelocityDegPerSec=0f;
            }
            hadObservedZero=true;lastObservedZero=b.Servo.ZeroPosition;
        }
        else if(hadObservedZero)
        {
            hadObservedZero=false;lastObservedZero=-1;
            prevServoDeg=0f;prevServoTime=-1f;servoVelocityDegPerSec=0f;
            evidence?.ResetCalibratedChannel();
        }
        bool servoTelemetryFresh=b!=null&&b.IsServo&&b.Servo.HasPositionFeedback&&b.Servo.TelemetryFresh(now,ServoFreshSeconds);
        bool hasCalibratedServo=false;float calibratedDeg=0;
        if(servoTelemetryFresh&&b.Servo.HasSessionZero)
        {
            float rawCal=b.Servo.CalibratedOpenDegrees;
            if(Finite(rawCal))
            {
                hasCalibratedServo=true;calibratedDeg=rawCal;
                evidence?.ObserveCalibratedAngle(b.Servo.PositionTime,calibratedDeg);
            }
        }
        bool hasServoDeg=false;float servoDeg=0,servoTime=-1;
        if(servoTelemetryFresh)
        {
            if((Settings.hasOpen||!hasCalibratedServo)&&Settings.TryAngle(b.DeviceAddress,b.Servo.Mode,b.Servo.Position,out float manualDeg))
            {
                hasServoDeg=true;servoDeg=manualDeg;servoTime=b.Servo.PositionTime;
            }
            else if(hasCalibratedServo)
            {
                float candidateDeg=calibratedDeg,candidateTime=b.Servo.PositionTime;
                if(!ForceServoOnly&&evidence!=null&&evidence.TryCalibratedServoAngle(now,out float fusedDeg,out float fusedTime)&&fusedTime==b.Servo.PositionTime)
                {candidateDeg=fusedDeg;candidateTime=fusedTime;}
                if(Finite(candidateDeg)&&candidateDeg>=-10f&&candidateDeg<=130f)
                {hasServoDeg=true;servoDeg=candidateDeg;servoTime=candidateTime;}
            }
        }
        if(!hasServoDeg)
        {
            prevServoDeg=0f;prevServoTime=-1f;servoVelocityDegPerSec=0f;
        }
        else if(servoTime>prevServoTime)
        {
            if(prevServoTime>=0f)
            {
                float dt=servoTime-prevServoTime;
                if(dt>=0.02f&&dt<=0.4f)servoVelocityDegPerSec=Mathf.Clamp((servoDeg-prevServoDeg)/dt,-90f,90f);
                else if(dt>0.4f)servoVelocityDegPerSec=0f;
            }
            prevServoDeg=servoDeg;prevServoTime=servoTime;
        }
        else if(servoTime<prevServoTime)
        {
            prevServoDeg=servoDeg;prevServoTime=servoTime;servoVelocityDegPerSec=0f;
        }
        // Multi-source fusion priority cascade:
        // 1. Dual Verified -> 2. Vision Override -> 3. Moderate Dispute Union -> 4. Servo Feedback Live -> 5. Independent Vision.
        if(!ForceServoOnly&&verification!=null&&verification.Verified(now)&&servoTelemetryFresh&&evidence.CurrentAngle(now,out var measured,out var sampleTime))
        {
            DoorAngle=Mathf.Clamp(measured,0f,120f);AngleAvailable=true;AngleSampleTime=sampleTime;AngleSource="vision_aligned_position";
            FailClosed=DoorAngle<=ClosedAngleThreshold;
            State=FailClosed?"door_closed":"dual_verified";
            includeVisual=!FailClosed&&Mathf.Abs(verification.Residual)>=1.5f;
            visualUnionAngle=Mathf.Clamp(DoorAngle+verification.Residual,0f,120f);
        }
        else if(!ForceServoOnly&&!(hasServoDeg&&servoDeg<=ClosedAngleThreshold)&&evidence!=null&&evidence.VisionOverride(now,out var overrideAngle,out var overrideTime))
        {
            DoorAngle=Mathf.Clamp(overrideAngle,0f,120f);AngleAvailable=true;AngleSampleTime=overrideTime;AngleSource="vision_override";
            FailClosed=DoorAngle<=ClosedAngleThreshold;
            State="vision_override";
        }
        else if(!ForceServoOnly&&evidence!=null&&evidence.ReferenceDisputed&&evidence.VisionFresh(now,1.5f)&&TryDisputeServoAngle(now,evidence,hasServoDeg,servoDeg,servoTime,out var disputeServoDeg,out var disputeServoTime))
        {
            float clampedServo=Mathf.Clamp(disputeServoDeg,0f,120f);
            float clampedVisual=Mathf.Clamp(evidence.VisionAngle,0f,120f);
            DoorAngle=clampedServo;AngleAvailable=true;AngleSampleTime=disputeServoTime;AngleSource="vision_disputed_union";
            FailClosed=clampedServo<=ClosedAngleThreshold;
            includeVisual=!FailClosed;visualUnionAngle=clampedVisual;
            State="vision_disputed_union";
        }
        else if(!RequireVisualVerification&&hasServoDeg)
        {
            DoorAngle=Mathf.Clamp(servoDeg,0f,120f);AngleAvailable=true;AngleSampleTime=servoTime;AngleSource="servo_feedback";
            FailClosed=DoorAngle<=ClosedAngleThreshold;
            State=FailClosed?"door_closed":"synced";
        }
        else if(!ForceServoOnly&&evidence!=null&&evidence.IndependentAngle(now,out var visualAngle,out var visualTime))
        {
            DoorAngle=Mathf.Clamp(visualAngle,0f,120f);AngleAvailable=true;AngleSampleTime=visualTime;AngleSource="independent_vision";
            FailClosed=DoorAngle<=ClosedAngleThreshold;
            State=FailClosed?"door_closed":"vision_only";
        }
        else
        {
            if(RequireVisualVerification)State=VisualState(verification?.State??"waiting");
            else if(b==null||!b.IsServo)State=verification!=null&&!ForceServoOnly?VisualState(verification.State):"waiting";
            else if(!servoTelemetryFresh)State="stale";
            else if(!Settings.hasClosed&&!b.Servo.HasSessionZero)State="need_closed";
            else if(!Settings.Valid&&!b.Servo.HasSessionZero)State="need_open";
            else State="mismatch";
        }
        if(!FailClosed&&(DoorCornerMarker.Instance!=null?!DoorCornerMarker.Instance.PlacementTrackingValid:RequireVisualVerification))
        {FailClosed=true;includeVisual=false;State="placement_untracked";}
        if(!includeVisual&&!FailClosed&&b!=null&&b.IsServo&&b.Servo.Busy&&Math.Abs(servoVelocityDegPerSec)>=5f)
        {
            float leadAngle=Mathf.Clamp(DoorAngle+Mathf.Clamp(servoVelocityDegPerSec*0.12f,-6f,6f),0f,120f);
            if(Math.Abs(leadAngle-DoorAngle)>=1.5f){includeVisual=true;visualUnionAngle=leadAngle;}
        }
        if(notice&&now<noticeUntil)State="same_position";else notice=false;
        if(portal!=null&&portal.PlacementPreview){if(renderer!=null)renderer.enabled=false;return;}
        if(portal!=null&&material==null){portal.calibrationHidden=true;portal.UpdatePortalState();}
        if(portal==null||material==null||renderer==null||portal.calibrationHidden){if(renderer!=null)renderer.enabled=false;return;}
        ApplyMaskState(FailClosed);
        portal.CopyWorldCorners(renderCorners);
        if(FailClosed)includeVisual=false;
        renderer.enabled=leafMesh.Update(mesh,renderCorners,FailClosed?0f:DoorAngle,Settings.left,Settings.toward,
            FailClosed?0f:Settings.thicknessMm*.001f,Settings.marginMm*.001f,FailClosed?0f:Settings.hingeOffsetMm*.001f,
            FailClosed?0f:Settings.depthOffsetMm*.001f,includeVisual,includeVisual?visualUnionAngle:0f);
    }
    static bool TryDisputeServoAngle(float now,DoorAngleEvidence evidence,bool hasServoDeg,float servoDeg,float servoTime,out float angle,out float sampleTime)
    {
        if(hasServoDeg){angle=servoDeg;sampleTime=servoTime;return true;}
        if(evidence!=null&&evidence.TryAlignedAngleIgnoringDispute(now,out angle,out sampleTime))return true;
        angle=0;sampleTime=-1;return false;
    }
    string VisualState(string state)
    {if(lastVisualState!=state){lastVisualState=state;visualStateText="visual_"+state;}return visualStateText;}
    void OnDestroy()
    {
        if(Instance==this)Instance=null;
        if(Application.isPlaying){Destroy(mesh);Destroy(material);}else {DestroyImmediate(mesh);DestroyImmediate(material);}
    }
}
