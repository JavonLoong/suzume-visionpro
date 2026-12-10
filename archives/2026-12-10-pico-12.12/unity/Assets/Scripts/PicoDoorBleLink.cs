using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

public sealed class PicoDoorBleLink : MonoBehaviour
{
    public static PicoDoorBleLink Instance { get; private set; }
    public static bool Active => Instance!=null;
    public string Status { get; private set; } = "disconnected";
    public readonly ServoDeskProtocol Servo=new ServoDeskProtocol();
    public DoorMotorControls Motor {get;private set;}
    public bool IsServo {get;private set;}
    public string DeviceAddress {get;private set;}="";
    const string LastBoardKey="SuzumePortal.LastVerifiedBoard.V1";
    public string LastConnectionError {get;private set;}="";
    bool scanFallback,attemptedDirect;
    float nextDiagnosticSample;
    const int MaxLogQueue=128;
    readonly object logLock=new object();
    readonly Queue<string> logQueue=new Queue<string>();
    bool logWorkerRunning;
    string controlLogPath;
    void RecordControl(string entry)
    {
        if(Application.isEditor||string.IsNullOrEmpty(controlLogPath))return;
        string line=DateTime.UtcNow.ToString("O")+" "+entry+"\n";
        bool startWorker;
        lock(logLock)
        {
            while(logQueue.Count>=MaxLogQueue)logQueue.Dequeue();
            logQueue.Enqueue(line);
            startWorker=!logWorkerRunning;
            if(startWorker)logWorkerRunning=true;
        }
        if(startWorker)
        {
            string path=controlLogPath;
            Task.Run(()=>DrainControlLog(path));
        }
    }
    void DrainControlLog(string path)
    {
        try
        {
            while(true)
            {
                string batch;
                lock(logLock)
                {
                    if(logQueue.Count==0){logWorkerRunning=false;return;}
                    var sb=new StringBuilder();
                    while(logQueue.Count>0)sb.Append(logQueue.Dequeue());
                    batch=sb.ToString();
                }
                try
                {
                    if(File.Exists(path)&&new FileInfo(path).Length>1048576){File.Copy(path,path+".previous",true);File.WriteAllText(path,"");}
                    File.AppendAllText(path,batch);
                }
                catch(IOException){}
                catch(UnauthorizedAccessException){}
            }
        }
        catch
        {
            lock(logLock){logWorkerRunning=false;}
        }
    }
    public static string ConnectionProblem(string reason)
    {
        if(reason=="scan_timeout")return "未搜索到主控，请检查主控供电或是否被电脑占用";
        if(reason=="connect_timeout")return "主控连接超时，正在重试";
        if(reason=="bluetooth_off")return "头显蓝牙未开启";
        if(reason=="permission")return "请允许蓝牙权限";
        if(reason=="connecting")return "正在连接主控";
        if(reason=="scanning")return "正在搜索主控";
        if(reason=="paused")return "应用已暂停，回到应用后自动重连";
        if(reason.StartsWith("disconnected"))return "蓝牙连接中断，正在重连";
        return string.IsNullOrEmpty(reason)?"正在连接主控":"主控通信中断，正在重连（"+reason+"）";
    }
    const int MaxWriteQueue=8;
    readonly Queue<string> writeQueue=new Queue<string>();
    int activeSessionId;
    public bool CanAct => !IsServo && protocol.CanAct && !writeInFlight && foreground && !paused;
    public bool CanServoStart=>IsServo&&Servo.CanStart&&Servo.TelemetryFresh(Time.unscaledTime)&&foreground&&!paused;
    public bool MainDoorReady=>foreground&&!paused&&(IsServo?Servo.TelemetryFresh(Time.unscaledTime):CanAct);
    public char LastDoorRequest {get;private set;}
    bool closeQueued,forceQueued;float closeQueueDeadline;
    public string DoorActionMessage {get;private set;}="";
    public void ClearDoorFeedback(){LastDoorRequest='\0';DoorActionMessage="";}
    public float AvailableOpenDegrees=>IsServo?ServoDeskProtocol.AvailableOpenDegrees(Servo.Mode,Servo.ZeroPosition,DoorMotionSettings.Clockwise):DoorMotionSettings.Angle;
    public string OpenDoorProblem
    {
        get
        {
            if(!MainDoorReady)return "主控未就绪，请检查连接";
            if(IsServo&&!Servo.HasPositionFeedback)return "请点“恢复角度”，恢复后再开门";
            if(IsServo&&!Servo.HasSessionZero)return Servo.ZeroUncalibratedNearLimit?"门当前接近开位，请关门后点“当前位置设零”":"请关门后点“设零位”，再开门";
            if(IsServo&&Servo.Busy)return "正在执行动作；可点保底开门重新开始，或回零";
            return "";
        }
    }
    public string MainDoorFeedback
    {
        get
        {
            if(Servo.Status=="restoring_position")return "正在恢复角度控制…";
            if(Servo.Status=="position_restored")return "角度控制已恢复";
            if(IsServo&&Servo.Ready&&!Servo.HasPositionFeedback)return "请点“恢复角度”，恢复后再开门";
            if(LastDoorRequest=='\0')return "";
            if(Servo.Status=="range")return "已到当前行程边界，可回零";
            if(Servo.Status=="limited")return "已到当前行程上限，未达到 100°";
            if(Servo.Status=="stopped")return "已发送停止，可重新操作";
            if(Servo.LastMotionUnverified)return Servo.Busy?"连续转动保底 · 到时自动停止\n此模式不回真实角度":"保底动作已停止 · 角度未验证\n返回零位只能按累计时间反转";
            if(Servo.Status=="nomotion")return "未检测到转动，已发送停止";
            if(Servo.Status=="stalled")return "检测到受阻停转，已发送停止（偏差约 "+Servo.Difference.ToString("0.0")+"°）";
            if(Servo.Status=="missed")return Math.Abs(Servo.FeedbackAngle)<.5f?"未检测到转动，已发送停止":"已发送停止，与目标还差约 "+Servo.Difference.ToString("0.0")+"°";
            if(Servo.Status=="opened")return "已收到开门到位反馈";
            if(Servo.Status=="closed")return "已收到返回本次零位的反馈";
            return DoorActionMessage;
        }
    }
    public string DoorDebugState
    {get{return " mode="+Servo.Mode+" position="+Servo.Position+" sessionZero="+Servo.ZeroPosition+" hasZero="+HasDoorZero+" provisional="+Servo.ZeroProvisional+" nearLimit="+Servo.ZeroUncalibratedNearLimit+" angleFeedback="+Servo.HasPositionFeedback+" unverified="+Servo.LastMotionUnverified+" timedOffsetSeconds="+Servo.TimedOffsetSeconds+" busy="+Servo.Busy+" ready="+MainDoorReady+" canStart="+Servo.CanStart+" status="+Servo.Status+" limited="+Servo.RangeLimited+" available="+AvailableOpenDegrees+" stale="+Servo.StaleReplyCount+" session="+activeSessionId+" closeQueued="+closeQueued+" forceQueued="+forceQueued;}}
    public bool RequestMainDoor(char command)
    {
        if(command!='O'&&command!='C')return false;
        LastDoorRequest=command;
        if(Motor!=null&&Motor.Testing){if(command=='C'){Motor.Cancel();forceQueued=false;closeQueued=true;closeQueueDeadline=Time.unscaledTime+4;DoorActionMessage="停止小幅度测试后回零";return true;}return false;}
        if(!IsServo)return RequestFromPanel(command);
        if(!MainDoorReady){DoorActionMessage="主控未就绪，请检查连接";return false;}
        if(!Servo.HasPositionFeedback){DoorActionMessage=OpenDoorProblem;return false;}
        if(Servo.Busy){if(command=='C'){StopServo();forceQueued=false;closeQueued=true;closeQueueDeadline=Time.unscaledTime+4;DoorActionMessage="正在停止当前动作，随后回零";return true;}DoorActionMessage="舵机正在执行动作，请先停止或等待";return false;}
        closeQueued=forceQueued=false;
        if(command=='O'&&Servo.HasSessionZero&&Servo.ZeroProvisional)SaveDoorZero();
        bool ok=Servo.StartDoor(command=='O',Servo.ZeroPosition,Time.unscaledTime,DoorMotionSettings.Angle,DoorMotionSettings.Clockwise);
        DoorActionMessage=ok?(command=='O'?"正在开门：逆时针 "+Mathf.Min(100,AvailableOpenDegrees).ToString("0.#")+"° / 10 秒":"正在返回本次零位"):OpenDoorProblem;
        Debug.Log("[DoorMain] command="+command+" accepted="+ok+DoorDebugState);
        Status=Servo.Status;return ok;
    }
    public bool RequestForceOpen()
    {
        if(!MainDoorReady)return false;
        if(!IsServo)return RequestFromPanel('O');
        if(!Servo.HasPositionFeedback){DoorActionMessage=OpenDoorProblem;return false;}
        LastDoorRequest='F';
        bool stoppedByCancel = false;
        if (Motor?.Testing == true) { Motor.Cancel(); stoppedByCancel = true; }
        if (Servo.Busy) { if (!stoppedByCancel) Servo.Stop(Time.unscaledTime); forceQueued = true; closeQueued = false; closeQueueDeadline = Time.unscaledTime + 4; DoorActionMessage = "停止当前动作后，从当前位置逆时针开门"; return true; }
        forceQueued=closeQueued=false;
        bool ok=Servo.StartForceOpen(Time.unscaledTime);DoorActionMessage=ok?"保底开门：从当前位置逆时针转动":"主控尚未就绪";
        Debug.Log("[DoorForce] accepted="+ok+DoorDebugState);return ok;
    }
    public bool StartServo(bool clockwise,int method,double angle,double speed,double seconds)=>CanServoStart&&Servo.Start(clockwise,method,angle,speed,seconds,Time.unscaledTime);
    public void StopServo(){if(IsServo)Servo.Stop(Time.unscaledTime);}
    public bool RestoreAngleControl()
    {
        if(!MainDoorReady||!IsServo)return false;
        closeQueued=forceQueued=false;ClearDoorFeedback();
        bool accepted=Servo.RestorePositionControl(Time.unscaledTime);
        Debug.Log("[DoorRecovery] accepted="+accepted+DoorDebugState);return accepted;
    }
    public void StopAllDoorMotion()
    {
        closeQueued=forceQueued=false;
        bool testing=Motor?.Testing==true;
        if(testing)Motor.Cancel();else if(IsServo)Servo.Stop(Time.unscaledTime,"stopped");
        LastDoorRequest='S';DoorActionMessage="已发送停止，可重新操作";
        Debug.Log("[DoorStop]"+DoorDebugState);
    }
    public bool HasDoorZero
    {
        get{return Servo.HasSessionZero;}
    }
    public void SaveDoorZero()
    {
        if(!IsServo||!Servo.HasSessionZero)return;
        string board=DeviceAddress;
        if(string.IsNullOrEmpty(board))board=PhysicalDoorOcclusion.Instance?.Settings.address??"";
        if(string.IsNullOrEmpty(board))return;
        PlayerPrefs.SetInt(ZeroPreferenceKey(board,Servo.Mode),Servo.ZeroPosition);
        PlayerPrefs.Save();
        Servo.ConfirmSessionZero();
    }
    static string ZeroPreferenceKey(string board,int mode)=>"SuzumePortal.MainDoor.Zero.V1."+board.ToUpperInvariant()+"."+mode;
    void RestoreSavedDoorZero(float now)
    {
        if(!IsServo||!Servo.Ready||!Servo.HasPositionFeedback||!Servo.TelemetryFresh(now)||Servo.HasSessionZero)return;
        string board=DeviceAddress;
        if(string.IsNullOrEmpty(board))board=PhysicalDoorOcclusion.Instance?.Settings.address??"";
        if(string.IsNullOrEmpty(board))return;
        int stored=PlayerPrefs.GetInt(ZeroPreferenceKey(board,Servo.Mode),-1);
        if(stored>=500&&stored<=2500&&ServoDeskProtocol.AvailableOpenDegrees(Servo.Mode,stored,DoorMotionSettings.Clockwise)>=60f)Servo.RestoreSessionZero(stored,now);
    }
    public string GuidePage => IsServo&&Servo.Ready ? (Servo.Busy?"ble_servo_moving":!HasDoorZero?"ble_servo_uncal":Servo.Status=="range"?"ble_servo_range":"ble_servo_ready") : "ble_"+DisplayStatus(Status);
    bool panelDisconnected;
    public void DisconnectFromPanel(){panelDisconnected=true;Close();Status="disconnected";}
    public void ReconnectFromPanel() { if(paused||!foreground)return;panelDisconnected=false;Close();LastConnectionError="";retryAt=Time.unscaledTime+0.65f;permissionRequested=false;Status="connecting"; }
    public bool RequestFromPanel(char command)
    {
        if(!CanAct||(command!='O'&&command!='C'))return false;
        protocol.Request(command,Time.unscaledTime);Status=protocol.Status;return true;
    }
    readonly DoorBleProtocol protocol=new DoorBleProtocol(true,true);
    readonly DoorBleButtonGate buttons=new DoorBleButtonGate();
    bool foreground=true,paused,started,writeInFlight,permissionRequested,focusLostPending;
    float retryAt,writeDeadline,focusLostSince;
    const float FocusCloseDelaySeconds=2.0f;
    string address="",lastLogged="";
    string PreferredAddress()
    {
        if(!string.IsNullOrEmpty(address))return address;
        if(scanFallback)return "";
        var saved=PlayerPrefs.GetString(LastBoardKey,"");
        if(string.IsNullOrEmpty(saved))saved=PhysicalDoorOcclusion.Instance?.Settings.address??"";
        return System.Text.RegularExpressions.Regex.IsMatch(saved,@"\A[0-9A-Fa-f]{2}(:[0-9A-Fa-f]{2}){5}\z")?saved:"";
    }
    void RememberVerifiedBoard()
    {
        if(!MainDoorReady||string.IsNullOrEmpty(DeviceAddress))return;
        if(PlayerPrefs.GetString(LastBoardKey,"")!=DeviceAddress){PlayerPrefs.SetString(LastBoardKey,DeviceAddress);PlayerPrefs.Save();}
        scanFallback=false;LastConnectionError="";
    }
#if UNITY_ANDROID && !UNITY_EDITOR
    AndroidJavaObject client;
#endif
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        // Independent trial package; formal and old applications keep their existing controls.
        if(!Application.isEditor && Application.platform==RuntimePlatform.Android && (Application.identifier=="com.suzume.portal.bletrial"||Application.identifier=="com.suzume.portal.dec1210"||Application.identifier=="com.suzume.portal.dec1212"||Application.identifier=="com.suzume.portal.fix1212"))
            new GameObject("PhysicalDoorBle").AddComponent<PicoDoorBleLink>();
    }
    void Awake()
    {
        Instance=this;controlLogPath=Path.Combine(Application.persistentDataPath,"door-control.log");protocol.Transmit+=Transmit;Servo.Transmit+=Transmit;
        Motor=gameObject.AddComponent<DoorMotorControls>();Motor.Initialize(this);
#if UNITY_ANDROID && !UNITY_EDITOR
        using(var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using(var activity=unity.GetStatic<AndroidJavaObject>("currentActivity"))
        using(var intent=activity.Call<AndroidJavaObject>("getIntent"))
        {
            // Explicit bench-only address. No board address is compiled into the APK.
            address=intent.Call<string>("getStringExtra","com.suzume.door.BOARD_ADDRESS")??"";
            client=new AndroidJavaObject("com.suzume.door.DoorBleClient",activity);
        }
#endif
    }
    bool PermissionsReady()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        int sdk;using(var version=new AndroidJavaClass("android.os.Build$VERSION"))sdk=version.GetStatic<int>("SDK_INT");
        string[] required=sdk>=31?new[]{"android.permission.BLUETOOTH_SCAN","android.permission.BLUETOOTH_CONNECT"}:new[]{Permission.FineLocation};
        bool granted=true;foreach(var p in required)granted&=Permission.HasUserAuthorizedPermission(p);
        if(!granted&&!permissionRequested){permissionRequested=true;Permission.RequestUserPermissions(required);}
        return granted;
#else
        return false;
#endif
    }
    void Update()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if(focusLostPending&&!foreground)
        {
            if(Time.unscaledTime-focusLostSince>=FocusCloseDelaySeconds)
            {
                focusLostPending=false;Close();Status="paused";return;
            }
        }
        if(client==null||paused||panelDisconnected)return;
        if(!foreground&&!started)return;
        if(foreground&&!PermissionsReady()){Status="permission";return;}
        if(foreground&&!started&&Time.unscaledTime>=retryAt){var preferred=PreferredAddress();attemptedDirect=!string.IsNullOrEmpty(preferred);started=true;Status="connecting";activeSessionId=client.Call<int>("start",preferred);}
        for(int i=0;i<32;i++)
        {
            string ev=client.Call<string>("poll");if(string.IsNullOrEmpty(ev))break;
            int first=ev.IndexOf('|');if(first<=0)continue;
            if(!int.TryParse(ev.Substring(0,first),out int evSession)||evSession!=activeSessionId)continue;
            int second=ev.IndexOf('|',first+1);if(second<0)continue;
            string kind=ev.Substring(first+1,second-first-1),value=ev.Substring(second+1);
            if(kind=="ready"){IsServo=value=="servo";if(IsServo)Servo.Connected(Time.unscaledTime);else protocol.Connected(Time.unscaledTime);Status=IsServo?Servo.Status:protocol.Status;}
            else if(kind=="written"){writeInFlight=false;if(writeQueue.Count>0){Transmit(writeQueue.Dequeue());}}
            else if(kind=="data")
            {
                float now=Time.unscaledTime;
                var fields=value.Trim().Split('|');
                bool routinePosition=fields.Length==3&&fields[1]=="OK"&&int.TryParse(fields[2],out int pos)&&pos>=500&&pos<=2500;
                if(!routinePosition)Debug.Log("[DoorBLE] RX "+value.TrimEnd('\n'));
                if(!routinePosition||now>=nextDiagnosticSample)
                {RecordControl("RX "+value.Trim());nextDiagnosticSample=now+1;}
                if(IsServo)
                {
                    Servo.Feed(value,now);
                    if(Servo.Ready)
                    {
                        RestoreSavedDoorZero(now);
                        if(!Servo.HasSessionZero)Servo.TryAutoAdoptZeroIfSafe(now,60f,DoorMotionSettings.Clockwise);
                    }
                }
                else protocol.Feed(value,now);
                Status=IsServo?Servo.Status:protocol.Status;
            }
            else if(kind=="device")DeviceAddress=value;
            else if(kind=="state")Status=value;
            else if(kind=="error") { Fail(value);break; }
        }
        if(writeInFlight&&Time.unscaledTime>=writeDeadline){Fail("write_timeout");return;}
        if(IsServo){Servo.Tick(Time.unscaledTime);Status=Servo.Status;if(Servo.Fault)Fail("servo_error");}
        else {protocol.Tick(Time.unscaledTime);if(protocol.State==DoorBleProtocol.Phase.Fault)Fail(protocol.Status);}
        RememberVerifiedBoard();
        if(Status!=lastLogged){Debug.Log("[DoorBLE] status="+Status);RecordControl("STATE "+Status+DoorDebugState);lastLogged=Status;}
