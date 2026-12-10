using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.InputSystem.LowLevel;
using Object=UnityEngine.Object;

public static class VisualWorldPanelTrialCheck
{
    const string Out="D:/suzume-story-flow-20261203/tracking";
    static readonly List<string> checks=new List<string>();
    static object Call(object o,string n,params object[] a)=>o.GetType().GetMethod(n,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(o,a);
    static void Check(bool ok,string s){if(!ok)throw new Exception(s);checks.Add("PASS "+s);}
    // Editor's public Update uses the Editor phase; runtime pose callbacks require Dynamic.
    static void InputTick()=>typeof(InputSystem).GetMethod("Update",BindingFlags.Static|BindingFlags.NonPublic,null,new[]{typeof(InputUpdateType)},null).Invoke(null,new object[]{InputUpdateType.Dynamic});
    public static void BuildChecked(){Run();BuildPicoApk.BuildSeparateTrial();}
    public static void Run()
    {
        Directory.CreateDirectory(Out);checks.Clear();
        // UI and placement regression suite; the full ML suite requires a separate legacy dataset.
        // Existing UI checks are in the upstream report; avoid writing their shared output paths.
        EditorSceneManager.OpenScene("Assets/Scenes/SuzumePortal.unity");
        var portal=Object.FindObjectOfType<PortalManager>();portal.BuildPortal();
        var camera=Camera.main;camera.transform.SetPositionAndRotation(new Vector3(0,1.6f,0),Quaternion.identity);
        var panel=new GameObject("WorldPanelCheck").AddComponent<PortalSettingsPanel>();Call(panel,"Awake");panel.Initialize(camera);panel.SetOpen(true);
        var window=panel.Window;var gaze=new Ray(camera.transform.position,camera.transform.forward);
        Check(!window.IsChildOf(camera.transform),"window has no camera parent");
        var viewport=camera.WorldToViewportPoint(window.position);
        Check(Mathf.Abs(viewport.x-.5f)<1e-5f&&Mathf.Abs(viewport.y-.5f)<1e-5f,"window opens centered in front of level head");
        var start=window.position;var rotation=window.rotation;var pp=portal.transform.position;var pq=portal.transform.rotation;var corners=portal.GetWorldCorners();
        for(int i=0;i<30;i++)
        {
            camera.transform.SetPositionAndRotation(new Vector3(.01f*i,1.6f+.004f*i,-.01f*i),Quaternion.Euler(i*.4f,i*2f,i*.3f));
            portal.UpdatePortalState();
            Check(Vector3.Distance(window.position,start)<1e-6f&&Quaternion.Angle(window.rotation,rotation)<.001f,"head translation/rotation leaves window fixed "+i);
            Check(Vector3.Distance(portal.transform.position,pp)<1e-6f&&Quaternion.Angle(portal.transform.rotation,pq)<.001f,"head movement leaves door scene fixed "+i);
            var after=portal.GetWorldCorners();for(int c=0;c<4;c++)Check(Vector3.Distance(corners[c],after[c])<1e-6f,"head movement leaves world corner fixed "+i+"/"+c);
        }
        camera.transform.SetPositionAndRotation(new Vector3(0,1.6f,0),Quaternion.identity);
        var hit=window.Find("PanelTitle").position;var ray=new Ray(camera.transform.position,(hit-camera.transform.position).normalized);
        object[] hitArgs={ray,Vector3.zero};Check((string)Call(panel,"Hit",hitArgs)=="drag","controller ray hits title drag zone");
        Check(!panel.ProcessWindowDrag(true,true,true,"drag",ray,0,.016f),"held trigger on acquire cannot start a drag");
        panel.ProcessPointer(true,false,true,"drag",gaze,0);
        Check(panel.ProcessWindowDrag(true,true,true,"drag",ray,0,.016f)&&panel.IsDragging,"released then pressed trigger starts drag");
        var moved=new Ray(ray.origin+new Vector3(.2f,.1f,0),ray.direction);
        panel.ProcessWindowDrag(true,true,true,"openDoor",moved,0,.016f);
        Check(window.position.x>start.x+.1f&&window.position.y>start.y+.05f,"controller moves window horizontally and vertically");
        Check(Mathf.Abs(Vector3.Distance(window.position,camera.transform.position)-1.25f)<.001f,"drag follows a constant-distance sphere around wearer");
        Check(Vector3.Dot(window.forward,(window.position-camera.transform.position).normalized)>.9999f,"dragged panel faces wearer");
        var before=window.position;panel.ProcessWindowDrag(true,true,true,"drag",moved,1,.05f);
        Check(Vector3.Distance(window.position,camera.transform.position)>1.27f,"stick adjusts window depth during drag");
        Check(panel.ProcessWindowDrag(true,false,true,"openDoor",moved,0,.016f)&&!panel.IsDragging,"release over action button is consumed without dispatch");
        var locked=window.position;camera.transform.position+=new Vector3(.3f,.2f,.2f);
        Check(Vector3.Distance(window.position,locked)<1e-6f,"released window stays fixed after head movement");
        panel.ProcessPointer(true,false,true,"drag",gaze,1);ray=new Ray(camera.transform.position,(window.Find("PanelTitle").position-camera.transform.position).normalized);
        panel.ProcessWindowDrag(true,true,true,"drag",ray,0,.016f);Check(panel.IsDragging,"second deliberate drag starts");
        Check(panel.ProcessWindowDrag(false,true,true,"drag",ray,0,.016f)&&!panel.IsDragging,"tracking loss cancels drag");
        Check(!panel.ProcessWindowDrag(true,true,true,"drag",ray,0,.016f),"held trigger after loss cannot resume drag");
        panel.Dispatch("toggle",gaze);Check(panel.IsOpen,"launcher recenters an open window without closing it");
        var local=camera.transform.InverseTransformPoint(window.position);Check(Mathf.Abs(local.x)<1e-5f,"recenter puts window back in front");
        panel.ProcessPointer(true,false,false,"drag",gaze,2);ray=new Ray(camera.transform.position,(window.Find("PanelTitle").position-camera.transform.position).normalized);
        Check(panel.ProcessWindowDrag(true,true,false,"drag",ray,0,.016f),"left controller supports drag");
        Call(panel,"OnApplicationFocus",false);Check(!panel.IsDragging,"focus loss releases grabbed window");Call(panel,"OnApplicationFocus",true);
        // Move around the wearer and pitch up/down. Every reading plane must face the eyes.
        foreach(float yaw in new[]{-65f,-35f,0f,35f,65f})foreach(float pitch in new[]{-30f,0f,30f})
        {
            camera.transform.SetPositionAndRotation(new Vector3(0,1.6f,0),Quaternion.identity);panel.RecenterWindow();
            var placement=window.GetComponent<PortalPanelPlacement>();
            var title=window.Find("PanelTitle").position;var titleLocal=window.InverseTransformPoint(title);
            var initial=new Ray(camera.transform.position,(title-camera.transform.position).normalized);
            Check(placement.BeginDrag(initial,title),"arc starts "+yaw+"/"+pitch);
            var targetRay=new Ray(camera.transform.position,Quaternion.Euler(pitch,yaw,0)*initial.direction);
            placement.Drag(targetRay,0,.016f);
            Check(Vector3.Dot(window.forward,(window.position-camera.transform.position).normalized)>.9999f,"reading plane faces wearer at angle "+yaw+"/"+pitch);
            var actual=window.TransformPoint(titleLocal);
            Check(Vector3.Cross((actual-targetRay.origin).normalized,targetRay.direction).magnitude<.001f,"grabbed title stays under pointer at angle "+yaw+"/"+pitch);
            var fixedPosition=window.position;var fixedRotation=window.rotation;placement.CancelDrag();
            camera.transform.SetPositionAndRotation(new Vector3(.1f,1.7f,.1f),Quaternion.Euler(10,30,5));
            Check(window.position==fixedPosition&&Quaternion.Angle(window.rotation,fixedRotation)<.001f,"released panel position AND facing stay fixed "+yaw+"/"+pitch);
        }
        camera.transform.SetPositionAndRotation(new Vector3(0,1.6f,0),Quaternion.Euler(25,35,0));panel.RecenterWindow();
        Check(Vector3.Dot(window.forward,camera.transform.forward)>.9999f,"opening while looking down still faces wearer rather than a vertical wall");
        var center=camera.transform.position;var rightEyeOffset=camera.transform.right*.032f;
        camera.transform.position=center-rightEyeOffset;var leftViewport=camera.WorldToViewportPoint(window.position);Capture(camera,Out+"/左眼_平面朝向佩戴者.png");
        camera.transform.position=center+rightEyeOffset;var rightViewport=camera.WorldToViewportPoint(window.position);Capture(camera,Out+"/右眼_平面朝向佩戴者.png");
        Check(Mathf.Abs(leftViewport.y-rightViewport.y)<.0001f&&leftViewport.x>rightViewport.x,"both eye views share height and correct horizontal binocular disparity");camera.transform.position=center;
        panel.SetOpen(false);Check(!panel.IsOpen,"close button still hides window");panel.SetOpen(true);
        Capture(camera,Out+"/窗口居中_Unity实际渲染.png");
        Object.DestroyImmediate(panel.gameObject);
        // Enable the package's editor-test player updates for synthetic HMD events only.
        var inputManager=typeof(InputSystem).GetField("s_Manager",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        var runUpdates=inputManager.GetType().GetField("m_RunPlayerUpdatesInEditMode",BindingFlags.Instance|BindingFlags.NonPublic);
        bool previousUpdates=(bool)runUpdates.GetValue(inputManager);runUpdates.SetValue(inputManager,true);
        XRHMD device=null;var driver=camera.gameObject.AddComponent<TrackedPoseDriver>();
        var legacyObject=new GameObject("OldDriverStartupRegression");var legacy=legacyObject.AddComponent<TrackedPoseDriver>();
        try
        {
            HeadsetBootstrap.ConfigureDriver(driver);Call(driver,"OnEnable");
            legacy.positionInput=new InputActionProperty(new InputAction("OldPosition",binding:"<XRHMD>/centerEyePosition"));
            legacy.rotationInput=new InputActionProperty(new InputAction("OldRotation",binding:"<XRHMD>/centerEyeRotation"));Call(legacy,"OnEnable");
            InputTick(); // HMD is deliberately registered after the first driver update.
            device=InputSystem.AddDevice<XRHMD>();
            var pos=new Vector3(.18f,1.45f,.25f);var rot=Quaternion.Euler(5,35,0);
            InputSystem.QueueDeltaStateEvent(device.trackingState,3);InputSystem.QueueDeltaStateEvent(device.centerEyePosition,pos);InputSystem.QueueDeltaStateEvent(device.centerEyeRotation,rot);InputTick();
            Debug.Log("[VisualWorldPanelTrialCheck] HMD controls="+driver.positionInput.action.controls.Count+" enabled="+driver.positionInput.action.enabled+" state="+driver.trackingStateInput.action.ReadValue<int>()+" raw="+driver.positionInput.action.ReadValue<Vector3>()+" camera="+camera.transform.localPosition);
            Check(Vector3.Distance(camera.transform.localPosition,pos)<.0001f,"late-registered HMD drives camera position");
            Check(Quaternion.Angle(camera.transform.localRotation,rot)<.02f,"tracked pose driver applies HMD rotation");
            Check(Vector3.Distance(legacy.transform.localPosition,pos)>.1f,"reproduced old startup bug: missing tracking-state binding freezes late HMD pose");
            Check(Vector3.Distance(portal.transform.position,pp)<.0001f,"HMD input does not move scene root");
            InputSystem.QueueDeltaStateEvent(device.trackingState,0);InputTick();
            InputSystem.QueueDeltaStateEvent(device.centerEyePosition,new Vector3(9,9,9));InputTick();
            Check(Vector3.Distance(camera.transform.localPosition,pos)<.0001f,"invalid HMD position cannot snap camera to bogus origin");
        }
        finally{Call(driver,"OnDisable");Object.DestroyImmediate(driver);Call(legacy,"OnDisable");Object.DestroyImmediate(legacyObject);if(device!=null)InputSystem.RemoveDevice(device);runUpdates.SetValue(inputManager,previousUpdates);}
        File.WriteAllLines(Out+"/world-panel-check.txt",checks);Debug.Log("[VisualWorldPanelTrialCheck] ALL "+checks.Count+" CHECKS PASSED");
    }
    static void Capture(Camera camera,string path)
    {
        camera.fieldOfView=65;camera.aspect=1.4f;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.08f,.11f,.15f);
        var rt=new RenderTexture(1400,1000,24);camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
        var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);tex.Apply();File.WriteAllBytes(path,tex.EncodeToPNG());
        camera.targetTexture=null;RenderTexture.active=null;Object.DestroyImmediate(tex);Object.DestroyImmediate(rt);
    }
}
