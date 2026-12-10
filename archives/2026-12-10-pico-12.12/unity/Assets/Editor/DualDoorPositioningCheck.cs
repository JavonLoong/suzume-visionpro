using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class DualDoorPositioningCheck
{
    static string Output{get{string env=Environment.GetEnvironmentVariable("SUZUME_CHECK_OUTPUT");return string.IsNullOrEmpty(env)?"Builds/dual-door-positioning-check":env;}}
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
    static readonly List<string> checks=new List<string>();
    static void Check(bool passed,string description)
    {if(!passed)throw new Exception(description);checks.Add("PASS "+description);}
    static object Call(object instance,string name,params object[] args)=>instance.GetType().GetMethod(name,Hidden).Invoke(instance,args);
    static void Equal(Vector3[] before,Vector3[] after,string description)
    {for(int index=0;index<4;index++)Check(Vector3.Distance(before[index],after[index])<.000001f,description+" corner "+index);}
    static void Geometry()
    {
        var gaze=new Ray(new Vector3(1,1.6f,2),Vector3.forward);
        Check(DoorFrameAdjustment.TryCreate(gaze,.0453f,.1093f,out var corners),"place fixed reference without camera inference or BLE");
        var snapshot=(Vector3[])corners.Clone();DoorQuadPlacement.TryFit(corners,out var before);
        Check(Vector3.Dot(before.rotation*Vector3.forward,-gaze.direction)>.999f,"reference faces the viewer");
        Check(DoorFrameAdjustment.TryTransform(corners,1,.005f,.001f,out var adjusted),"rotate and resize fixed frame");
        DoorQuadPlacement.TryFit(adjusted,out var after);
        Check(Mathf.Abs(after.width-.0503f)<.000001f&&Mathf.Abs(after.height-.1103f)<.000001f,"independent width and height changes");
        Check(Vector3.Distance(before.center,after.center)<.000001f,"resize preserves threshold center");
        Equal(snapshot,corners,"geometry operation preserves source for cancellation");
        Check(!DoorFrameAdjustment.TryTransform(corners,float.NaN,0,0,out _),"reject nonfinite rotation");
        Check(!DoorFrameAdjustment.TryCreate(gaze,-1,.1f,out _),"reject negative width");
        Check(!DoorFrameAdjustment.TryCreate(new Ray(Vector3.zero,Vector3.up),.1f,.2f,out _),"vertical gaze needs a stable front direction");
        var small=DoorQuadPlacement.Rectangle(Vector3.zero,Quaternion.identity,.01f,.02f);
        Check(!DoorFrameAdjustment.TryTransform(small,0,-.005f,0,out _),"reject collapsing frame dimensions");
    }
    static void Readouts()
    {
        var evidence=new DoorAngleEvidence();evidence.SetContext("OFFLINE",1,1,true,true,0,0);
        for(int index=0;index<9;index++)evidence.ObservePosition(10+index*.1f,1500);
        evidence.SubmitVision(10.1f,35,true,"matched",10.15f);evidence.SubmitVision(10.2f,35,true,"matched",10.25f);
        evidence.SubmitVision(10.3f,35,true,"matched",10.35f);evidence.SubmitVision(10.4f,35,true,"matched",10.8f);
        Check(DoorDualReadout.Vision(evidence,true,10.8f).Contains("35.0"),"independent vision angle visible");
        Check(DoorDualReadout.Received(evidence,true,true,0,10.8f).Contains("35.0"),"aligned hardware angle uses visual reference");
        Check(DoorDualReadout.Agreement(evidence,true,10.8f).Contains("两路一致"),"agreement requires both current channels");
        Check(!DoorDualReadout.Agreement(evidence,true,12.1f).Contains("两路一致"),"stale position cannot claim agreement");
        Check(!DoorDualReadout.Agreement(evidence,true,12.3f).Contains("两路一致")&&DoorDualReadout.Vision(evidence,true,12.3f)=="暂无新画面","expired vision clears agreement and display");
        evidence.SubmitVision(10.5f,60,true,"matched",10.8f);
        Check(DoorDualReadout.Agreement(evidence,true,10.8f).Contains("不一致"),"disagreement remains explicit");
        Check(DoorDualReadout.Received(evidence,true,true,7,10.8f).Contains("电机零位"),"disputed reference falls back to explicitly relative position");
        evidence.SubmitVision(10.6f,0,false,"leaf_not_found",10.8f);
        Check(DoorDualReadout.Vision(evidence,true,10.8f).Contains("未识别成功"),"failed frame is not displayed as a zero angle");
        Check(!DoorDualReadout.Received(evidence,true,false,7,10.8f).Contains("7.0"),"stale hardware value hidden");
        Check(DoorDualReadout.Vision(evidence,false,10.8f).Contains("锁定"),"editing invalidates displayed visual angle");
        Check(!DoorDualReadout.Fresh(9,10,.6f)&&!DoorDualReadout.Fresh(float.NaN,10,.6f),"future and nonfinite times rejected");
    }
    sealed class ModelSnapshot
    {
        readonly Transform root;
        readonly Matrix4x4 inverse;
        readonly Transform[] parts;
        readonly Vector3[][] points;
        readonly Vector3[] probes={Vector3.zero,Vector3.right*.1f,Vector3.up*.1f,Vector3.forward*.1f};
        public ModelSnapshot(PortalManager portal,bool includeDoor=true)
        {
            root=portal.transform;inverse=root.worldToLocalMatrix;
            var selected=new List<Transform>();
            foreach(Transform part in root)
                if(includeDoor||part.name=="DreamWorld"||part.name=="OutsideReferenceFloor"||part.name=="SuzumeCharacter")selected.Add(part);
            parts=selected.ToArray();points=new Vector3[parts.Length][];
            Check(root.Find("DreamWorld")!=null&&root.Find("PortalMask")!=null,"actual scene has environment and opening");
            Check(parts.Length>=2,"actual model has multiple independent parts");
            for(int index=0;index<parts.Length;index++)
            {
                points[index]=new Vector3[probes.Length];
                for(int probe=0;probe<probes.Length;probe++)points[index][probe]=parts[index].TransformPoint(probes[probe]);
            }
        }
        public void Verify(string action,bool unchanged=false)
        {
            var delta=unchanged?Matrix4x4.identity:root.localToWorldMatrix*inverse;
            for(int index=0;index<parts.Length;index++)
                for(int probe=0;probe<probes.Length;probe++)
                    Check(Vector3.Distance(parts[index].TransformPoint(probes[probe]),delta.MultiplyPoint3x4(points[index][probe]))<.00002f,action+" "+parts[index].name+" probe "+probe);
        }
    }
    static void WholeModel(PortalSettingsPanel panel,DoorCornerMarker marker,PortalManager portal,Ray ray)
    {
        var original=new ModelSnapshot(portal);
        var center=portal.transform.position;
        Check(panel.Dispatch("moveRight",ray),"move whole model through UI");
        Check(Vector3.Distance(center,portal.transform.position)>.0009f,"model root actually moves");original.Verify("translation");
        panel.Dispatch("toolRotate",ray);var rotation=portal.transform.rotation;
        Check(panel.Dispatch("rotateRight",ray),"rotate whole model through UI");
        Check(Quaternion.Angle(rotation,portal.transform.rotation)>.9f,"model root actually rotates");original.Verify("rotation");
        var beforeScale=new ModelSnapshot(portal);var scale=portal.transform.localScale;
        panel.Dispatch("toolScale",ray);Check(panel.Dispatch("scaleMore",ray),"scale whole model through UI");
        Check(portal.transform.localScale.y>scale.y,"model root actually scales");original.Verify("uniform scaling");
        Check(panel.Dispatch("undoFrame",ray),"undo whole model scale");beforeScale.Verify("undo",true);
        Check(panel.Dispatch("back",ray)&&marker.IsBrowsing,"cancel whole model edit");original.Verify("cancel",true);
        Check(panel.Dispatch("adjustFrame",ray)&&panel.Dispatch("confirm",ray),"lock whole model");original.Verify("lock",true);
        var environment=new ModelSnapshot(portal,false);var fixedRoot=portal.transform.localToWorldMatrix;float angle=portal.doorOpenAngle;
        portal.doorOpenAngle=angle+35;portal.UpdatePortalState();environment.Verify("door angle leaves environment fixed",true);
        Check(portal.transform.localToWorldMatrix==fixedRoot,"door angle leaves model root fixed");
        portal.doorOpenAngle=angle;portal.UpdatePortalState();
        Check(panel.Dispatch("adjustFrame",ray),"restore editable state for navigation checks");panel.Dispatch("toolMove",ray);
    }
    static void Render(Camera camera,string name)
    {
        camera.fieldOfView=46;camera.aspect=1;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.07f,.11f,.16f);
        var texture=new RenderTexture(1500,1500,24);var prior=RenderTexture.active;
        camera.targetTexture=texture;camera.Render();RenderTexture.active=texture;
        var image=new Texture2D(1500,1500,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1500,1500),0,0);image.Apply();
        File.WriteAllBytes(Output+"/"+name+".png",image.EncodeToPNG());camera.targetTexture=null;RenderTexture.active=prior;
        UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(texture);
    }
    static void Panel()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/SuzumePortal.unity");
        var portal=UnityEngine.Object.FindObjectOfType<PortalManager>();portal.BuildPortal();
        var camera=Camera.main;camera.transform.SetPositionAndRotation(new Vector3(0,1.6f,3),Quaternion.identity);
        var marker=new GameObject("双层定位检查").AddComponent<DoorCornerMarker>();Call(marker,"Start");
        var panel=new GameObject("双层界面检查").AddComponent<PortalSettingsPanel>();Call(panel,"Awake");panel.Initialize(camera);panel.SetOpen(true);
        Call(marker,"ProcessInput",default(PortalControllerInput.Hand),default(PortalControllerInput.Hand));
        Check(panel.Page==1&&panel.Can("placeFrame")&&!panel.Can("confirm"),"open fixed-frame page with confirmation disabled until placed");
        var original=portal.GetWorldCorners();var ray=new Ray(camera.transform.position,camera.transform.forward);
        Check(panel.Dispatch("placeFrame",ray)&&marker.IsTuning,"place action enters editable reference");
        Check(panel.Dispatch("moveRight",ray)&&panel.Dispatch("scaleMore",ray)&&panel.Dispatch("rotateRight",ray),"UI move resize rotate reach actual frame");
        Check(panel.Dispatch("frameStep",ray)&&panel.Dispatch("moveUp",ray),"fine adjustment works");
        panel.Dispatch("frameStep",ray);
        panel.Refresh();Render(camera,"01_门框调整页_真实界面");
        panel.Dispatch("toolRotate",ray);Render(camera,"04_旋转模式_真实界面");
        panel.Dispatch("toolScale",ray);Render(camera,"05_缩放模式_真实界面");
        panel.Dispatch("toolMove",ray);
        Check(panel.Dispatch("cancelFrame",ray)&&!marker.IsEditing,"cancel initial placement exits editing");
        Equal(original,portal.GetWorldCorners(),"cancel restores previous frame");
        Check(panel.Dispatch("placeFrame",ray)&&panel.Dispatch("moveRight",ray)&&panel.Dispatch("back",ray)&&!marker.IsEditing,"visible back cancels initial placement");
        Equal(original,portal.GetWorldCorners(),"back restores initial placement");
        Check(panel.Dispatch("placeFrame",ray),"place reference again");
        var fixedCorners=portal.GetWorldCorners();Check(panel.Dispatch("confirm",ray)&&marker.IsBrowsing,"lock accepts current-session fallback without anchor hardware");
        Check(!panel.Can("moveRight")&&!panel.Dispatch("scaleMore",ray),"locked frame rejects edits");
        var verification=new GameObject("离线角度检查").AddComponent<DoorVisualVerification>();Call(verification,"Awake");
        verification.Evidence.SetContext("OFFLINE",1,marker.PlacementRevision,true,true,0,0);
        verification.Evidence.SubmitVision(Time.unscaledTime,65,true,"matched",Time.unscaledTime);
        panel.Refresh();Equal(fixedCorners,portal.GetWorldCorners(),"angle observation does not relocate frame");
        Render(camera,"02_门框锁定与角度页_离线输入");
        Check(panel.Dispatch("adjustFrame",ray)&&panel.Dispatch("moveFar",ray),"unlock enables explicit movement");
        Check(panel.Dispatch("cancelFrame",ray)&&marker.IsBrowsing,"cancel adjustment returns to locked mode");
        Equal(fixedCorners,portal.GetWorldCorners(),"cancel adjustment restores locked frame");
        Check(panel.Dispatch("adjustFrame",ray),"start controller integration");
        WholeModel(panel,marker,portal,ray);
        FrameNavigationCheck.Run(panel,marker,portal,ray);
        Check(marker.IsBrowsing,"controller integration leaves saved frame");
        panel.OpenPage(0);Check(panel.Page==0&&panel.Window.Find("MotorPage").gameObject.activeSelf&&!panel.Window.Find("PositionPage").gameObject.activeSelf,"motor page and positioning page have separate visible controls");
        Render(camera,"03_电机控制页_真实界面");
        panel.OpenPage(1);Check(!panel.Window.IsChildOf(camera.transform),"settings window stays in world space");
        Check(!panel.Can("openDoor"),"offline page never pretends hardware is connected");
    }
    public static void Run()
    {
        Directory.CreateDirectory(Output);checks.Clear();Geometry();Readouts();
        string[] keys={"SuzumePortal.Calibration.V2","SuzumePortal.DoorPlacement.V3","SuzumePortal.DoorSize.V1"};
        var existing=new bool[keys.Length];var values=new string[keys.Length];
        for(int index=0;index<keys.Length;index++){existing[index]=PlayerPrefs.HasKey(keys[index]);values[index]=PlayerPrefs.GetString(keys[index],"");}
        try{Panel();}
        finally
        {
            for(int index=0;index<keys.Length;index++){if(existing[index])PlayerPrefs.SetString(keys[index],values[index]);else PlayerPrefs.DeleteKey(keys[index]);}PlayerPrefs.Save();
        }
        File.WriteAllLines(Output+"/双层定位检查.txt",checks);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        foreach(string method in new[]{"ImageChecks","FusionChecks","RenderChecks"})
        {
            typeof(DoorVisualReleaseCheck).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
            checks.Add("PASS existing visual suite "+method);
        }
        FreeDoorControlCheck.Run();checks.Add("PASS current free-door control protocol and integration suite");
        File.WriteAllLines(Output+"/双层定位检查.txt",checks);
        Debug.Log("[DualDoorPositioningCheck] PASS "+checks.Count+"; offline only, no headset or motor connected");
    }
}