#endif
    }
    public void PumpQueuedClose(float now)
    {
        if(!closeQueued&&!forceQueued)return;
        if(!foreground||paused||!IsServo||!Servo.Ready||Servo.Fault||now>closeQueueDeadline){closeQueued=forceQueued=false;return;}
        if(!Servo.Busy){bool force=forceQueued;closeQueued=forceQueued=false;if(force)RequestForceOpen();else RequestMainDoor('C');}
    }
    void LateUpdate()
    {
        PumpQueuedClose(Time.unscaledTime);
        var right=PortalControllerInput.Read(true);
        bool eligible=right.tracked&&MainDoorReady;
        ProcessMainButtons(eligible,right.primary,right.secondary);
    }
    public void ProcessMainButtons(bool eligible,bool primary,bool secondary)
    {
        char command=buttons.Step(eligible&&MainDoorReady&&!PortalSettingsPanel.OwnsInput&&DoorCornerMarker.Instance?.IsTuning!=true,primary,secondary);
        if(command=='O')RequestMainDoor('O');else if(command=='C')RequestMainDoor('C');
    }
    void Transmit(string command)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if(client==null||activeSessionId<=0)return;
        if(writeInFlight)
        {
            if(command.EndsWith("|S\n")){writeQueue.Clear();writeQueue.Enqueue(command);return;}
            if(writeQueue.Count<MaxWriteQueue){writeQueue.Enqueue(command);return;}
            writeQueue.Clear();
            if(IsServo)Servo.TransportError();else protocol.TransportError("write_overflow");
            return;
        }
        writeInFlight=true;writeDeadline=Time.unscaledTime+3f;
        if(!client.Call<bool>("send",activeSessionId,command)){if(IsServo)Servo.TransportError();else protocol.TransportError("write_rejected");writeInFlight=false;}
        else if(!command.EndsWith("|Q\n")){Debug.Log("[DoorBLE] TX "+command.TrimEnd('\n'));RecordControl("TX "+command.Trim());}
