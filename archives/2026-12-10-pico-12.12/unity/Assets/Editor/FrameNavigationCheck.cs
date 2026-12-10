using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class FrameNavigationCheck
{
    static string OutputDir{get{string env=Environment.GetEnvironmentVariable("SUZUME_CHECK_OUTPUT");return string.IsNullOrWhiteSpace(env)?"Builds/frame-navigation-check":env;}}
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
    static readonly List<string> checks=new List<string>();
    static void Check(bool value,string name){if(!value)throw new Exception(name);checks.Add("PASS "+name);}
    static void Call(object instance,string name,params object[] args)=>instance.GetType().GetMethod(name,Hidden).Invoke(instance,args);
    static void Equal(Vector3[] before,Vector3[] after,string name)
    {for(int index=0;index<4;index++)Check(Vector3.Distance(before[index],after[index])<.000001f,name+" corner "+index);}
    static void Tap(PortalSettingsPanel panel,char action)
    {
        var left=new PortalControllerInput.Hand{tracked=true};var right=left;
        panel.ProcessNavigation(left,right);left.primary=action=='X';left.secondary=action=='Y';right.primary=action=='A';right.secondary=action=='B';
        Check(panel.ProcessNavigation(left,right),"navigation "+action);Check(!panel.ProcessNavigation(left,right),"hold cannot repeat navigation "+action);
    }
    static void Gates()
    {
        var repeat=new DoorFrameRepeatGate();repeat.Step(true,0,0);
        Check(repeat.Step(true,1,.01f)==1,"tap remains one step");
        Check(repeat.Step(true,1,.1f)==0,"tap has no immediate repeat");
        int amount=0;
        for(int sample=2;sample<=28;sample++)amount=repeat.Step(true,1,sample*.11f);
        Check(amount==10,"sustained movement reaches bounded tenfold speed");
        Check(repeat.Step(true,-1,3.1f)==-1,"direction reversal resets speed immediately");
        repeat.Step(true,0,3.11f);Check(repeat.Step(true,1,3.12f)==1,"release resets speed");
        Check(repeat.Step(true,1,5)==1,"stall does not catch up accumulated movement");
        repeat.Step(false,0,5.1f);Check(repeat.Step(true,1,5.2f)==0,"interruption requires release");
        repeat.Step(true,0,6);repeat.Step(true,1,6.01f,5);
        for(int sample=1;sample<=28;sample++)amount=repeat.Step(true,1,6.01f+sample*.11f,5);
        Check(amount==5,"rotation acceleration limited to fivefold");
        repeat.Step(true,0,10);repeat.Step(true,1,10.01f,1);
        for(int sample=1;sample<=28;sample++)amount=repeat.Step(true,1,10.01f+sample*.11f,1);
        Check(amount==1,"scale steps never accelerate");
        var gate=new DoorFrameInputGate();var left=new PortalControllerInput.Hand{tracked=true};var right=left;
        left.stick=Vector2.right;Check(gate.Step(true,left,right,false,0)==Vector3.zero,"held stick on entry ignored");
        left.stick=Vector2.zero;gate.Step(true,left,right,false,.01f);left.stick=Vector2.right;
        Check(gate.Step(true,left,right,false,.02f).x==1,"horizontal movement");
        Check(gate.Step(true,left,right,false,.1f)==Vector3.zero,"hold repeat delay");
        Check(gate.Step(true,left,right,false,.4f).x==1,"repeat after delay");
        Check(gate.Step(true,left,right,false,20).x==1,"frame stall produces one step only");
        left.stick=Vector2.zero;gate.Step(true,left,right,false,21);left.stick=Vector2.up;right.stick=Vector2.up;
        Check(gate.Step(true,left,right,false,22)==new Vector3(0,1,1),"vertical and depth movement");
        right.trigger=true;Check(gate.Step(true,left,right,false,23)==Vector3.zero,"trigger clicks suppress sticks");
        right.trigger=false;Check(gate.Step(true,left,right,false,24)==Vector3.zero,"stick must neutralize after trigger");
        left.stick=right.stick=Vector2.zero;gate.Step(true,left,right,false,25);right.tracked=false;
        gate.Step(true,left,right,false,26);right.tracked=true;right.stick=Vector2.up;
        Check(gate.Step(true,left,right,false,27)==Vector3.zero,"tracking recovery requires neutral");
        right.stick=Vector2.zero;gate.Step(true,left,right,false,28);gate.Reset();right.stick=Vector2.up;
        Check(gate.Step(true,left,right,false,29)==Vector3.zero,"reset requires neutral");
        right.stick=Vector2.zero;gate.Step(false,left,right,false,30);right.stick=Vector2.up;
        Check(gate.Step(true,left,right,false,31)==Vector3.zero,"unlock with held stick ignored");
        right.stick=Vector2.zero;gate.Reset();gate.Step(true,left,right,false,32,1);left.stick=Vector2.one;right.stick=Vector2.right;
        Check(gate.Step(true,left,right,false,33,1)==new Vector3(0,0,1),"rotation uses right horizontal axis only");
        left.stick=right.stick=Vector2.zero;gate.Reset();gate.Step(true,left,right,false,34,2);right.stick=Vector2.up;
        Check(gate.Step(true,left,right,false,35,2)==new Vector3(0,0,1),"scale uses right vertical axis");
        Check(gate.Step(true,left,right,true,36,2)==Vector3.zero,"window dragging blocks frame changes");
        Check(gate.Step(true,left,right,false,float.NaN,2)==Vector3.zero,"invalid time rejected");
        var buttons=new DoorFrameButtonGate();left=right=new PortalControllerInput.Hand{tracked=true};right.secondary=true;
        Check(buttons.Step(true,left,right)=='\0',"held B on startup ignored");
        right.secondary=false;buttons.Step(true,left,right);right.secondary=true;
        Check(buttons.Step(true,left,right)=='B',"B mapping");Check(buttons.Step(true,left,right)=='\0',"B holds one page");
        right.secondary=false;buttons.Step(true,left,right);right.primary=true;
        Check(buttons.Step(true,left,right)=='A',"A mapping");
        right.primary=false;buttons.Step(true,left,right);left.primary=true;
        Check(buttons.Step(true,left,right)=='X',"X mapping");
        left.primary=false;buttons.Step(true,left,right);left.secondary=true;
        Check(buttons.Step(true,left,right)=='Y',"Y mapping");
        left.secondary=false;buttons.Step(true,left,right);right.primary=right.secondary=true;
        Check(buttons.Step(true,left,right)=='B',"cancel wins simultaneous confirm");
        right.primary=right.secondary=false;buttons.Step(true,left,right);left.primary=left.secondary=true;
        Check(buttons.Step(true,left,right)=='\0',"left buttons simultaneous ignored");
        buttons.Reset();right.secondary=true;Check(buttons.Step(true,left,right)=='\0',"reset requires release");
        Check(buttons.Step(false,left,right)=='\0',"paused buttons ignored");
    }
    public static void Run(PortalSettingsPanel panel,DoorCornerMarker marker,PortalManager portal,Ray ray)
    {
        checks.Clear();Gates();var original=portal.GetWorldCorners();var left=new PortalControllerInput.Hand{tracked=true};var right=left;
        panel.ProcessFrameInput(left,right,false,0);left.stick=Vector2.right;
        Check(panel.ProcessFrameInput(left,right,false,1),"stick moves actual frame");
        var moved=portal.GetWorldCorners();var translation=moved[0]-original[0];
        Check(Mathf.Abs(translation.magnitude-.001f)<.000001f,"normal movement one millimetre");
        for(int index=1;index<4;index++)Check(Vector3.Distance(moved[index]-original[index],translation)<.000001f,"whole frame moves corner "+index);
        Check(panel.Can("undoFrame")&&panel.Dispatch("undoFrame",ray),"undo available");Equal(original,portal.GetWorldCorners(),"undo restores step");
        Check(!panel.Can("undoFrame"),"empty undo disabled");
        Tap(panel,'X');Check(panel.AdjustmentTool==1&&panel.Visible("rotateLeft")&&!panel.Visible("moveLeft")&&!panel.Visible("scaleMore"),"rotation shows only rotation controls");
        Check(!panel.ProcessFrameInput(left,right,false,2),"tool switch does not reuse held stick");
        left.stick=Vector2.zero;panel.ProcessFrameInput(left,right,false,3);right.stick=Vector2.right;
        DoorQuadPlacement.TryFit(portal.GetWorldCorners(),out var beforeRotation);
        Check(panel.ProcessFrameInput(left,right,false,4),"stick rotates frame");DoorQuadPlacement.TryFit(portal.GetWorldCorners(),out var afterRotation);
        Check(Mathf.Abs(Quaternion.Angle(beforeRotation.rotation,afterRotation.rotation)-1)<.02f,"one degree normal rotation");
        Check(Vector3.Distance(beforeRotation.center,afterRotation.center)<.000001f,"rotation preserves threshold");
        Check(Vector3.Dot(afterRotation.rotation*Vector3.up,Vector3.up)>.9999f,"frame remains upright");
        Tap(panel,'Y');right.stick=Vector2.zero;panel.ProcessFrameInput(left,right,false,5);right.stick=Vector2.right;
        Check(panel.ProcessFrameInput(left,right,false,6),"fine rotation works");DoorQuadPlacement.TryFit(portal.GetWorldCorners(),out var fineRotation);
        Check(Mathf.Abs(Mathf.Abs(Mathf.DeltaAngle(afterRotation.rotation.eulerAngles.y,fineRotation.rotation.eulerAngles.y))-.1f)<.005f,"fine rotation one tenth degree");
        Tap(panel,'X');Check(panel.AdjustmentTool==2&&panel.Visible("scaleMore")&&!panel.Visible("rotateLeft"),"scale shows only scaling controls");
        right.stick=Vector2.zero;panel.ProcessFrameInput(left,right,false,7);right.stick=Vector2.up;
        Check(panel.ProcessFrameInput(left,right,false,8),"scale changes frame");DoorQuadPlacement.TryFit(portal.GetWorldCorners(),out var scaled);
        Check(Mathf.Abs(scaled.width/fineRotation.width-1.001f)<.00001f&&Mathf.Abs(scaled.height/fineRotation.height-1.001f)<.00001f,"scaling preserves aspect ratio");
        right.stick=Vector2.zero;panel.ProcessFrameInput(left,right,false,9);right.trigger=true;var beforeClick=portal.GetWorldCorners();
        Check(!panel.ProcessFrameInput(left,right,false,10),"trigger never scales");Equal(beforeClick,portal.GetWorldCorners(),"click preserves geometry");
        right.trigger=false;Call(panel,"OnApplicationPause",true);right.stick=Vector2.up;
        Check(!panel.ProcessFrameInput(left,right,false,11),"paused movement blocked");Call(panel,"OnApplicationPause",false);
        Check(!panel.ProcessFrameInput(left,right,false,12),"resume requires neutral");
        Call(panel,"OnApplicationFocus",false);right.secondary=true;Check(!panel.ProcessNavigation(left,right),"unfocused return blocked");
        Call(panel,"OnApplicationFocus",true);Check(!panel.ProcessNavigation(left,right),"focus recovery requires button release");
        Check(!panel.Can("tabMotor")&&!panel.Can("openDoor")&&!panel.Can("motorZero"),"editing blocks motor page and commands");
        panel.OpenPage(0);Check(panel.Page==1,"page API preserves unsaved editing");
        Tap(panel,'B');Check(!marker.IsEditing&&panel.IsOpen&&panel.Page==1,"B cancels to frame page");Equal(original,portal.GetWorldCorners(),"B restores adjustment session");
        Check(!panel.Can("undoFrame"),"cancel clears undo");
        Check(panel.Dispatch("adjustFrame",ray)&&panel.Dispatch("moveUp",ray),"edit again after B");var saved=portal.GetWorldCorners();
        Tap(panel,'A');Check(marker.IsBrowsing,"A locks frame");Equal(saved,portal.GetWorldCorners(),"A preserves changes");
        left=right=new PortalControllerInput.Hand{tracked=true};left.stick=Vector2.left;
        Check(!panel.ProcessFrameInput(left,right,false,13),"locked frame ignores sticks");
        Check(!panel.IsOpen,"locking from unobstructed preview keeps settings closed");Tap(panel,'B');Check(panel.IsOpen,"B opens settings from scene");Tap(panel,'B');Check(!panel.IsOpen,"B returns settings to scene");
        panel.OpenPage(0);Tap(panel,'B');Check(panel.IsOpen&&panel.Page==1,"B returns motor page to frame page");
        typeof(PortalSettingsPanel).GetProperty("Searching").SetValue(panel,true);panel.SetOpen(false);
        Tap(panel,'B');Check(!panel.Searching&&panel.IsOpen&&panel.Page==1,"B cancels search and reopens frame settings");
        typeof(DoorCornerMarker).GetField("_busy",Hidden).SetValue(marker,true);
        Check(!panel.Can("back")&&!panel.Back(),"return waits while anchor save is in progress");
        typeof(DoorCornerMarker).GetField("_busy",Hidden).SetValue(marker,false);
        MotorExclusion(panel,marker,ray);
        HoldControls(panel,portal,ray);
        string dir=OutputDir;Directory.CreateDirectory(dir);
        File.WriteAllLines(Path.Combine(dir,"调整与返回检查.txt"),checks);Debug.Log("[FrameNavigationCheck] PASS "+checks.Count);
    }
    static void HoldControls(PortalSettingsPanel panel,PortalManager portal,Ray ray)
    {
        var original=portal.GetWorldCorners();
        Check(panel.Dispatch("adjustFrame",ray),"begin hold controls check");panel.SetOpen(true);
        panel.ProcessPointer(true,false,true,"moveRight",ray,0);
        var before=portal.GetWorldCorners();
        Check(panel.ProcessPointer(true,true,true,"moveRight",ray,.01f),"pointer tap moves once");
        Check(Mathf.Abs(Vector3.Distance(before[0],portal.GetWorldCorners()[0])-.001f)<.000001f,"pointer tap remains one millimetre");
        Check(!panel.ProcessPointer(true,true,true,"moveRight",ray,.1f),"pointer holds initial repeat delay");
        for(int sample=2;sample<=28;sample++){before=portal.GetWorldCorners();panel.ProcessPointer(true,true,true,"moveRight",ray,sample*.11f);}
        Check(Mathf.Abs(Vector3.Distance(before[0],portal.GetWorldCorners()[0])-.01f)<.000001f,"pointer hold reaches ten millimetres per repeat");
        before=portal.GetWorldCorners();
        Check(!panel.ProcessPointer(true,true,true,"moveLeft",ray,3.1f),"held pointer cannot slide into another button");
        Check(!panel.ProcessPointer(true,true,true,"moveRight",ray,3.2f),"returning pointer requires trigger release");Equal(before,portal.GetWorldCorners(),"pointer exit stops movement");
        panel.ProcessPointer(true,false,true,"moveRight",ray,3.3f);panel.ProcessPointer(true,true,true,"moveRight",ray,3.31f);
        Check(Mathf.Abs(Vector3.Distance(before[0],portal.GetWorldCorners()[0])-.001f)<.000001f,"new pointer tap restores fine speed");
        Call(panel,"OnApplicationPause",true);Call(panel,"OnApplicationPause",false);
        Check(!panel.ProcessPointer(true,true,true,"moveRight",ray,3.5f),"resumed held trigger cannot move model");
        panel.ProcessPointer(true,false,true,"moveRight",ray,3.6f);
        Check(!panel.ProcessPointer(true,true,false,"moveRight",ray,3.7f),"hand switch cancels pointer repeat");
        panel.ProcessPointer(true,false,true,"moveRight",ray,3.8f);panel.ProcessPointer(true,true,true,"moveRight",ray,3.9f);
        Check(!panel.ProcessPointer(false,true,true,"moveRight",ray,4),"tracking loss stops pointer repeat");
        Check(!panel.ProcessPointer(true,true,true,"moveRight",ray,4.1f),"tracking regain requires trigger release");
        Check(panel.Dispatch("toolRotate",ray),"rotation tool selectable");
        Check(!panel.ProcessPointer(true,true,true,"rotateRight",ray,4.2f),"tool change cannot reuse held trigger");
        panel.ProcessPointer(true,false,true,"rotateRight",ray,5);
        DoorQuadPlacement.TryFit(portal.GetWorldCorners(),out var startRotation);
        Check(panel.ProcessPointer(true,true,true,"rotateRight",ray,5.01f),"rotation button tap works");
        DoorQuadPlacement.TryFit(portal.GetWorldCorners(),out var tapRotation);
        Check(Mathf.Abs(Quaternion.Angle(startRotation.rotation,tapRotation.rotation)-1)<.02f,"rotation button tap stays one degree");
        Quaternion previousRotation=tapRotation.rotation;
        for(int sample=1;sample<=28;sample++)
        {
            DoorQuadPlacement.TryFit(portal.GetWorldCorners(),out var previous);previousRotation=previous.rotation;
            panel.ProcessPointer(true,true,true,"rotateRight",ray,5.01f+sample*.11f);
        }
        DoorQuadPlacement.TryFit(portal.GetWorldCorners(),out var heldRotation);
        Check(Mathf.Abs(Quaternion.Angle(previousRotation,heldRotation.rotation)-5)<.02f,"held rotation accelerates to five degrees per repeat");
        Check(Vector3.Distance(startRotation.center,heldRotation.center)<.000001f,"accelerated rotation preserves base position");
        Check(Vector3.Dot(heldRotation.rotation*Vector3.up,Vector3.up)>.9999f,"accelerated rotation keeps landscape upright");
        Check(panel.Dispatch("frameStep",ray),"switch to fine rotation");
        panel.ProcessPointer(true,false,true,"rotateLeft",ray,9);panel.ProcessPointer(true,true,true,"rotateLeft",ray,9.01f);
        DoorQuadPlacement.TryFit(portal.GetWorldCorners(),out var fineRotation);
        Check(Mathf.Abs(Mathf.DeltaAngle(heldRotation.rotation.eulerAngles.y,fineRotation.rotation.eulerAngles.y))<.105f,"fine rotation remains tenth degree");
        Check(panel.Dispatch("cancelFrame",ray),"cancel after accelerated movement");Equal(original,portal.GetWorldCorners(),"cancel restores full session after holds");
        panel.SetOpen(false);panel.ProcessPointer(true,false,true,"toggle",ray,10);
        Check(panel.ProcessPointer(true,true,true,"toggle",ray,10.01f)&&panel.IsOpen,"single pointer opens settings");
        Check(!panel.ProcessPointer(true,true,true,"toggle",ray,13)&&panel.IsOpen,"held navigation does not repeat");panel.SetOpen(false);
    }
    static void MotorExclusion(PortalSettingsPanel panel,DoorCornerMarker marker,Ray ray)
    {
        var link=new GameObject("离线按键检查").AddComponent<PicoDoorBleLink>();Call(link,"Awake");typeof(PicoDoorBleLink).GetProperty("IsServo").SetValue(link,true);
        var commands=new Queue<string>();link.Servo.Transmit+=commands.Enqueue;link.Servo.Connected(Time.unscaledTime);
        for(int index=0;commands.Count>0&&index<20;index++)
        {
            var fields=commands.Dequeue().Trim().Split('|');string response=fields[2]=="H"?"ServoDesk2":fields[2]=="R"?"1":fields[2]=="Q"?"1500":null;
            Check(response!=null,"handshake contains no motion");link.Servo.Feed(fields[0]+"|OK|"+response+"\n",Time.unscaledTime);
        }
        Check(link.MainDoorReady,"motor exclusion uses ready simulated connection");
        foreach(bool open in new[]{true,false})
        {
            panel.SetOpen(open);link.ProcessMainButtons(true,false,false);link.ProcessMainButtons(true,true,false);link.ProcessMainButtons(true,false,false);link.ProcessMainButtons(true,false,true);
            Check(commands.Count==0&&link.LastDoorRequest=='\0',"A B cannot move motor panel="+open);
        }
        Check(panel.Dispatch("adjustFrame",ray),"edit for motor exclusion");
        foreach(bool open in new[]{true,false})
        {
            panel.SetOpen(open);var left=new PortalControllerInput.Hand{tracked=true};panel.ProcessShortcuts(left);left.primary=true;
            Check(panel.ProcessShortcuts(left)=='\0',"X cannot move motor while tuning panel="+open);
            left.primary=false;panel.ProcessShortcuts(left);left.secondary=true;Check(panel.ProcessShortcuts(left)=='\0',"Y cannot move motor while tuning panel="+open);
        }
        Tap(panel,'B');Check(commands.Count==0&&marker.IsBrowsing,"B cancels without motor command");
        panel.SetOpen(false);var neutral=new PortalControllerInput.Hand{tracked=true};panel.ProcessShortcuts(neutral);
        neutral.primary=true;Check(panel.ProcessShortcuts(neutral)=='O'&&link.LastDoorRequest=='O',"normal scene X still starts original opening after release");
        Check(!panel.IsOpen&&marker.IsBrowsing,"X from scene never opens settings or enters placement even when opening is rejected");
        commands.Clear();
        typeof(ServoDeskProtocol).GetProperty("Mode").SetValue(link.Servo,8);
        var camera=Camera.main;var rotation=camera.transform.rotation;
        camera.transform.rotation=Quaternion.AngleAxis(180,Vector3.up)*rotation;
        var portal=UnityEngine.Object.FindObjectOfType<PortalManager>();var fixedCorners=portal.GetWorldCorners();
        neutral.primary=false;panel.ProcessShortcuts(neutral);neutral.primary=true;
        Check(panel.ProcessShortcuts(neutral)=='O'&&!panel.IsOpen&&marker.IsBrowsing,"back-side X in mode 8 reports refusal without reopening settings");
        Check(commands.Count==0,"unverified angle refusal sends no motion command");
        Equal(fixedCorners,portal.GetWorldCorners(),"rejected X preserves fixed model");
        Check(panel.Back()&&panel.IsOpen&&panel.Back()&&!panel.IsOpen,"B remains usable after rejected X");
        camera.transform.rotation=rotation;
        Call(link,"OnDestroy");UnityEngine.Object.DestroyImmediate(link.gameObject);
    }
}
