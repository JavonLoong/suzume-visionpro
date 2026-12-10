using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Offline bridge simulator: enforces the installed firmware's wire bounds and mode rules.
// No Bluetooth, hardware motion, screenshot or headset accuracy claim.
public static class FreeDoorControlCheck
{
    static string Out=>Environment.GetEnvironmentVariable("SUZUME_CONTROL_CHECK_OUTPUT")??"D:/Codex输出/铃芽之旅/安装包/PICO_1.20.0_自由零位与保底开门_20261204/检查记录";
    static readonly List<string> results=new List<string>();
    [Serializable] public class WireRow {public int bench,position,mode;public string request,response;}
    [Serializable] public class WireTrace {public List<WireRow> rows=new List<WireRow>();}
    static WireTrace wire=new WireTrace();static int benchNumber;
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);results.Add("PASS "+name);}
    sealed class Bench
    {
        public ServoDeskProtocol p;public float now;public int position,mode;public bool armed,stalled;int number;
        public List<string> sent=new List<string>();public Queue<string> q=new Queue<string>();
        public Bench(int pos=1500,int m=1,ServoDeskProtocol protocol=null,float start=0)
        {number=++benchNumber;p=protocol??new ServoDeskProtocol();position=pos;mode=m;now=start;p.Transmit+=s=>q.Enqueue(s);p.Connected(now);Drain();}
        public void Drain()
        {
            for(int n=0;q.Count>0&&n<40;n++)
            {
                string s=q.Dequeue();sent.Add(s.Trim());var f=s.Trim().Split('|');string value="";
                var row=new WireRow{bench=number,position=position,mode=mode,request=s};
                switch(f[2])
                {
                    case "H":value="ServoDesk2";break;
                    case "R":value=mode.ToString();break;
                    case "Q":value=(mode<=4?position:1500).ToString();break;
                    case "A":Check(mode<=4&&position>=int.Parse(f[3])&&position<=int.Parse(f[4]),"bridge accepts A envelope");armed=true;value="ARMED";break;
                    case "L":Check(armed,"L follows arm");value="SENT_UNCONFIRMED";break;
                    case "M":Check(armed&&mode<=4&&int.Parse(f[3])>=500&&int.Parse(f[3])<=2500,"never sends illegal position command");if(!stalled)position=int.Parse(f[3]);value="SENT";break;
                    case "S":armed=false;value="SENT_UNCONFIRMED";break;
                    case "T":Check(!armed,"mode changes only after stop");mode=int.Parse(f[3]);value=mode.ToString();break;
                    case "G":Check(mode==int.Parse(f[3])&&mode>=5,"G matches motor mode");armed=true;value="ARMED_MOTOR";break;
                    case "N":Check(armed&&mode>=5&&int.Parse(f[3])>=1501&&int.Parse(f[3])<=2500&&int.Parse(f[5])>=100&&int.Parse(f[5])<=300000,"N has independent board stop timer");value="SENT";break;
                    default:throw new Exception("Unexpected operation "+s);
                }
                row.response=f[0]+"|OK|"+value+"\n";wire.rows.Add(row);p.Feed(row.response,now);
            }
        }
        public void Run(float seconds=14){Drain();int ticks=(int)(seconds*10);for(int i=0;i<ticks;i++){now+=.1f;p.Tick(now);Drain();}}
        public bool Has(string op)=>sent.Any(s=>s.Split('|')[2]==op);
    }
    static void ProtocolCases()
    {
        foreach(int mode in new[]{1,2,3,4})
        {
            var b=new Bench(1500,mode);Check(b.p.HasSessionZero&&b.p.ZeroPosition==1500,"first read defines session zero mode "+mode);
            Check(!b.Has("M")&&!b.Has("N"),"connect never moves");
            Check(b.p.SetCurrentZero(b.now)&&b.p.SetCurrentZero(b.now),"same location can be zeroed repeatedly");
            b.p.StartDoor(true,b.p.ZeroPosition,b.now);b.Run();
            if(mode<=2)Check(b.p.Status=="opened"&&b.position==ServoDeskProtocol.OpeningTarget(mode,1500,100,false),"100 degree CCW target mode "+mode);
            else Check(b.Has("M")&&!b.Has("T")&&!b.Has("N")&&b.p.Status=="limited","180 degree mode keeps feedback and reports limited travel");
        }
        var far=new Bench(1000);far.position=2400;far.p.StartDoor(false,1000,far.now);far.Run();
        var reported=new Bench(1056,1);reported.p.StartDoor(true,reported.p.ZeroPosition,reported.now);reported.Run();
        Check(reported.Has("M")&&!reported.Has("T")&&!reported.Has("G")&&!reported.Has("N")&&!reported.p.Fault,"reported 1056 zero never changes to unverified motor mode");
        Check(reported.position==500&&reported.p.Status=="limited"&&reported.p.HasPositionFeedback&&reported.p.CanStart,"reported zero reaches bounded target and unlocks controls");
        Check(Math.Abs(reported.p.PlannedDegrees-75.06f)<.01f,"limited angle comes from actual coordinate range");
        reported.p.StartDoor(false,reported.p.ZeroPosition,reported.now);reported.Run();
        Check(reported.position==1056&&reported.p.Status=="closed","limited opening can return by position feedback");
        Check(far.Has("M")&&far.position==1000&&far.p.Status=="closed","close works beyond old 120 degree offset");
        foreach(var spec in new[]{new[]{500,1},new[]{2500,2},new[]{500,3},new[]{2500,4}})
        {
            var b=new Bench(spec[0],spec[1]);b.p.StartDoor(true,b.p.ZeroPosition,b.now);b.Run();
            Check(!b.Has("N")&&!b.Has("T")&&!b.Has("M")&&b.mode==spec[1]&&!b.p.Busy,"coordinate edge never triggers blind fallback "+spec[1]);
            Check(b.p.Status=="range"&&b.p.HasPositionFeedback&&b.p.CanStart,"range error leaves feedback and controls available");
            b.p.StartDoor(false,b.p.ZeroPosition,b.now);b.Run();
            Check(b.p.Status=="closed"&&b.mode==spec[1],"return at edge stays in position mode");
        }
        var force=new Bench(2000);force.p.SetCurrentZero(force.now);force.position=1800;force.p.StartForceOpen(force.now);force.Run();
        Check(force.position==ServoDeskProtocol.OpeningTarget(1,1800,100,false),"force A uses fresh current position, not zero");
        var motor=new Bench(1055,8);Check(motor.p.Ready&&!motor.p.SetCurrentZero(motor.now)&&!motor.p.HasSessionZero,"constant motor value cannot become angle zero");
        Check(!motor.p.StartForceOpen(motor.now)&&!motor.p.StartDoor(true,1500,motor.now)&&!motor.Has("N"),"old motor mode requires explicit recovery");
        Check(motor.p.RestorePositionControl(motor.now)&&motor.p.Busy,"explicit recovery starts without replaying opening");motor.Drain();
        Check(motor.mode==1&&motor.p.Position==1055&&motor.p.ZeroPosition==1055&&motor.p.HasSessionZero&&!motor.p.Busy,"recovery uses fresh Q after verified mode readback");
        Check(!motor.Has("M")&&!motor.Has("N")&&!motor.Has("L")&&!motor.Has("A"),"recovery sends no motion target or arm");
        motor.p.StartDoor(true,motor.p.ZeroPosition,motor.now);motor.Run();
        Check(motor.Has("M")&&motor.p.Status=="limited","explicit subsequent open uses position command");
        motor.p.Disconnect();Check(!motor.p.HasSessionZero,"disconnect discards session zero");
        motor.position=2222;motor.mode=1;motor.p.Connected(motor.now);motor.Drain();Check(motor.p.ZeroPosition==2222,"reconnect uses new current position");
        var lost=new Bench();lost.p.StartForceOpen(lost.now);lost.q.Clear();lost.p.Tick(3);
        Check(lost.p.Fault&&!lost.p.Busy,"missing reply is fault, never fabricated movement");
        var stuck=new Bench(){stalled=true};stuck.p.StartForceOpen(stuck.now);stuck.Run(15);
        Check(stuck.p.Status=="missed"&&stuck.p.Samples.All(x=>x.angle==0),"stalled servo never reports successful opening");
        var restoreLost=new Bench(1055,8);restoreLost.p.RestorePositionControl(restoreLost.now);restoreLost.q.Clear();restoreLost.p.Tick(3);
        Check(restoreLost.p.Fault&&!restoreLost.p.Busy&&!restoreLost.Has("M"),"lost recovery reply clears busy without moving");
        var modeRejected=new Bench(1055,8);modeRejected.p.RestorePositionControl(modeRejected.now);
        string stop=modeRejected.q.Dequeue();modeRejected.p.Feed(stop.Split('|')[0]+"|OK|SENT_UNCONFIRMED\n",modeRejected.now);
        string change=modeRejected.q.Dequeue();modeRejected.p.Feed(change.Split('|')[0]+"|OK|8\n",modeRejected.now);
        Check(modeRejected.p.Fault&&!modeRejected.p.Busy&&!modeRejected.p.HasSessionZero,"wrong recovered mode cannot enable angle controls");
        var gate=new DoorBleButtonGate();Check(gate.Step(true,true,false)=='\0',"held A on connection does not fire");gate.Step(true,false,false);
        Check(gate.Step(true,true,false)=='O'&&gate.Step(true,true,false)=='\0',"one A press produces one request");
        gate.Step(false,false,false);Check(gate.Step(true,true,false)=='\0',"tracking recovery requires release before A");
    }
    static void Integration()
    {
        const BindingFlags h=BindingFlags.NonPublic|BindingFlags.Instance;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var b=new GameObject("OfflineLink").AddComponent<PicoDoorBleLink>();typeof(PicoDoorBleLink).GetMethod("Awake",h).Invoke(b,null);
        typeof(PicoDoorBleLink).GetProperty("IsServo").SetValue(b,true);
        typeof(PicoDoorBleLink).GetProperty("DeviceAddress").SetValue(b,"00:11:22:33:44:55");
        var test=new Bench(1500,1,b.Servo,Time.unscaledTime);
        Check(b.HasDoorZero&&b.RequestMainDoor('O'),"open works without physical calibration component or old saved baseline");test.Run();
        Check(b.RequestMainDoor('C'),"Y close accepted");test.Run();
        // No recognition marker or settings window exists. A must still work.
        b.ProcessMainButtons(true,false,false);b.ProcessMainButtons(true,true,false);test.Drain();
        int moves=test.sent.Count(s=>s.Split('|')[2]=="M");b.ProcessMainButtons(true,true,false);test.Drain();
        Check(moves==test.sent.Count(s=>s.Split('|')[2]=="M")&&b.LastDoorRequest=='F',"A is independent from visual placement and held key does not repeat");
        Check(b.RequestMainDoor('C'),"Y interrupts active opening");test.Drain();b.PumpQueuedClose(Time.unscaledTime);test.Run();
        Check(test.position==b.Servo.ZeroPosition,"queued Y returns to session zero");
        b.RequestForceOpen();test.Drain();b.RequestMainDoor('C');test.Drain();
        b.StopAllDoorMotion();test.Drain();int beforeStop=test.sent.Count(s=>s.Split('|')[2]=="M");
        b.PumpQueuedClose(Time.unscaledTime);test.Run();
        Check(test.sent.Count(s=>s.Split('|')[2]=="M")==beforeStop&&!b.Servo.Busy,"stop cancels queued return without replay");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
    }
    static void MotorSequence(int position,int mode)
    {
        const BindingFlags h=BindingFlags.NonPublic|BindingFlags.Instance;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var b=new GameObject("OfflineMotor").AddComponent<PicoDoorBleLink>();typeof(PicoDoorBleLink).GetMethod("Awake",h).Invoke(b,null);
        typeof(PicoDoorBleLink).GetProperty("IsServo").SetValue(b,true);
        var test=new Bench(position,mode,b.Servo,Time.unscaledTime);
        if(mode>4||position==500)
        {
            Check(!b.Motor.StartTest()&&!test.Has("N")&&!test.Has("T"),"small test cannot silently switch mode at unsupported position");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);return;
        }
        Check(b.Motor.StartTest(),"small test accepts starting mode/position "+mode+"/"+position);
        for(int i=0;i<300&&b.Motor.Testing;i++){test.Run(.1f);b.Motor.Evaluate(test.now);}
        if(mode<=4&&position==1500)
        {
            Check(b.Motor.Result=="passed"&&test.position==1500,"position-mode +/-10 sequence returns to original point");
            var moves=test.sent.Where(s=>s.Split('|')[2]=="M").Select(s=>int.Parse(s.Split('|')[3])).ToArray();
            Check(moves.SequenceEqual(new[]{1574,1426,1500}),"+10,-10,0 are all measured from the same start");
        }
        else
        {
            Check(b.Motor.Result=="unverified","timed small test explicitly stays unverified");
            var modes=test.sent.Where(s=>s.Split('|')[2]=="T").Select(s=>int.Parse(s.Split('|')[3])).ToArray();
            var guards=test.sent.Where(s=>s.Split('|')[2]=="N").Select(s=>int.Parse(s.Split('|')[5])).ToArray();
            Check(modes.SequenceEqual(new[]{7,8,7})&&guards.SequenceEqual(new[]{1000,2000,1000}),"timed sequence is forward/reverse/forward, not one-way");
            Check(b.Servo.Samples.Count==0,"timed small test never draws artificial angle curve");
        }
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
    }
    static void RecoveryPanel()
    {
        const BindingFlags hidden=BindingFlags.NonPublic|BindingFlags.Instance;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var link=new GameObject("RecoveryLink").AddComponent<PicoDoorBleLink>();typeof(PicoDoorBleLink).GetMethod("Awake",hidden).Invoke(link,null);
        typeof(PicoDoorBleLink).GetProperty("IsServo").SetValue(link,true);
        var bench=new Bench(1055,8,link.Servo,Time.unscaledTime);
        var panel=new GameObject("RecoveryPanel").AddComponent<PortalSettingsPanel>();
        Check(panel.Can("back")&&panel.Can("reconnect")&&panel.Can("forceOpen")&&panel.Can("stopDoor"),"old mode always leaves return, connection, recovery and stop available");
        Check(!panel.Can("openDoor")&&!panel.Can("closeDoor")&&!panel.Can("motorTest"),"unknown angle disables only dependent actions");
        Check(panel.Dispatch("forceOpen",default),"recovery button dispatches recovery");bench.Drain();
        Check(panel.Can("openDoor")&&panel.Can("closeDoor")&&panel.Can("stopDoor"),"angle recovery re-enables motion controls");
        Check(!bench.Has("M")&&!bench.Has("N"),"panel recovery never opens automatically");
        Check(panel.Dispatch("openDoor",default),"open button accepts after recovery");bench.Drain();
        Check(!panel.Can("openDoor")&&panel.Can("stopDoor")&&panel.Can("back"),"moving preserves stop and return");
        Check(panel.Dispatch("stopDoor",default),"stop button dispatches while moving");bench.Drain();
        Check(!link.Servo.Busy&&panel.Can("openDoor"),"stop receipt unlocks open button");
        typeof(PortalSettingsPanel).GetMethod("OnDestroy",hidden)?.Invoke(panel,null);
        typeof(PicoDoorBleLink).GetMethod("OnDestroy",hidden)?.Invoke(link,null);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
    }
    public static void Run()
    {
        results.Clear();wire=new WireTrace();benchNumber=0;Directory.CreateDirectory(Out);ProtocolCases();Integration();MotorSequence(1500,1);MotorSequence(500,1);MotorSequence(1500,8);RecoveryPanel();
        File.WriteAllText(Out+"/协议请求回执.json",JsonUtility.ToJson(wire,true));
        File.WriteAllLines(Out+"/自由控制离线检查.txt",results.Concat(new[]{"OFFLINE ONLY: no physical servo/headset tested; timed mode cannot verify degrees or exact zero."}));
        Debug.Log("[FreeDoorControlCheck] PASS "+results.Count+" offline assertions");
    }
    public static void RunAndBuild(){Run();BuildPicoApk.BuildSeparateTrial();}
}
