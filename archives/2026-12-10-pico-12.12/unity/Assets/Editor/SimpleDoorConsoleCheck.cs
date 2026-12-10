using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

public static class SimpleDoorConsoleCheck
{
    const string Out="D:/Codex输出/铃芽之旅/检查记录/精简控制台_20261203";
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
    static string last;static List<string> passed=new List<string>();
    static void Check(bool v,string s){if(!v)throw new Exception(s);passed.Add(s);}
    static void Reply(ServoDeskProtocol p,string value,float now)=>p.Feed(last.Split('|')[0]+"|OK|"+value+"\n",now);
    static void Ready(ServoDeskProtocol p,int position,int mode=1){float n=Time.unscaledTime;p.Transmit+=s=>last=s;p.Connected(n);Reply(p,"ServoDesk2",n);Reply(p,mode.ToString(),n);Reply(p,position.ToString(),n);p.SetCurrentZero(n);}
    static void Protocol()
    {
        var reconnect=new ServoDeskProtocol();float reconnectTime=Time.unscaledTime;reconnect.Transmit+=s=>last=s;reconnect.Connected(reconnectTime);Reply(reconnect,"ServoDesk2",reconnectTime);Reply(reconnect,"1",reconnectTime);Reply(reconnect,"706",reconnectTime);
        Check(!reconnect.HasSessionZero,"connection position is not assumed to be closed zero");
        Check(reconnect.RestoreSessionZero(1429,reconnectTime)&&reconnect.ZeroPosition==1429,"saved zero restores only with fresh position feedback");
        reconnect.Connected(reconnectTime+1);Reply(reconnect,"ServoDesk2",reconnectTime+1);Reply(reconnect,"1",reconnectTime+1);Reply(reconnect,"706",reconnectTime+1);
        Check(!reconnect.HasSessionZero,"reconnect clears session zero until saved zero is restored");
        Check(!reconnect.TelemetryFresh(reconnectTime+2.3f),"stale position feedback is not ready");
        foreach(bool cw in new[]{false,true})
        {
            var p=new ServoDeskProtocol();Ready(p,1500);float n=Time.unscaledTime;
            Check(p.StartDoor(true,1500,n,100,cw),"100 degree accepted direction "+cw);Reply(p,"1500",n);Reply(p,"ARMED",n);Reply(p,"SENT_UNCONFIRMED",n);
            Check(last.Contains("|M|"+(cw?2241:759)+"|9999"),"fixed target and wire duration "+cw);Reply(p,"SENT",n);
            p.Tick(n+9);Reply(p,(cw?2241:759).ToString(),n+9);p.Tick(n+9.3f);Reply(p,(cw?2241:759).ToString(),n+9.3f);p.Tick(n+9.6f);Reply(p,(cw?2241:759).ToString(),n+9.6f);
            Check(p.Busy&&!last.Contains("|S\n"),"does not finish before 10 seconds "+cw);
            p.Tick(n+10.01f);Reply(p,(cw?2241:759).ToString(),n+10.01f);Check(last.Contains("|S\n"),"disarms after full ten-second action "+cw);Reply(p,"SENT_UNCONFIRMED",n+10.02f);Check(p.Status=="opened","arrived by feedback "+cw);
        }
        var range=new ServoDeskProtocol();Ready(range,960);last="UNCHANGED";Check(!range.StartDoor(true,960,Time.unscaledTime,100,false)&&last=="UNCHANGED","invalid 100 degree target sends no motion");
        var c=new PhysicalDoorOcclusion.Calibration{address="TEST",mode=1,closed=960,hasClosed=true,directDrive=true,directClockwise=true};
        Check(c.TryAngle("TEST",1,1701,out var a)&&Math.Abs(a-100)<.1f,"direct shaft measured feedback maps to 100 degrees");
        Check(!c.TryAngle("OTHER",1,1701,out _),"other board cannot reuse calibration");
    }
    public static void Run()
    {
        Directory.CreateDirectory(Out);Protocol();
        string key="SuzumePortal.PhysicalLeafSync.V1";bool had=PlayerPrefs.HasKey(key);string old=PlayerPrefs.GetString(key,"");bool oldCW=DoorMotionSettings.Clockwise;
        try
        {
            DoorMotionSettings.Set(37,false);Check(DoorMotionSettings.Angle==100&&DoorMotionSettings.DurationSeconds==10,"angle/time immutable despite old setter");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var cam=new GameObject("Camera").AddComponent<Camera>();cam.tag="MainCamera";cam.fieldOfView=58;cam.nearClipPlane=.01f;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.25f,.27f,.30f);
            var link=new GameObject("FakeLink").AddComponent<PicoDoorBleLink>();typeof(PicoDoorBleLink).GetMethod("Awake",Hidden).Invoke(link,null);typeof(PicoDoorBleLink).GetProperty("IsServo").SetValue(link,true);typeof(PicoDoorBleLink).GetProperty("DeviceAddress").SetValue(link,"TEST");Ready(link.Servo,1500);
            var physical=new GameObject("PhysicalCalibration").AddComponent<PhysicalDoorOcclusion>();typeof(PhysicalDoorOcclusion).GetMethod("Awake",Hidden).Invoke(physical,null);physical.Settings=new PhysicalDoorOcclusion.Calibration{address="TEST",mode=1,closed=1500,hasClosed=true};
            var ui=new GameObject("SimplePanel").AddComponent<PortalSettingsPanel>();typeof(PortalSettingsPanel).GetMethod("Awake",Hidden).Invoke(ui,null);ui.Initialize(cam);ui.SetOpen(true);
            Check(PortalSettingsPanel.MainActions.Length==7,"exactly seven main actions");
            foreach(string id in new[]{"tab1","tab4","labPage","labStart","doorCfgMinus10","storyPage","jogPage","syncPage","size3","target1"})Check(!ui.Can(id),"removed action "+id);
            Check(ui.GetComponent<DoorTestRecorder>()==null&&ui.GetComponent<DoorTrainingCapture>()==null&&ui.GetComponent<PortalStoryDirector>()==null,"unused feature components not initialized");
            Check(ui.Can("openDoor")&&!ui.Can("confirm"),"physical controls independent of visual placement; confirmation gated");
            var left=new PortalControllerInput.Hand{tracked=true,primary=true};Check(ui.ProcessShortcuts(left)=='\0',"X blocked while settings visible");ui.SetOpen(false);Check(ui.ProcessShortcuts(left)=='\0',"held X cannot fire on settings close");
            left.primary=false;ui.ProcessShortcuts(left);left.primary=true;Check(ui.ProcessShortcuts(left)=='O',"fresh X opens");float now=Time.unscaledTime;Reply(link.Servo,"1500",now);Reply(link.Servo,"ARMED",now);Reply(link.Servo,"SENT_UNCONFIRMED",now);Check(last.Contains("|M|759|9999"),"X transmits fixed absolute open");Reply(link.Servo,"SENT",now);
            left.primary=false;ui.ProcessShortcuts(left);left.secondary=true;Check(ui.ProcessShortcuts(left)=='C'&&last.Contains("|S\n"),"Y stops active opening before closing");Reply(link.Servo,"SENT_UNCONFIRMED",now);link.PumpQueuedClose(now);Check(last.Contains("|Q\n"),"Y queues close after stop acknowledgement");Reply(link.Servo,"1100",now);Reply(link.Servo,"ARMED",now);Reply(link.Servo,"SENT_UNCONFIRMED",now);Check(last.Contains("|M|1500|9999"),"one Y returns to original baseline");
            link.Servo.Disconnect();Ready(link.Servo,960);physical.Settings.closed=960;ui.SetOpen(true);last="unchanged";
            Check(ui.Dispatch("motorZero",default)&&!ui.Calibrating,"one click baseline without extra page");
            Check(physical.Settings.closed==960&&!DoorMotionSettings.Clockwise&&physical.Settings.directDrive&&last=="unchanged","baseline saves actual position without turning or mode changes");
            Check(!ui.Can("calCW")&&!ui.Can("calCCW"),"direction selection removed; CCW fixed");
            Check(!ui.Dispatch("openDoor",default)&&last=="unchanged","impossible hardware target not silently sent");
            link.Servo.Disconnect();Ready(link.Servo,1483);ui.Dispatch("motorZero",default);last="unchanged";
            Check(ui.Dispatch("openDoor",default),"opening accepted immediately after one click baseline");
            Reply(link.Servo,"1483",now);Reply(link.Servo,"ARMED",now);Reply(link.Servo,"SENT_UNCONFIRMED",now);
            Check(last.Contains("|M|742|9999"),"actual observed baseline generates CCW 100 degree command");
            link.Servo.Disconnect();Ready(link.Servo,960);ui.Dispatch("motorZero",default);
            Check(ui.Dispatch("motorTest",default),"small-angle test starts without visual placement");Reply(link.Servo,"960",now);Reply(link.Servo,"ARMED",now);Reply(link.Servo,"SENT_UNCONFIRMED",now);Check(last.Contains("|M|1034|1200"),"small test remains ten degrees");link.Motor.Cancel();Reply(link.Servo,"SENT_UNCONFIRMED",now);
            typeof(DoorMotorControls).GetMethod("Finish",Hidden).Invoke(link.Motor,new object[]{"missed","未到目标，测试已停止\n主控反馈最大偏移 6.8°（目标 10°）"});
            Check(ui.Feedback.Contains("6.8°")&&ui.Feedback.Contains("未到目标"),"small motion failure remains visible after test ends");
            ui.Refresh();Render(cam,Out+"/小幅度未到位_离线预览.png");
            typeof(DoorMotorControls).GetProperty("Result").SetValue(link.Motor,"idle");
            ui.Refresh();Render(cam,Out+"/主界面_离线预览.png");ui.SetOpen(false);ui.Refresh();Render(cam,Out+"/X与Y提示_离线预览.png");
            Check(ui.Window.parent!=cam.transform,"panel remains world-locked");
            var f=Resources.Load<Font>("TestingUI");Check(f.HasCharacter('基')&&f.HasCharacter('准')&&f.HasCharacter('识'),"Chinese font contains new labels");
        }
        finally{if(had)PlayerPrefs.SetString(key,old);else PlayerPrefs.DeleteKey(key);DoorMotionSettings.SetDirection(oldCW);PlayerPrefs.Save();}
        File.WriteAllLines(Out+"/checks.txt",passed.ConvertAll(x=>"PASS "+x));Debug.Log("[SimpleDoorConsoleCheck] PASS "+passed.Count);
    }
    static void Render(Camera cam,string name){var rt=new RenderTexture(1400,1400,24);cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;var im=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);im.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);im.Apply();File.WriteAllBytes(name,im.EncodeToPNG());cam.targetTexture=null;RenderTexture.active=null;UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(im);}
    public static void RunAndBuild(){Run();BuildPicoApk.BuildSeparateTrial();}
}
