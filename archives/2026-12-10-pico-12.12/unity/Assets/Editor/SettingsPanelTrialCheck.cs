using System;
using System.IO;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SettingsPanelTrialCheck
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    const string Output="D:/suzume-settings-panel-20261202";
    static object Call(object obj,string name,params object[] args)=>obj.GetType().GetMethod(name,Hidden).Invoke(obj,args);
    static T Get<T>(object obj,string name)=>(T)obj.GetType().GetField(name,Hidden).GetValue(obj);
    static void Require(bool value,string message){if(!value)throw new Exception(message);}
    static Vector3[] Corners(DoorCornerMarker m)=>(Vector3[])Get<Vector3[]>(m,"_corners").Clone();
    static void Equal(Vector3[] a,Vector3[] b,string message){for(int i=0;i<4;i++)Require(Vector3.Distance(a[i],b[i])<1e-6f,message+" "+i);}
    public static void Run()
    {
        Directory.CreateDirectory(Output);
        // No native BLE client is created by these editor tests, so no motor commands can leave the PC.
        PhysicalDoorTrialCheck.Run();
        RunPanel();
    }
    public static void RunPanel()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/SuzumePortal.unity");
        var portal=UnityEngine.Object.FindObjectOfType<PortalManager>();portal.BuildPortal();
        var camera=Camera.main;
        camera.transform.SetPositionAndRotation(new Vector3(0,.2f,1),Quaternion.identity);
        var marker=new GameObject("PanelCheckMarker").AddComponent<DoorCornerMarker>();Call(marker,"Start");
        var panel=new GameObject("PanelCheck").AddComponent<PortalSettingsPanel>();Call(panel,"Awake");panel.Initialize(camera);
        Ray gaze=new Ray(camera.transform.position,camera.transform.forward);
        string sizeKey="SuzumePortal.DoorSize.V1",placementKey="SuzumePortal.DoorPlacement.V3",calibrationKey="SuzumePortal.Calibration.V2";
        string[] keys={sizeKey,placementKey,calibrationKey};var values=new string[keys.Length];var exists=new bool[keys.Length];
        for(int i=0;i<keys.Length;i++){exists[i]=PlayerPrefs.HasKey(keys[i]);values[i]=PlayerPrefs.GetString(keys[i],"");}
        try
        {
            Require(PortalSettingsPanel.OwnsInput&&!panel.IsOpen,"settings must start collapsed");
            Require(!panel.Can("openDoor")&&!panel.Dispatch("openDoor",gaze),"unconnected motor control enabled");
            Require(!panel.Dispatch("save",gaze)&&!panel.Dispatch("right",gaze),"unlocated geometry can save or move");
            Require(!panel.ProcessPointer(true,true,true,"toggle",gaze,0)&&!panel.IsOpen,"held trigger opened settings on acquire");
            panel.ProcessPointer(true,false,true,"toggle",gaze,.1f);
            Require(panel.ProcessPointer(true,true,true,"toggle",gaze,.2f)&&panel.IsOpen,"fresh trigger cannot open settings");
            Require(!panel.ProcessPointer(true,true,true,"toggle",gaze,1)&&panel.IsOpen,"toggle repeated while held");
            panel.ProcessPointer(false,false,true,"toggle",gaze,2);
            Require(!panel.ProcessPointer(true,true,true,"toggle",gaze,3)&&panel.IsOpen,"tracking reacquire clicked held trigger");
            panel.ProcessPointer(true,false,true,"toggle",gaze,4);
            Require(!panel.ProcessPointer(true,true,false,"toggle",gaze,5)&&panel.IsOpen,"hand switch clicked held trigger");
            Require(panel.Dispatch("tab1",gaze)&&panel.Page==1,"location tab unavailable");
            Require(panel.Dispatch("size3",gaze)&&Mathf.Abs(DoorPhysicalSize.Width-.0502f)<1e-6f,"3x door clear opening incorrect");
            var hand=new PortalControllerInput.Hand{tracked=true,trigger=true,grip=true,primary=true,secondary=true,stickClick=true};
            Call(marker,"ProcessInput",hand,hand);Require(marker.PanelState=="ready","legacy shortcuts bypass settings");
            Require(!Get<LineRenderer>(marker,"_laser").enabled,"old ready laser still visible");
            Require(marker.PreviewAutomaticPlacement(new Vector3(0,0,2),Quaternion.identity,.0502f,.1112f),"test preview failed");
            var original=Corners(marker);
            Require(panel.Dispatch("adjust",gaze)&&marker.IsTuning,"cannot enter fine adjustment");
            for(int target=1;target<=4;target++)
            {
                Require(panel.Dispatch("target"+target,gaze),"target button failed");
                foreach(string axis in new[]{"left","right","up","down","forward","back"})
                {
                    var before=Corners(marker);Require(panel.Dispatch(axis,gaze),"move button failed "+axis);var after=Corners(marker);
                    for(int i=0;i<4;i++)Require(Mathf.Abs(Vector3.Distance(before[i],after[i])-(i==target-1?.0001f:0))<1e-6f,"wrong corner or step");
                }
            }
            Equal(original,Corners(marker),"opposite motions did not cancel");
            Require(panel.Dispatch("step",gaze)&&!marker.PanelFine,"coarse step unavailable");
            panel.Dispatch("target0",gaze);var wholeBefore=Corners(marker);panel.Dispatch("forward",gaze);var wholeAfter=Corners(marker);
            for(int i=0;i<4;i++)Require(Vector3.Distance(wholeAfter[i]-wholeBefore[i],wholeAfter[0]-wholeBefore[0])<1e-6f,"whole shape distorted");
            Call(panel,"OnApplicationFocus",false);Require(!panel.Dispatch("right",gaze),"unfocused click accepted");Call(panel,"OnApplicationFocus",true);
            Call(marker,"OnApplicationPause",true);Require(!panel.Dispatch("right",gaze),"paused marker moved");Call(marker,"OnApplicationPause",false);
            Require(panel.Dispatch("tuneCancel",gaze)&&!marker.IsTuning,"cancel failed");Equal(original,Corners(marker),"cancel lost exact original corners");
            panel.Dispatch("adjust",gaze);panel.Dispatch("target4",gaze);panel.Dispatch("up",gaze);var final=Corners(marker);
            Require(panel.Dispatch("tuneSave",gaze)&&marker.IsBrowsing,"panel confirmation failed");Equal(final,portal.GetWorldCorners(),"saved geometry changed");
            portal.SaveCalibration();portal.SetWorldCorners(null);portal.RestoreCalibration();Equal(final,portal.GetWorldCorners(),"persistence lost corners");
            // Ray intersections at the actual mesh positions, including all 41 generated controls.
            for(int page=0;page<5;page++)
            {
                panel.Dispatch("tab"+page,gaze);
                var root=panel.transform.Find("FloatingSettings");
                foreach(Transform child in root)
                {
                    if(!child.gameObject.activeSelf)continue;
                    var renderer=child.GetComponent<Renderer>();Require(renderer==null||renderer.sharedMaterial.mainTexture!=null,"missing UI texture "+child.name);
                    if(child.name=="PhotoPreview"||child.name=="PhotoCount"||child.name=="PanelBackground"||child.name=="PanelTitle"||child.name=="State"||child.name=="Secondary"||child.name=="Footer")continue;
                    object[] args={new Ray(camera.transform.position,(child.position-camera.transform.position).normalized),Vector3.zero};
                    string hit=(string)Call(panel,"Hit",args);Require(hit==(child.name=="Close"?"close":child.name),"ray misses UI button "+child.name+" got "+hit);
                }
                if(page==2)panel.Dispatch("adjust",gaze);
                Capture(camera,panel,page);
                if(page==2)panel.Dispatch("tuneCancel",gaze);
            }
            panel.Dispatch("close",gaze);Require(!panel.IsOpen,"cannot close floating panel");
            File.WriteAllText(Output+"/settings-check.txt","PASS: existing protocol/controller/quad regressions; collapsed entry; release gate; tracking and hand-switch gates; panel owns shortcuts; no unconnected motor actions; 4 corners x 6 directions; whole-quad motion; coarse/fine step; cancel restore; explicit save; calibration round trip; focus/pause guards; all generated page button ray hits and textures; 4 Unity offscreen screenshots. No physical motor action or user headset click was simulated.\n");
            Debug.Log("[SettingsPanelTrialCheck] ALL CHECKS PASSED");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(panel.gameObject);UnityEngine.Object.DestroyImmediate(marker.gameObject);
            for(int i=0;i<keys.Length;i++){if(exists[i])PlayerPrefs.SetString(keys[i],values[i]);else PlayerPrefs.DeleteKey(keys[i]);}PlayerPrefs.Save();
        }
    }
    static void Capture(Camera camera,PortalSettingsPanel panel,int page)
    {
        camera.fieldOfView=65;camera.aspect=1.4f;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.08f,.11f,.15f);
        // Actual runtime panel meshes and material, rendered offscreen without a desktop window.
        Call(panel,"Update");
        var rt=new RenderTexture(1680,1200,24);camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
        var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();
        File.WriteAllBytes(Output+"/unity-panel-"+page+".png",image.EncodeToPNG());camera.targetTexture=null;RenderTexture.active=null;
        UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(rt);
    }
}
