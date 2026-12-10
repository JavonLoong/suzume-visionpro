using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

// Offline regression with deliberately short position feedback. No hardware connection.
public static class ControlReliabilityCheck
{
    static string Out{get{string env=Environment.GetEnvironmentVariable("SUZUME_CHECK_OUTPUT");return string.IsNullOrEmpty(env)?"Builds/control-reliability-check":env;}}
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
    static readonly List<string> checks=new List<string>();
    static void Check(bool value,string name){if(!value)throw new Exception(name);checks.Add("PASS "+name);}
    static void Reply(ServoDeskProtocol p,string request,string value,float now)=>p.Feed(request.Split('|')[0]+"|OK|"+value+"\n",now);
    static void Set(object obj,string name,object value)=>obj.GetType().GetProperty(name).SetValue(obj,value);
    static PicoDoorBleLink Make(int mode,out Queue<string> requests)
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var b=new GameObject("OfflineLink").AddComponent<PicoDoorBleLink>();typeof(PicoDoorBleLink).GetMethod("Awake",Hidden).Invoke(b,null);
        Set(b,"IsServo",true);Set(b,"DeviceAddress","28:84:85:58:77:66");
        var q=new Queue<string>();requests=q;b.Servo.Transmit+=s=>q.Enqueue(s);
        float n=Time.unscaledTime;b.Servo.Connected(n);Reply(b.Servo,q.Dequeue(),"ServoDesk2",n);Reply(b.Servo,q.Dequeue(),mode.ToString(),n);Reply(b.Servo,q.Dequeue(),"1483",n);
        b.Servo.TrackPosition=true;return b;
    }
    static void RoundTrip(int mode,int offset,bool disconnect=false,bool stalled=false,bool render=false)
    {
        var b=Make(mode,out var q);var p=b.Servo;float now=Time.unscaledTime;int position=1483;
        var moves=new List<int>();var sampleCounts=new List<int>();
        Check(b.Motor.StartTest(),"start bounded test mode="+mode+" offset="+offset);
        for(int tick=0;tick<180&&b.Motor.Testing;tick++)
        {
            now+=.1f;p.Tick(now);
            int budget=20;
            while(q.Count>0&&budget-->0)
            {
                string request=q.Dequeue();var fields=request.Trim().Split('|');string op=fields[2],response="";
                if(op=="Q")response=position.ToString();
                else if(op=="A")response="ARMED";
                else if(op=="L"||op=="S")response="SENT_UNCONFIRMED";
                else if(op=="M")
                {
                    int target=int.Parse(fields[3]);moves.Add(target);sampleCounts.Add(p.Samples.Count);
                    Check(fields[4]=="1200","small duration remains bounded leg="+moves.Count);
                    Check(Math.Abs(target-1483)<=74,"absolute test target stays within original +/-10 degrees");
                    if(!stalled)position=target-Math.Sign(target-position)*offset;
                    response="SENT";int before=p.Samples.Count;Reply(p,request,response,now);
                    Check(p.Samples.Count==before,"M acknowledgement does not fabricate graph point");
                    continue;
                }
                else throw new Exception("unexpected wire operation "+request);
                Reply(p,request,response,now);
            }
            if(disconnect&&moves.Count==1){p.Disconnect();q.Clear();}
            b.Motor.Evaluate(now);
        }
        if(disconnect){Check(b.Motor.Result=="disconnected"&&moves.Count==1,"disconnect cancels test without replay");Check(p.Samples.Count==0,"disconnect clears stale graph");return;}
        if(stalled){Check(b.Motor.Result=="missed"&&moves.Count==1,"no motion does not falsely advance or pass");return;}
        int sign=mode==1?1:-1;
        Check(moves.SequenceEqual(new[]{1483+74*sign,1483-74*sign,1483}),"three legs use one original reference mode="+mode);
        Check(sampleCounts.Count==3&&sampleCounts[2]>sampleCounts[1]&&sampleCounts[1]>sampleCounts[0],"trace remains continuous over all three legs");
        Check(p.Samples.Any(x=>x.angle>6)&&p.Samples.Any(x=>x.angle< -6),"real reply trace contains both signs");
        Check(b.Motor.Result==(offset==0?"passed":"inexact"),"settled short move completes return but is not declared precise");
        if(offset>0)Check(b.Motor.Message.Contains("未精确到位")&&b.Motor.Message.Contains("2.7"),"return residual shown truthfully");
        if(render)
        {
            Set(p,"PositionTime",Time.unscaledTime);
            var cam=new GameObject("Camera").AddComponent<Camera>();cam.tag="MainCamera";cam.fieldOfView=58;cam.nearClipPlane=.01f;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.25f,.27f,.30f);
            var ui=new GameObject("Panel").AddComponent<PortalSettingsPanel>();typeof(PortalSettingsPanel).GetMethod("Awake",Hidden).Invoke(ui,null);ui.Initialize(cam);ui.SetOpen(true);ui.Refresh();
            Render(cam,Path.Combine(Out,"正负往返反馈_离线模拟.png"));
            p.Disconnect();ui.Refresh();
            Check(ui.GetComponentsInChildren<LineRenderer>(true).Where(x=>x.name=="MeasuredCurve").Single().positionCount==0,"disconnected chart does not display stale line");
        }
    }
    static void ReconnectPolicy()
    {
        const string key="SuzumePortal.LastVerifiedBoard.V1";bool had=PlayerPrefs.HasKey(key);string old=PlayerPrefs.GetString(key,"");
        try
        {
            var b=Make(1,out var q);q.Clear();
            typeof(PicoDoorBleLink).GetMethod("RememberVerifiedBoard",Hidden).Invoke(b,null);
            Check(PlayerPrefs.GetString(key,"")=="28:84:85:58:77:66","only ready connection remembers board");
            var preferred=typeof(PicoDoorBleLink).GetMethod("PreferredAddress",Hidden);
            Check((string)preferred.Invoke(b,null)=="28:84:85:58:77:66","reconnect first uses verified address");
            typeof(PicoDoorBleLink).GetField("attemptedDirect",Hidden).SetValue(b,true);
            typeof(PicoDoorBleLink).GetMethod("Fail",Hidden).Invoke(b,new object[]{"connect_timeout"});
            Check((string)preferred.Invoke(b,null)=="","failed direct connection falls back to scan");
            Check(b.LastConnectionError=="connect_timeout"&&q.Count==0,"connection failure retains reason and never sends movement");
            typeof(PicoDoorBleLink).GetField("attemptedDirect",Hidden).SetValue(b,false);
            typeof(PicoDoorBleLink).GetMethod("Fail",Hidden).Invoke(b,new object[]{"scan_timeout"});
            Check((string)preferred.Invoke(b,null)=="28:84:85:58:77:66","failed scan can retry remembered address");
        }
        finally{if(had)PlayerPrefs.SetString(key,old);else PlayerPrefs.DeleteKey(key);PlayerPrefs.Save();}
    }
    static void Render(Camera cam,string name)
    {
        var rt=new RenderTexture(1400,1400,24);
        cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
        var im=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        im.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);im.Apply();
        File.WriteAllBytes(name,im.EncodeToPNG());
        cam.targetTexture=null;RenderTexture.active=null;
        UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(im);
    }
    public static void Run()
    {
        Directory.CreateDirectory(Out);
        // SimpleDoorConsoleCheck tests obsolete pre-12.12 7-action / 10s-lock / directDrive rules, superseded by FreeDoorControlCheck.
        Check(PortalSettingsPanel.ChartSignedRatio(-10,10)== -1&&PortalSettingsPanel.ChartSignedRatio(10,10)==1,"chart preserves positive and negative signs");
        RoundTrip(1,0);RoundTrip(1,20,render:true);RoundTrip(2,20);RoundTrip(1,0,disconnect:true);RoundTrip(1,0,stalled:true);ReconnectPolicy();
        File.WriteAllLines(Out+"/往返与连接回归检查.txt",checks);Debug.Log("[ControlReliabilityCheck] PASS "+checks.Count+" offline only");
    }
    public static void RunAndBuild(){Run();BuildPicoApk.BuildSeparateTrial();}
}
