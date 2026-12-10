using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

[DefaultExecutionOrder(-1000)]
public sealed class PortalSettingsPanel : MonoBehaviour
{
    [Serializable] public class Item {public string id;public int page;public float x,y,w,h;}
    sealed class Control {public Item rect;public Renderer background;public TextMesh label;}
    public static PortalSettingsPanel Instance {get;private set;}
    public static bool OwnsInput=>Instance!=null;
    public bool IsOpen {get;private set;}
    public int Page {get;private set;}=1;
    public Transform Window=>panel;
    public bool IsDragging=>placement!=null&&placement.IsDragging;
    public bool Calibrating {get;private set;}
    public bool Searching {get;private set;}
    public static readonly string[] MainActions={"reconnect","motorTest","motorZero","forceOpen","stopDoor","openDoor","closeDoor","recognize","confirm"};
    const float Width=.84f,Height=.92f,PW=960,PH=1050;
    static readonly string[] TuningHintActions={"移动：左摇杆左右 / 上下，右摇杆前后 · 按住加速","旋转：右摇杆左右转向 · 按住加速","缩放：右摇杆上下等比例调整","随视线摆放"};
    static readonly string[] TuningHintNext={"X 切到旋转","X 切到缩放","X 随视线","X 停下微调"};
    readonly List<Control> controls=new List<Control>();
    readonly List<Material> ownedMaterials=new List<Material>();
    readonly object statusWriteLock=new object();
    PortalManager cachedPortal;
    bool statusWriteInFlight;
    string statusLogPath,lastHintText;
    readonly DoorBleButtonGate shortcuts=new DoorBleButtonGate();
    readonly DoorFrameInputGate frameInput=new DoorFrameInputGate();
    readonly DoorFrameRepeatGate pointerRepeat=new DoorFrameRepeatGate();
    string repeatTarget="";
    readonly DoorFrameButtonGate navigation=new DoorFrameButtonGate();
    readonly List<Vector3[]> undoFrames=new List<Vector3[]>();
    public int AdjustmentTool {get;private set;}
    TextMesh toolHelp;
    Renderer windowBackground,modelCard,angleCard;
    Camera view;Transform panel,hud,hintRoot;PortalPanelPlacement placement;
    Transform motorRoot,positionRoot;
    TextMesh frameState,frameSize,visionAngle,receivedAngle,agreement;
    float adjustmentStep=.001f;
    Material material;Font font;Renderer toggle;TextMesh connection,baseline,motion,vision,hint,chartValue,chartTop,chartBottom,chartEnd,angleValue,speedValue;
    LineRenderer pointer,curve;DoorVisionDiagnostics diagnostics;
    bool initialized,focused=true,paused,rightHand=true,armed,wasTrigger;
    string pressed="",message="";float nextRefresh,nextRecord,searchUntil,shortcutNoticeUntil;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot(){if(!Application.isEditor&&Application.platform==RuntimePlatform.Android&&(Application.identifier=="com.suzume.portal.bletrial"||Application.identifier=="com.suzume.portal.dec1210"||Application.identifier=="com.suzume.portal.dec1212"||Application.identifier=="com.suzume.portal.fix1212"))new GameObject("PortalSettingsPanel").AddComponent<PortalSettingsPanel>();}
    void Awake(){Instance=this;statusLogPath=Path.Combine(Application.persistentDataPath,"settings-status.txt");}
    PortalManager ResolvePortal(){if(cachedPortal==null)cachedPortal=FindObjectOfType<PortalManager>();return cachedPortal;}
    static void Remove(UnityEngine.Object o){if(Application.isPlaying)Destroy(o);else DestroyImmediate(o);}
    Vector3 Pixel(float x,float y,float z=-.005f)=>new Vector3((x/PW-.5f)*Width,(.5f-y/PH)*Height,z);
    Renderer Rect(Transform parent,string name,float x,float y,float w,float h,Color color,int order=4001)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Quad);go.name=name;Remove(go.GetComponent<Collider>());go.transform.SetParent(parent,false);
        go.transform.localPosition=Pixel(x+w/2,y+h/2,order==4000?0:-.002f);go.transform.localScale=new Vector3(w/PW*Width,h/PH*Height,1);
        var r=go.GetComponent<Renderer>();var mat=new Material(material);ownedMaterials.Add(mat);r.sharedMaterial=mat;mat.mainTexture=Texture2D.whiteTexture;mat.color=color;mat.renderQueue=order;return r;
    }
    TextMesh Text(Transform parent,string name,float x,float y,int size,string label,Color? color=null)
    {
        var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.localPosition=Pixel(x,y);
        var t=go.AddComponent<TextMesh>();t.font=font;t.fontSize=size*2;t.characterSize=.0045f;t.anchor=TextAnchor.UpperLeft;t.color=color??new Color(.08f,.10f,.13f);t.lineSpacing=1.2f;t.text=label;
        var r=go.GetComponent<Renderer>();var mat=new Material(font.material);ownedMaterials.Add(mat);r.sharedMaterial=mat;mat.renderQueue=4012;return t;
    }
    void Add(string id,float x,float y,float w,float h,string label,Transform parent=null)
    {
        parent=parent??panel;
        var c=new Control{rect=new Item{id=id,page=parent==positionRoot?1:0,x=x,y=y,w=w,h=h},background=Rect(parent,id,x,y,w,h,Color.white,4010),label=Text(parent,id+"Label",x+w/2,y+h/2,27,label)};
        c.label.anchor=TextAnchor.MiddleCenter;controls.Add(c);
    }
    public void Initialize(Camera cam)
    {
        if(initialized||cam==null)return;view=cam;font=Resources.Load<Font>("TestingUI");material=Resources.Load<Material>("DoorMark/MarkLabel");
        panel=new GameObject("FloatingSettings").transform;panel.SetParent(transform,false);placement=panel.gameObject.AddComponent<PortalPanelPlacement>();RecenterWindow();
        windowBackground=Rect(panel,"Background",0,0,PW,PH,new Color(.94f,.95f,.97f),4000);
        Text(panel,"Title",32,25,38,"铃芽之旅");
        connection=Text(panel,"Connection",360,42,24,"正在连接");Add("reconnect",555,27,145,50,"连接");Add("back",720,27,210,50,"返回 B");
        Add("tabFrame",32,83,430,40,"模型定位");Add("tabMotor",482,83,430,40,"电机控制");
        foreach(var control in controls)control.rect.page=-1;
        int contentStart=panel.childCount;
        Rect(panel,"MotorCard",28,126,904,260,Color.white);
        Text(panel,"AngleTitle",50,149,23,"开门角度");Text(panel,"SpeedTitle",362,149,23,"设定平均速度");Text(panel,"TimeTitle",674,149,23,"开门时间");
        angleValue=Text(panel,"Angle",50,190,49,"100°");speedValue=Text(panel,"Speed",362,190,49,"10°/秒");Text(panel,"Time",674,190,49,"10 秒");
        baseline=Text(panel,"Baseline",50,279,24,"");motion=Text(panel,"Motion",50,328,23,"");
        Add("motorTest",30,410,225,74,"测试 ±10°");Add("motorZero",270,410,225,74,"当前位置设零");
        Add("forceOpen",510,410,225,74,"重新开门");Add("stopDoor",750,410,180,74,"停止");
        Add("openDoor",30,505,435,84,"开门");Add("closeDoor",495,505,435,84,"回零");
        Rect(panel,"ChartCard",28,610,904,175,Color.white);Text(panel,"ChartTitle",48,620,22,"反馈角度 · 本次起点为 0°");
        chartValue=Text(panel,"ChartValue",420,620,21,"");
        Text(panel,"ChartZero",45,705,17,"0°");chartTop=Text(panel,"ChartTop",40,665,17,"+10°");chartBottom=Text(panel,"ChartBottom",40,745,17,"−10°");chartEnd=Text(panel,"ChartEnd",800,758,17,"");
        Rect(panel,"ChartZeroLine",100,716,730,1,new Color(.75f,.78f,.82f));
        curve=new GameObject("MeasuredCurve").AddComponent<LineRenderer>();curve.transform.SetParent(panel,false);curve.useWorldSpace=false;curve.startWidth=curve.endWidth=.0018f;var curveMat=new Material(material);ownedMaterials.Add(curveMat);curve.sharedMaterial=curveMat;curveMat.color=new Color(.15f,.45f,.86f);curveMat.renderQueue=4013;
        Rect(panel,"VisionCard",28,810,904,208,Color.white);Text(panel,"VisionTitle",50,826,28,"门的识别");
        vision=Text(panel,"VisionState",50,872,22,"看向三倍门板，点击一键识别");
        Add("showFrame",50,932,860,64,"模型定位");
        int contentEnd=panel.childCount;
        motorRoot=new GameObject("MotorPage").transform;motorRoot.SetParent(panel,false);
        for(int index=contentStart;index<contentEnd;index++)panel.GetChild(contentStart).SetParent(motorRoot,false);
        BuildPositionPage();
        hud=new GameObject("SettingsLauncher").transform;hud.SetParent(cam.transform,false);
        toggle=Rect(hud,"Launcher",305,1030,350,65,Color.white,4010);toggle.transform.localPosition=new Vector3(0,-.57f,1.35f);
        var launcherText=Text(hud,"LauncherText",0,0,26,"设置");launcherText.anchor=TextAnchor.MiddleCenter;launcherText.transform.localPosition=new Vector3(0,-.57f,1.344f);
        hintRoot=new GameObject("SimpleShortcutHint").transform;
        var hb=Rect(hintRoot,"HintBackground",0,0,960,110,Color.white,4009);hb.transform.localPosition=Vector3.zero;
        hint=Text(hintRoot,"HintText",0,0,27,"");hint.transform.localPosition=new Vector3(-.40f,.035f,-.005f);
        pointer=new GameObject("SettingsPointer").AddComponent<LineRenderer>();pointer.positionCount=2;pointer.startWidth=pointer.endWidth=.0015f;var pointerMat=new Material(material);ownedMaterials.Add(pointerMat);pointer.sharedMaterial=pointerMat;pointerMat.color=new Color(.2f,.65f,1);pointerMat.renderQueue=4013;
        diagnostics=gameObject.AddComponent<DoorVisionDiagnostics>();
        initialized=true;SetOpen(false);Refresh();
#if UNITY_ANDROID && !UNITY_EDITOR
        using(var u=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))using(var a=u.GetStatic<AndroidJavaObject>("currentActivity"))using(var i=a.Call<AndroidJavaObject>("getIntent"))
        {if(i.Call<bool>("getBooleanExtra","com.suzume.OPEN_SETTINGS",false))SetOpen(true);i.Call("removeExtra","com.suzume.OPEN_SETTINGS");i.Call("removeExtra","com.suzume.SETTINGS_PAGE");}