#endif
    }
    void Fail(string reason)
    {
        Close();LastConnectionError=reason;scanFallback=attemptedDirect;Status=reason;retryAt=Time.unscaledTime+5f;
        // UNCAl/READ/protocol errors still reconnect with Q only, never replay O or C.
        Debug.LogWarning("[DoorBLE] "+reason+"; invalidate session, next connection queries only");
    }
    void Close()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        client?.Call("close");
#endif
        closeQueued=forceQueued=false;protocol.Disconnect();Servo.Disconnect();IsServo=false;DeviceAddress="";activeSessionId=0;writeQueue.Clear();buttons.Reset();started=false;writeInFlight=false;
    }
    void OnApplicationPause(bool value){paused=value;if(value){focusLostPending=false;Close();Status="paused";}}
    void OnApplicationFocus(bool value){foreground=value;if(!value){buttons.Reset();if(!focusLostPending){focusLostPending=true;focusLostSince=Time.unscaledTime;}}else focusLostPending=false;}
    void OnDestroy(){Close();protocol.Transmit-=Transmit;Servo.Transmit-=Transmit;if(Instance==this)Instance=null;
#if UNITY_ANDROID && !UNITY_EDITOR
        client?.Dispose();client=null;
#endif
    }
    public static string DisplayStatus(string status)
    {
        switch(status)
        {
            case "running":case "stopping":case "ended":case "missed":case "nomotion":case "stalled":case "range":return "ready";
            case "ready":case "opened":case "closed":case "opening":case "closing":case "scanning":case "connecting":
            case "permission":case "query":case "UNCAL":case "READ":case "POSITION":case "UART":case "bluetooth_off":case "scan_timeout":return status;
            case "opening_request":case "closing_request":return "sending";
            default:return "disconnected";
        }
    }
}
