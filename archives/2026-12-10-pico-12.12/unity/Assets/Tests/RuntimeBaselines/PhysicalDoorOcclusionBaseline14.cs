#if UNITY_EDITOR
using System;
using UnityEngine;

[DefaultExecutionOrder(2000)]
public sealed class PhysicalDoorOcclusionBaseline14 : MonoBehaviour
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
    public static PhysicalDoorOcclusionBaseline14 Instance {get;private set;}
    public Calibration Settings=new Calibration();
    public string State {get;private set;}="need_closed";
    public float DoorAngle {get;private set;}
    public bool AngleAvailable {get;private set;}
    public float AngleSampleTime {get;private set;}=-1;
    public string AngleSource {get;private set;}="unavailable";
    public bool FailClosed {get;private set;}=true;
    public bool RequireVisualVerification=true;
    const string Key="SuzumePortal.PhysicalLeafSync.V1";
    PortalManager portal;Mesh mesh;MeshRenderer renderer;Material material;
    Vector3[] previous;bool notice;float noticeUntil;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if(!Application.isEditor&&Application.platform==RuntimePlatform.Android&&Application.identifier=="com.suzume.portal.bletrial")
            new GameObject("PhysicalDoorOcclusionBaseline14").AddComponent<PhysicalDoorOcclusionBaseline14>();
    }
    void Awake()
    {
        Instance=this;
        try{if(PlayerPrefs.HasKey(Key))Settings=JsonUtility.FromJson<Calibration>(PlayerPrefs.GetString(Key))??new Calibration();}catch(Exception){Settings=new Calibration();}
        Settings.hasClosed=Settings.hasOpen=false; // Geometry survives; motor zero is session-only.
        Settings.thicknessMm=Safe(Settings.thicknessMm,.5f,10,2);Settings.marginMm=Safe(Settings.marginMm,0,3,.5f);
        Settings.hingeOffsetMm=Safe(Settings.hingeOffsetMm,-10,10,0);Settings.depthOffsetMm=Safe(Settings.depthOffsetMm,-10,10,0);
        mesh=new Mesh{name="Physical door leaf occlusion"};mesh.MarkDynamic();
        gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;renderer=gameObject.AddComponent<MeshRenderer>();
        var source=Resources.Load<Material>("DoorMark/PhysicalDoorLeafMask");
        if(source!=null){material=new Material(source);renderer.sharedMaterial=material;}
        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.enabled=false;
    }
    public void Initialize(PortalManager manager){portal=manager;}
    static float Safe(float v,float min,float max,float fallback)=>float.IsNaN(v)||float.IsInfinity(v)?fallback:Mathf.Clamp(v,min,max);
    public bool CanCapture
    {
        get{var b=PicoDoorBleLink.Instance;return b!=null&&b.IsServo&&!b.Servo.Busy&&b.Servo.TelemetryFresh(Time.unscaledTime,1.2f);}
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
        notice=false;Save();return true;
    }
    public bool CaptureSimpleBaseline(bool clockwise)
    {
        var b=PicoDoorBleLink.Instance;
        if(!CanCapture||!b.Servo.SetCurrentZero(Time.unscaledTime))return false;
        // The UI labels this action "current position = 0". It proves no physical closed pose.
        // Keep it exclusively in the control domain; visual registration is image-derived.
        DoorMotionSettings.SetDirection(clockwise);return true;
    }
    public void Save(){PlayerPrefs.SetString(Key,JsonUtility.ToJson(Settings));PlayerPrefs.Save();}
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
        var verification=DoorVisualVerification.Instance;
        if(RequireVisualVerification)
        {
            State="visual_"+(verification?.State??"waiting");
            if(verification!=null&&b!=null&&b.IsServo&&b.Servo.PositionFresh(now)&&verification.Evidence.CurrentAngle(now,out var measured,out var sampleTime))
            {
                DoorAngle=measured;AngleAvailable=true;AngleSampleTime=sampleTime;AngleSource="vision_aligned_position";
                // This is a rendering-domain check. It never prevents a motor command.
                if(measured>=0&&measured<=120){FailClosed=false;State="synced";}else State="outside_visual_range";
            }
        }
        else if(!Settings.hasClosed)State="need_closed";
        else if(!Settings.Valid)State="need_open";
        else if(b==null||!b.IsServo||!b.Servo.PositionFresh(now))State="stale";
        else if(!Settings.TryAngle(b.DeviceAddress,b.Servo.Mode,b.Servo.Position,out float angle))State="mismatch";
        else {FailClosed=false;DoorAngle=Mathf.Clamp(angle,0,120);AngleAvailable=true;AngleSampleTime=b.Servo.PositionTime;AngleSource="manual_position_reference";State="synced";}
        if(!FailClosed&&RequireVisualVerification)
        {
            if(DoorCornerMarker.Instance?.PlacementTrackingValid!=true){FailClosed=true;State="placement_untracked";}
            else if(DoorAngle<=3){FailClosed=true;State="door_closed";}
            else if(verification==null||!verification.Verified(now)){FailClosed=true;State="visual_"+(verification?.State??"waiting");}
            else State="dual_verified";
        }
        if(notice&&now<noticeUntil)State="same_position";else notice=false;
        if(portal!=null&&material==null){portal.calibrationHidden=true;portal.UpdatePortalState();}
        if(portal==null||material==null||portal.calibrationHidden){renderer.enabled=false;return;}
        // Keep opening stencil during normal depth occlusion. Erase it only if tracking is unavailable.
        material.SetFloat("_StencilPass",FailClosed?2:0);
        material.SetFloat("_DepthTest",FailClosed?8:4);
        var corners=portal.GetWorldCorners();
        var vertices=PhysicalDoorLeafGeometry.Vertices(corners,FailClosed?0:DoorAngle,Settings.left,Settings.toward,FailClosed?0:Settings.thicknessMm*.001f,Settings.marginMm*.001f,FailClosed?0:Settings.hingeOffsetMm*.001f,FailClosed?0:Settings.depthOffsetMm*.001f);
        if(!FailClosed&&RequireVisualVerification&&verification!=null&&vertices!=null)
        {
            var visual=PhysicalDoorLeafGeometry.Vertices(corners,Mathf.Clamp(DoorAngle+verification.Residual,0,120),Settings.left,Settings.toward,Settings.thicknessMm*.001f,Settings.marginMm*.001f,Settings.hingeOffsetMm*.001f,Settings.depthOffsetMm*.001f);
            var combined=new Vector3[16];Array.Copy(vertices,combined,8);Array.Copy(visual,0,combined,8,8);vertices=combined;
        }
        renderer.enabled=vertices!=null;if(vertices==null)return;
        bool changed=previous==null||previous.Length!=vertices.Length;
        if(!changed)for(int i=0;i<vertices.Length;i++)if((vertices[i]-previous[i]).sqrMagnitude>1e-12f){changed=true;break;}
        if(changed){mesh.Clear();mesh.vertices=vertices;mesh.triangles=vertices.Length==16?DoubleTriangles:PhysicalDoorLeafGeometry.Triangles;mesh.RecalculateBounds();previous=vertices;}
    }
    static readonly int[] DoubleTriangles=MakeDoubleTriangles();
    static int[] MakeDoubleTriangles(){var t=PhysicalDoorLeafGeometry.Triangles;var result=new int[t.Length*2];for(int i=0;i<t.Length;i++){result[i]=t[i];result[i+t.Length]=t[i]+8;}return result;}
    void OnDestroy()
    {
        if(Instance==this)Instance=null;
        if(Application.isPlaying){Destroy(mesh);Destroy(material);}else {DestroyImmediate(mesh);DestroyImmediate(material);}
    }
}

#endif