#endif
    }
    public void RecenterWindow(){if(view!=null&&placement!=null)placement.Recenter(view.transform);}
    public void OpenPage(int page){Page=DoorCornerMarker.Instance?.IsEditing==true?1:page==0?0:1;SetOpen(true);Refresh();}
    void BuildPositionPage()
    {
        positionRoot=new GameObject("PositionPage").transform;positionRoot.SetParent(panel,false);
        modelCard=Rect(positionRoot,"FrameCard",28,140,904,400,Color.white);
        Text(positionRoot,"FrameTitle",48,155,28,"整体模型");
        frameState=Text(positionRoot,"FrameState",48,203,23,"");frameSize=Text(positionRoot,"FrameSize",48,245,22,"");
        Add("placeFrame",48,293,270,62,"放置模型",positionRoot);
        Add("recognize",336,293,270,62,"识别对齐",positionRoot);
        Add("adjustFrame",624,293,286,62,"调整",positionRoot);
        string[] moveIds={"moveLeft","moveRight","moveUp","moveDown","moveNear","moveFar"};
        string[] moveLabels={"左移","右移","上移","下移","移近","移远"};
        for(int index=0;index<6;index++)
        {
            Add(moveIds[index],48+index*145,402,137,62,moveLabels[index],positionRoot);
        }
        Add("toolMove",48,293,205,62,"移动",positionRoot);
        Add("toolRotate",267,293,205,62,"旋转",positionRoot);
        Add("toolScale",486,293,205,62,"缩放",positionRoot);
        Add("toolFollow",705,293,205,62,"随视线",positionRoot);
        Add("rotateLeft",48,402,420,62,"向左转",positionRoot);Add("rotateRight",490,402,420,62,"向右转",positionRoot);
        Add("scaleLess",48,402,420,62,"缩小",positionRoot);Add("scaleMore",490,402,420,62,"放大",positionRoot);
        Add("freezeView",48,402,862,62,"停在这里，继续微调",positionRoot);
        toolHelp=Text(positionRoot,"ToolHelp",48,370,20,"");
        Add("frameStep",48,474,270,54,"步长 1 毫米",positionRoot);
        Add("undoFrame",336,474,270,54,"撤销",positionRoot);
        Add("confirm",624,474,286,54,"锁定 A",positionRoot);
        Add("landscape",624,474,286,54,"切换场景",positionRoot);
        angleCard=Rect(positionRoot,"AngleCard",28,556,904,282,Color.white);
        Text(positionRoot,"LeafTitle",48,572,28,"门扇角度");
        visionAngle=Text(positionRoot,"VisionAngle",48,625,23,"");
        receivedAngle=Text(positionRoot,"ReceivedAngle",48,669,23,"");
        agreement=Text(positionRoot,"Agreement",48,715,22,"");
        Add("hingeSide",48,771,420,48,"铰链：左侧",positionRoot);
        Add("openingDirection",490,771,420,48,"开向：朝自己",positionRoot);
    }
    void LayoutPositionPage(bool tuning,bool browsing)
    {
        float modelHeight=tuning?400:250,angleTop=140+modelHeight+16,angleHeight=browsing?282:180;
        modelCard.transform.localPosition=Pixel(480,140+modelHeight/2,-.002f);
        modelCard.transform.localScale=new Vector3(904/PW*Width,modelHeight/PH*Height,1);
        angleCard.transform.localPosition=Pixel(480,angleTop+angleHeight/2,-.002f);
        angleCard.transform.localScale=new Vector3(904/PW*Width,angleHeight/PH*Height,1);
        positionRoot.Find("LeafTitle").localPosition=Pixel(48,angleTop+16);
        visionAngle.transform.localPosition=Pixel(48,angleTop+69);
        receivedAngle.transform.localPosition=Pixel(48,angleTop+113);
        agreement.transform.localPosition=Pixel(48,angleTop+159);
        foreach(var control in controls)
        {
            var item=control.rect;float row;
            switch(item.id)
            {
                case "placeFrame":case "recognize":case "adjustFrame":row=tuning?293:245;break;
                case "confirm":case "landscape":row=tuning?474:317;break;
                case "hingeSide":case "openingDirection":row=angleTop+215;break;
                default:continue;
            }
            item.y=row;control.background.transform.localPosition=Pixel(item.x+item.w/2,row+item.h/2,-.002f);
            control.label.transform.localPosition=Pixel(item.x+item.w/2,row+item.h/2);
        }
        float windowHeight=Page==1?angleTop+angleHeight+32:PH;
        windowBackground.transform.localPosition=Pixel(PW/2,windowHeight/2,0);
        windowBackground.transform.localScale=new Vector3(Width,windowHeight/PH*Height,1);
    }
    public void SetOpen(bool value)
    {
        frameInput.Reset();navigation.Reset();pointerRepeat.Reset();repeatTarget="";
        placement?.CancelDrag();if(value&&!IsOpen)RecenterWindow();IsOpen=value;Calibrating=false;panel?.gameObject.SetActive(value);shortcuts.Reset();armed=false;pressed="";
        if(hintRoot!=null&&view!=null){var h=view.transform;var p=h.position+h.forward*1.35f-h.up*.65f;hintRoot.SetPositionAndRotation(p,PortalPanelPlacement.Facing(p,h));}Refresh();
    }
    public static bool RectContains(Item i,Vector2 p)=>p.x>=i.x&&p.x<=i.x+i.w&&p.y>=i.y&&p.y<=i.y+i.h;
    public static bool PlaneHit(Ray ray,Transform target,out Vector3 local,out Vector3 world)
    {var a=target.InverseTransformPoint(ray.origin);var b=target.InverseTransformVector(ray.direction);local=world=Vector3.zero;if(Mathf.Abs(b.z)<1e-6f)return false;float t=-a.z/b.z;if(t<0||t>4)return false;local=a+b*t;world=ray.GetPoint(t);return true;}
    string Hit(Ray ray,out Vector3 point)
    {
        point=ray.GetPoint(1.25f);if(PlaneHit(ray,toggle.transform,out var a,out var b)&&Mathf.Abs(a.x)<=.5f&&Mathf.Abs(a.y)<=.5f){point=b;return "toggle";}
        if(!IsOpen||!PlaneHit(ray,panel,out a,out b))return "";point=b;var p=new Vector2((a.x/Width+.5f)*PW,(.5f-a.y/Height)*PH);
        if(RectContains(new Item{x=30,y=20,w=350,h=90},p))return "drag";
        foreach(var c in controls)if(c.background.gameObject.activeInHierarchy&&RectContains(c.rect,p))return c.rect.id;return "";
    }
    public bool Can(string id)
    {
        var b=PicoDoorBleLink.Instance;var m=DoorCornerMarker.Instance;
        switch(id)
        {
            case "back":return m?.IsBusy!=true;
            case "toggle":case "close":case "tabFrame":case "showFrame":return true;
            case "tabMotor":return m?.IsEditing!=true&&!Searching;
            case "reconnect":return b!=null;
            case "motorTest":return m?.IsEditing!=true&&(b?.Motor?.Testing==true||b?.Motor?.CanTest==true);
            case "motorZero":return m?.IsEditing!=true&&PhysicalDoorOcclusion.Instance?.CanCapture==true;
            case "openDoor":return m?.IsEditing!=true&&b?.MainDoorReady==true&&!b.Servo.Busy&&b?.Motor?.Testing!=true&&(!b.IsServo||b.Servo.HasPositionFeedback&&b.HasDoorZero);
            case "forceOpen":return m?.IsEditing!=true&&b?.MainDoorReady==true&&(!b.IsServo||b.Servo.HasPositionFeedback||b.Servo.CanStart);
            case "stopDoor":return b?.IsServo==true&&(b.Servo.Ready||b.Servo.Busy);
            case "closeDoor":return m?.IsEditing!=true&&b?.MainDoorReady==true&&(!b.IsServo||(b.Servo.HasPositionFeedback&&b.HasDoorZero));
            case "recognize":return m?.PanelCan("recognize")==true&&!Searching;
            case "confirm":return m?.PanelCan("save")==true;
            case "placeFrame":return m?.PanelCan("manual")==true;
            case "adjustFrame":return m?.PanelCan("adjust")==true;
            case "cancelFrame":return m?.PanelCan("cancel")==true;
            case "undoFrame":return m?.PanelCan("target")==true&&undoFrames.Count>0;
            case "toolMove":case "toolRotate":case "toolScale":case "toolFollow":case "freezeView":case "scaleLess":case "scaleMore":return m?.PanelCan("target")==true;
            case "landscape":return m?.IsBrowsing==true&&m.PanelCan("landscape");
            case "frameStep":case "moveLeft":case "moveRight":case "moveUp":case "moveDown":case "moveNear":case "moveFar":
            case "rotateLeft":case "rotateRight":return m?.PanelCan("target")==true;
            case "hingeSide":case "openingDirection":return PhysicalDoorOcclusion.Instance!=null&&m?.IsBusy!=true;
            default:return false;
        }
    }
    public bool Dispatch(string id,Ray gaze)
    {return DispatchStep(id,gaze,1);}
    bool DispatchStep(string id,Ray gaze,int amount)
    {
        if(!focused||paused||!Can(id))return false;var b=PicoDoorBleLink.Instance;var m=DoorCornerMarker.Instance;bool ok=true;
        if(!Repeatable(id)){pointerRepeat.Reset();repeatTarget="";}
        bool geometry=id.StartsWith("move")||id.StartsWith("rotate")||id=="scaleLess"||id=="scaleMore";
        var previous=geometry?ResolvePortal()?.GetWorldCorners():null;
        switch(id)
        {
            case "back":return Back();
            case "toggle":if(IsOpen)RecenterWindow();else SetOpen(true);break;
            case "close":SetOpen(false);break;
            case "tabFrame":case "showFrame":Page=1;break;
            case "tabMotor":Page=0;break;
            case "reconnect":message="";b.ReconnectFromPanel();break;
            case "motorTest":message="";if(b.Motor.Testing)b.Motor.Cancel();else ok=b.Motor.StartTest();break;
            case "motorZero":ok=PhysicalDoorOcclusion.Instance.CaptureSimpleBaseline(false);message=ok?"已设为零位":"无位置回传，请重新连接";break;
            case "openDoor":message="";ok=b.RequestMainDoor('O');message=ok?"":b.OpenDoorProblem;break;
            case "forceOpen":ok=b.IsServo&&!b.Servo.HasPositionFeedback?b.RestoreAngleControl():b.RequestForceOpen();message=ok?"":b.MainDoorFeedback;break;
            case "stopDoor":b.StopAllDoorMotion();message="已发送停止";break;
            case "closeDoor":message="";ok=b.RequestMainDoor('C');message=ok?"":b.MainDoorFeedback;break;
            case "recognize":
                if(m.PanelCan("cancel"))m.PanelAction("cancel",default);
                if(m.PanelCan("cancel"))m.PanelAction("cancel",default);
                if(DoorAutoLocator.Instance!=null)DoorAutoLocator.Instance.useLeafReference=false;
                var ray=view!=null?new Ray(view.transform.position,view.transform.forward):gaze;
                ok=m.PanelAction("recognize",ray);Searching=ok;searchUntil=Time.unscaledTime+20;
                message=ok?"":"相机尚未就绪，请稍后再试";if(ok)SetOpen(false);break;
            case "confirm":ok=m.PanelAction("save",default);Searching=false;message="";undoFrames.Clear();frameInput.Reset();if(ok)SetOpen(false);break;
            case "placeFrame":ok=m.PlaceFixedFrame(view!=null?new Ray(view.transform.position,view.transform.forward):gaze);message=ok?"":"头显定位中，请稍后重试";if(ok)BeginTools();break;
            case "adjustFrame":message="";ok=m.PanelAction("adjust",default);if(ok)BeginTools();break;
            case "cancelFrame":
                ok=m.PanelAction("cancel",default);
                if(m.PanelState=="preview")m.PanelAction("cancel",default);
                Searching=false;message="";undoFrames.Clear();frameInput.Reset();break;
            case "frameStep":adjustmentStep=adjustmentStep<.0005f?.001f:.0001f;frameInput.Reset();break;
            case "toolMove":case "toolRotate":case "toolScale":case "toolFollow":case "freezeView":
                AdjustmentTool=id=="toolRotate"?1:id=="toolScale"?2:id=="toolFollow"?3:0;
                if(AdjustmentTool==3)Remember(ResolvePortal()?.GetWorldCorners());
                ok=m.SetViewFollowing(AdjustmentTool==3,view.transform);frameInput.Reset();
                if(ok&&AdjustmentTool==3)SetOpen(false);break;
            case "undoFrame":m.SetViewFollowing(false,view.transform);AdjustmentTool=0;ok=m.RestoreFixedFrame(undoFrames[undoFrames.Count-1]);if(ok)undoFrames.RemoveAt(undoFrames.Count-1);frameInput.Reset();break;
            case "moveLeft":ok=m.MoveFixedFrame(Vector3.left,adjustmentStep*amount,true);break;
            case "moveRight":ok=m.MoveFixedFrame(Vector3.right,adjustmentStep*amount,true);break;
            case "moveUp":ok=m.MoveFixedFrame(Vector3.up,adjustmentStep*amount,true);break;
            case "moveDown":ok=m.MoveFixedFrame(Vector3.down,adjustmentStep*amount,true);break;
            case "moveNear":ok=m.MoveFixedFrame(Vector3.back,adjustmentStep*amount,true);break;
            case "moveFar":ok=m.MoveFixedFrame(Vector3.forward,adjustmentStep*amount,true);break;
            case "rotateLeft":ok=m.TransformFixedFrame(-RotationStep*amount,0,0);break;
            case "rotateRight":ok=m.TransformFixedFrame(RotationStep*amount,0,0);break;
            case "scaleLess":ok=m.ScaleFixedFrame(-ScaleStep);break;
            case "scaleMore":ok=m.ScaleFixedFrame(ScaleStep);break;
            case "landscape":ok=m.PanelAction("landscape",default);break;
            case "hingeSide":PhysicalDoorOcclusion.Instance.Settings.left=!PhysicalDoorOcclusion.Instance.Settings.left;PhysicalDoorOcclusion.Instance.Save();break;
            case "openingDirection":PhysicalDoorOcclusion.Instance.Settings.toward=!PhysicalDoorOcclusion.Instance.Settings.toward;PhysicalDoorOcclusion.Instance.Save();break;
        }
        if(ok&&geometry)Remember(previous);
        Debug.Log("[SimplePanel] action="+id+" accepted="+ok);Refresh();return ok;
    }
    float RotationStep=>adjustmentStep<.0005f?.1f:1;
    float ScaleStep=>adjustmentStep<.0005f?.001f:.005f;
    void BeginTools(){AdjustmentTool=0;adjustmentStep=.001f;undoFrames.Clear();frameInput.Reset();navigation.Reset();SetOpen(false);}
    void Remember(Vector3[] previous){if(previous==null)return;if(undoFrames.Count==60)undoFrames.RemoveAt(0);undoFrames.Add((Vector3[])previous.Clone());}
    public bool Back()
    {
        if(paused||!focused||DoorCornerMarker.Instance?.IsBusy==true)return false;
        if(DoorCornerMarker.Instance?.PanelCan("cancel")==true)
        {if(!Dispatch("cancelFrame",default))return false;Page=1;SetOpen(true);return true;}
        if(Searching){Searching=false;DoorAutoLocator.Instance?.CancelGuided();Page=1;SetOpen(true);return true;}
        if(!IsOpen){Page=1;SetOpen(true);}
        else if(Page!=1){Page=1;Refresh();}
        else SetOpen(false);
        return true;
    }
    public bool ProcessNavigation(PortalControllerInput.Hand left,PortalControllerInput.Hand right)
    {
        char action=navigation.Step(!paused&&focused,left,right);
        if(action=='B')return Back();
        if(action=='A'&&(IsOpen||Searching||DoorCornerMarker.Instance?.IsEditing==true))return Dispatch("confirm",default);
        if(DoorCornerMarker.Instance?.IsTuning!=true)return false;
        if(action=='X')return Dispatch(new[]{"toolMove","toolRotate","toolScale","toolFollow"}[(AdjustmentTool+1)%4],default);
        if(action=='Y')return Dispatch("frameStep",default);
        return false;
    }
    public char ProcessShortcuts(PortalControllerInput.Hand left)
    {
        var b=PicoDoorBleLink.Instance;char action=shortcuts.Step(!IsOpen&&!Searching&&DoorCornerMarker.Instance?.IsEditing!=true&&focused&&!paused&&left.tracked&&b?.MainDoorReady==true,left.primary,left.secondary);
        if(action!='\0'){bool ok=b.RequestMainDoor(action);if(!ok){message=action=='O'?b.OpenDoorProblem:b.MainDoorFeedback;shortcutNoticeUntil=Time.unscaledTime+4;}Debug.Log("[SimplePanel] button="+(action=='O'?"X":"Y")+" accepted="+ok);}
        return action;
    }
    public bool ProcessWindowDrag(bool tracked,bool trigger,bool useRight,string hover,Ray ray,float stickY,float dt)
    {
        if(IsDragging){if(paused||!focused||!tracked||useRight!=rightHand||!trigger){placement.CancelDrag();armed=false;wasTrigger=trigger;return true;}placement.Drag(ray,stickY,dt);wasTrigger=true;return true;}
        if(IsOpen&&tracked&&useRight==rightHand&&armed&&trigger&&!wasTrigger&&hover=="drag"&&PlaneHit(ray,panel,out _,out var hit)&&placement.BeginDrag(ray,hit)){armed=false;wasTrigger=true;return true;}return false;
    }
    public bool ProcessPointer(bool tracked,bool trigger,bool useRight,string hover,Ray gaze,float now)
    {
        if(paused||!focused||!tracked||useRight!=rightHand){armed=false;wasTrigger=trigger;pressed="";pointerRepeat.Reset();repeatTarget="";}
        rightHand=useRight;if(paused||!focused||!tracked)return false;
        if(!trigger){armed=true;repeatTarget="";pointerRepeat.Step(true,0,now);}
        bool acted=false;
        if(armed&&trigger&&!wasTrigger&&hover!="")
        {
            acted=Dispatch(hover,gaze);
            if(acted&&Repeatable(hover)){repeatTarget=hover;pointerRepeat.Step(true,1,now);}
        }
        else if(trigger&&repeatTarget!="")
        {
            if(hover!=repeatTarget||!Can(hover)){repeatTarget="";pointerRepeat.Reset();}
            else
            {
                int amount=pointerRepeat.Step(true,1,now,hover.StartsWith("rotate")?5:10);
                if(amount>0)acted=DispatchStep(hover,gaze,amount);
            }
        }
        wasTrigger=trigger;return acted;
    }
    static bool Repeatable(string id)=>id=="moveLeft"||id=="moveRight"||id=="moveUp"||id=="moveDown"||id=="moveNear"||id=="moveFar"||id=="rotateLeft"||id=="rotateRight";
    public bool ProcessFrameInput(PortalControllerInput.Hand left,PortalControllerInput.Hand right,bool pointerBusy,float now)
    {
        var marker=DoorCornerMarker.Instance;
        if(AdjustmentTool==3){frameInput.Reset();return false;}
        var delta=frameInput.Step(marker?.IsTuning==true&&!paused&&focused,left,right,pointerBusy,now,AdjustmentTool);
        if(delta==Vector3.zero)return false;
        var previous=ResolvePortal()?.GetWorldCorners();
        bool changed=false;
        if(AdjustmentTool==0)changed=marker.MoveFixedFrame(delta,adjustmentStep,true);
        else if(AdjustmentTool==1)changed=marker.TransformFixedFrame(delta.z*RotationStep,0,0);
        else changed=marker.ScaleFixedFrame(delta.z*ScaleStep);
        if(changed)Remember(previous);
        return changed;
    }
    void Update()
    {
        if(!initialized){Initialize(Camera.main);if(!initialized)return;}if(paused||!focused){pointer.enabled=false;return;}
        var left=PortalControllerInput.Read(false);var right=PortalControllerInput.Read(true);
        if(Application.isEditor||PortalWorldTracking.HeadPoseValid)DoorCornerMarker.Instance?.UpdateViewFollowing(view.transform);
        ProcessShortcuts(right.tracked&&(right.primary||right.secondary)?default:left);
        bool navigated=ProcessNavigation(left,right);
        if(!navigated)ProcessFrameInput(left,right,IsDragging,Time.unscaledTime);
        var m=DoorCornerMarker.Instance;
        if(Searching&&m!=null)
        {
            if(m.PanelState=="preview"){Searching=false;SetOpen(true);}
            else if(Time.unscaledTime>searchUntil){if(m.PanelCan("cancel"))m.PanelAction("cancel",default);Searching=false;message="未找到稳定门轮廓，请靠近并停稳重试";SetOpen(true);}
        }
        bool useRight=rightHand;
        if(!IsDragging){string rh=right.tracked?Hit(PortalControllerInput.AimRay(right),out _):"",lh=left.tracked?Hit(PortalControllerInput.AimRay(left),out _):"";if(rh!=""&&lh=="")useRight=true;else if(lh!=""&&rh=="")useRight=false;else if(!(useRight?right.tracked:left.tracked))useRight=!useRight;}
        var hand=useRight?right:left;var ray=PortalControllerInput.AimRay(hand);string hover=hand.tracked?Hit(ray,out _):"";
        pointer.enabled=hand.tracked&&(IsOpen||hover=="toggle");if(pointer.enabled){Hit(ray,out var p);pointer.SetPosition(0,ray.origin);pointer.SetPosition(1,p);}
        if(navigated){armed=false;wasTrigger=hand.trigger;}
        else if(!ProcessWindowDrag(hand.tracked,hand.trigger,useRight,hover,ray,hand.stick.y,Time.unscaledDeltaTime)&&ProcessPointer(hand.tracked,hand.trigger,useRight,hover,ray,Time.unscaledTime))PortalControllerInput.Pulse(useRight);
        if(IsOpen)
        {
            PaintControls(hover);
            if(Time.unscaledTime>=nextRefresh){nextRefresh=Time.unscaledTime+.15f;Refresh();}
        }
        else if(Time.unscaledTime>=nextRefresh)
        {
            nextRefresh=Time.unscaledTime+.15f;
            RefreshHintOnly();
        }
        if(Time.unscaledTime>=nextRecord)
        {
            nextRecord=Time.unscaledTime+2;
            var ble=PicoDoorBleLink.Instance;
            WriteStatusAsync("dualPositioning=True panel="+IsOpen+" page="+Page+" calibrating="+Calibrating+" searching="+Searching+" ble="+(ble?.Status??"missing")+" door="+(m?.PanelState??"missing")+" focused="+focused+" fixedSeconds=10"+(ble?.DoorDebugState??""));
        }
    }
    void WriteStatusAsync(string content)
    {
        string path=statusLogPath;
        if(string.IsNullOrEmpty(path))return;
        lock(statusWriteLock)
        {
            if(statusWriteInFlight)return;
            statusWriteInFlight=true;
        }
        Task.Run(()=>
        {
            try{File.WriteAllText(path,content);}
            catch(IOException){}
            catch(UnauthorizedAccessException){}
            finally{lock(statusWriteLock){statusWriteInFlight=false;}}
        });
    }
    string ComputeHintText(DoorCornerMarker m)
    {
        if(m?.IsTuning==true)return TuningHintActions[AdjustmentTool]+"\nA 锁定 · B 取消返回 · "+TuningHintNext[AdjustmentTool]+" · Y 精调";
        if(Searching)return "正在寻找门框，请保持稳定\nB 取消识别并返回设置";
        if(Time.unscaledTime<shortcutNoticeUntil)return message+"\nB 设置";
        return "X 开门 · Y 回零\nB 打开设置";
    }
    void RefreshHintOnly()
    {
        if(!initialized)return;
        var m=DoorCornerMarker.Instance;
        Calibrating=m?.IsTuning==true;
        if(hintRoot!=null&&hintRoot.gameObject.activeSelf!=!IsOpen)hintRoot.gameObject.SetActive(!IsOpen);
        string next=ComputeHintText(m);
        if(hint!=null&&next!=lastHintText){lastHintText=next;hint.text=next;}
    }
    public void Refresh()
    {
        if(!initialized)return;var b=PicoDoorBleLink.Instance;var m=DoorCornerMarker.Instance;
        connection.text=b?.MainDoorReady==true?"已连接":b?.Status=="connecting"||b?.Status=="scanning"?"连接中":"未连接";
        bool timed=b!=null&&b.IsServo&&(!b.Servo.HasPositionFeedback||b.Servo.LastMotionUnverified);
        float available=b!=null&&b.IsServo&&b.HasDoorZero?Mathf.Min(100,b.AvailableOpenDegrees):100;
        angleValue.text=timed?"待恢复":"100°";speedValue.text=timed?"—":"10°/秒";
        baseline.text=timed?"点“恢复角度”继续":b!=null&&b.IsServo&&b.Servo.Ready&&!b.HasDoorZero?(b.Servo.ZeroUncalibratedNearLimit?"门当前接近开位，请关门后点“当前位置设零”":"尚未设零位，请关门后点“当前位置设零”"):b!=null&&b.IsServo&&b.HasDoorZero&&b.Servo.ZeroProvisional?(available<99.9f?"临时零位（可转约 "+available.ToString("0.#")+"°），开门后自动保存":"已自动识别零位（开门时保存）"):available<99.9f?"检测到的可转范围小于100°，请检查关门零位":"零位已保存";
        motion.text=Feedback;
        bool leaf=DoorAutoLocator.Instance?.useLeafReference??true;
        vision.text=m?.PanelState=="preview"?(leaf?"核对门板四边，点确定固定参考面":"核对门洞内沿，点击确定固定位置"):m?.IsBrowsing==true?(DoorVisualVerification.Instance?.Summary??"位置已固定 · 等待画面核验"):Searching?DoorVisionDiagnostics.Explain(diagnostics.Latest.gate,leaf):(leaf?"看向三倍门板，点击一键识别":"看向门洞，点击一键识别");
        if(!string.IsNullOrEmpty(message)&&message.StartsWith("未找到"))vision.text=message;
        Calibrating=m?.IsTuning==true;motorRoot.gameObject.SetActive(Page==0);positionRoot.gameObject.SetActive(Page==1);
        LayoutPositionPage(m?.IsTuning==true,m?.IsBrowsing==true);
        foreach(var c in controls)
        {
            bool active=(c.rect.page<0||c.rect.page==Page)&&Visible(c.rect.id);c.background.gameObject.SetActive(active);c.label.gameObject.SetActive(active);
            if(c.rect.id=="motorTest")c.label.text=b?.Motor?.Testing==true?"停止测试":"测试 ±10°";
            if(c.rect.id=="forceOpen")c.label.text=timed?"恢复角度":"重新开门";
            if(c.rect.id=="frameStep")c.label.text=(adjustmentStep<.0005f?"精调":"普通")+" "+(AdjustmentTool==0?(adjustmentStep*1000).ToString("0.#")+" mm":AdjustmentTool==1?RotationStep.ToString("0.#")+"°":(ScaleStep*100).ToString("0.#")+"%")+"  Y";
            if(c.rect.id=="toolMove"||c.rect.id=="toolRotate"||c.rect.id=="toolScale"||c.rect.id=="toolFollow")
            {int tool=c.rect.id=="toolMove"?0:c.rect.id=="toolRotate"?1:c.rect.id=="toolScale"?2:3;c.label.text=new[]{"移动","旋转","缩放","随视线"}[tool]+(AdjustmentTool==tool?"  X":"");}
            if(c.rect.id=="back")c.label.text=m?.IsEditing==true||Searching?"取消返回 B":IsOpen&&Page==1?"返回场景 B":"返回 B";
            if(c.rect.id=="hingeSide")c.label.text="铰链："+(PhysicalDoorOcclusion.Instance?.Settings.left==false?"右侧":"左侧");
            if(c.rect.id=="openingDirection")c.label.text="开向："+(PhysicalDoorOcclusion.Instance?.Settings.toward==false?"朝外":"朝自己");
        }
        bool placed=m?.PlacementTrackingValid==true;
        toolHelp.text=m?.IsTuning==true?new[]{"左摇杆：左右 / 上下　右摇杆：前后 · 按住加速","右摇杆：左右转向 · 点按微调，按住加速","右摇杆：上下缩放","随视线摆放 · A 固定 · X 停下微调"}[AdjustmentTool]:"";
        frameState.text=m?.IsBusy==true?"保存中…":m?.IsTuning==true?"调整中":m?.PanelState=="saved"?"已锁定":m?.PanelState=="session"?"已锁定 · 重启后需重新放置":m?.PanelState=="preview"?"待确认":Searching?"识别中…":"待放置";
        if(m?.IsBrowsing==true&&!placed)frameState.text="跟踪丢失";
        if(!string.IsNullOrEmpty(message)&&message.StartsWith("未找到"))frameState.text=message;
        var portal=ResolvePortal();
        frameSize.text=m?.IsTuning==true&&AdjustmentTool==2&&portal!=null?"对齐参照 "+(portal.portalWidth*1000).ToString("0.0")+" × "+(portal.portalHeight*1000).ToString("0.0")+" mm":"";
        var evidence=DoorVisualVerification.Instance?.Evidence;float now=Time.unscaledTime;
        visionAngle.text="画面识别："+DoorDualReadout.Vision(evidence,placed,now);
        receivedAngle.text="主控回传："+DoorDualReadout.Received(evidence,placed,b?.IsServo==true&&b.Servo.PositionFresh(now,1.2f)&&!b.Servo.LastMotionUnverified,(b!=null&&b.IsServo&&b.Servo.HasSessionZero)?b.Servo.CalibratedOpenDegrees:float.NaN,now);
        agreement.text=DoorDualReadout.Agreement(evidence,placed,now);

        PaintControls("");

        var samples=b?.Servo.Samples;bool fresh=b?.Servo.PositionFresh(Time.unscaledTime,1.2f)==true;
        curve.positionCount=fresh?(samples?.Count??0):0;
        float range=10,duration=10,start=samples!=null&&samples.Count>0?samples[0].time:0;
        if(samples!=null&&samples.Count>0){duration=Mathf.Max(10,samples[samples.Count-1].time-start);foreach(var s in samples)range=Mathf.Max(range,Mathf.Ceil(Mathf.Abs(s.angle)/10)*10);}
        for(int i=0;i<curve.positionCount;i++){var s=samples[i];curve.SetPosition(i,Pixel(100+(s.time-start)/duration*730,716-ChartSignedRatio(s.angle,range)*36,-.007f));}
        chartTop.text="+"+range.ToString("0")+"°";chartBottom.text="−"+range.ToString("0")+"°";chartEnd.text=duration.ToString("0")+" 秒";
        chartValue.text=b?.Servo.LastMotionUnverified==true?"连续模式：角度未验证":!fresh?"暂无实时位置反馈":samples==null||samples.Count==0?"等待转动后记录":"当前 "+b.Servo.FeedbackAngle.ToString("+0.0;-0.0;0.0")+"° · 主控读数换算";
        hintRoot.gameObject.SetActive(!IsOpen);
        string hintText=ComputeHintText(m);
        if(hintText!=lastHintText){lastHintText=hintText;hint.text=hintText;}
    }
    public string Feedback
    {
        get
        {
            var b=PicoDoorBleLink.Instance;
            if(b!=null&&!b.MainDoorReady)return PicoDoorBleLink.ConnectionProblem(string.IsNullOrEmpty(b.LastConnectionError)?b.Status:b.LastConnectionError);
            if(b!=null&&(b.LastDoorRequest!='\0'||b.IsServo&&(!b.Servo.HasPositionFeedback||b.Servo.Status=="position_restored"||b.Servo.Status=="restoring_position")))return b.MainDoorFeedback;
            if(!string.IsNullOrEmpty(message))return message;
            if(b?.Motor!=null&&(b.Motor.Testing||b.Motor.Result!="idle"))return b.Motor.Message;
            return IsOpen?"":"X 开门 · Y 回零 · B 设置";
        }
    }
    public static float ChartSignedRatio(float angle,float range)=>Mathf.Clamp(angle/Mathf.Max(1,range),-1,1);
    public bool Visible(string id)
    {
        var marker=DoorCornerMarker.Instance;bool tuning=marker?.IsTuning==true;
        if(id=="placeFrame"||id=="recognize"||id=="adjustFrame")return !tuning;
        if(id.StartsWith("tool")||id=="frameStep"||id=="undoFrame")return tuning;
        if(id.StartsWith("move"))return tuning&&AdjustmentTool==0;
        if(id.StartsWith("rotate"))return tuning&&AdjustmentTool==1;
        if(id=="scaleLess"||id=="scaleMore")return tuning&&AdjustmentTool==2;
        if(id=="freezeView")return tuning&&AdjustmentTool==3;
        if(id=="confirm"||id=="cancelFrame")return marker?.IsEditing==true||Searching;
        if(id=="landscape")return marker?.IsBrowsing==true;
        if(id=="hingeSide"||id=="openingDirection")return !tuning;
        return true;
    }
    void PaintControls(string hover)
    {
        foreach(var c in controls)
        {
            bool selected=(c.rect.id=="tabFrame"&&Page==1)||(c.rect.id=="tabMotor"&&Page==0)||(c.rect.id=="toolMove"&&AdjustmentTool==0)||(c.rect.id=="toolRotate"&&AdjustmentTool==1)||(c.rect.id=="toolScale"&&AdjustmentTool==2);
            bool enabled=Can(c.rect.id),action=c.rect.id=="openDoor"||c.rect.id=="closeDoor"||c.rect.id=="forceOpen"||c.rect.id=="stopDoor";
            c.background.sharedMaterial.color=!enabled?new Color(.88f,.89f,.90f):c.rect.id=="stopDoor"?new Color(.72f,.17f,.17f):selected||action?new Color(.16f,.36f,.48f):hover==c.rect.id?new Color(.85f,.90f,.97f):Color.white;
            c.label.color=enabled&&(selected||action)?Color.white:enabled?new Color(.06f,.13f,.22f):new Color(.51f,.54f,.58f);
        }
    }
    void OnApplicationPause(bool value){paused=value;shortcuts.Reset();frameInput.Reset();pointerRepeat.Reset();repeatTarget="";navigation.Reset();placement?.CancelDrag();armed=false;wasTrigger=true;}
    void OnApplicationFocus(bool value){focused=value;shortcuts.Reset();frameInput.Reset();pointerRepeat.Reset();repeatTarget="";navigation.Reset();placement?.CancelDrag();armed=false;wasTrigger=true;}
    void OnDestroy()
    {
        if(Instance==this)Instance=null;
        if(hud!=null)Remove(hud.gameObject);
        if(hintRoot!=null)Remove(hintRoot.gameObject);
        if(pointer!=null)Remove(pointer.gameObject);
        for(int i=0;i<ownedMaterials.Count;i++)
        {
            var mat=ownedMaterials[i];
            if(mat!=null)Remove(mat);
        }
        ownedMaterials.Clear();
    }
}
