using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ModelPlacementPreviewCheck
{
    static string Output{get{string env=Environment.GetEnvironmentVariable("SUZUME_PLACEMENT_CHECK_OUTPUT");if(string.IsNullOrEmpty(env))env=Environment.GetEnvironmentVariable("SUZUME_CHECK_OUTPUT");return string.IsNullOrEmpty(env)?"Builds/model-placement-preview-check":env;}}
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly List<string> checks=new List<string>();
    static void Check(bool passed,string name)
    {if(!passed)throw new Exception(name);checks.Add("PASS "+name);}
    static void Call(object target,string name)=>target.GetType().GetMethod(name,Hidden).Invoke(target,null);
    static Color32[] Capture(Camera camera,string name)
    {
        var previous=RenderTexture.active;
        var target=new RenderTexture(1400,1000,24);
        camera.targetTexture=target;camera.Render();RenderTexture.active=target;
        var image=new Texture2D(1400,1000,TextureFormat.RGB24,false);
        image.ReadPixels(new Rect(0,0,1400,1000),0,0);image.Apply();
        var pixels=image.GetPixels32();File.WriteAllBytes(Output+"/"+name+".png",image.EncodeToPNG());
        camera.targetTexture=null;RenderTexture.active=previous;
        UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(target);return pixels;
    }
    static void AssertPreview(PortalManager portal,PhysicalDoorOcclusion occlusion)
    {
        portal.UpdatePortalState();occlusion.Evaluate(Time.unscaledTime);
        Check(portal.PlacementPreview,"placement has independent full-model display");
        Check(!occlusion.AngleAvailable&&occlusion.FailClosed,"preview does not invent an angle or a verified door");
        Check(!occlusion.GetComponent<MeshRenderer>().enabled,"physical door mask cannot hide the preview");
        Check(!portal.transform.Find("PortalMask").gameObject.activeSelf,"preview disables aperture stencil writer");
        foreach(string name in new[]{"PrintedLandscape","DoorAssembly","RigidHingeCompensation_v32"})
        {
            var part=portal.transform.Find(name);
            Check(part!=null&&part.gameObject.activeInHierarchy,"preview includes "+name);
            Check(part.GetComponentsInChildren<Renderer>().Any(renderer=>renderer.enabled),name+" has visible renderers");
        }
        Check(!portal.transform.Find("DreamWorld").gameObject.activeSelf,"placement does not substitute the flower world for the printed landscape");
        var landscape=portal.transform.Find("PrintedLandscape");
        foreach(string category in new[]{"Base_","Building_","Steel_","Water_","Leaves_","Trunk_"})
            Check(landscape.Cast<Transform>().Any(part=>part.name.StartsWith(category)),"printed assembly contains "+category);
        Check(landscape.childCount==83,"all 32 printed parts, 50 tree parts and water are included");
        foreach(var renderer in landscape.GetComponentsInChildren<Renderer>())
            foreach(var material in renderer.sharedMaterials)
            {
                if(material.HasProperty("_StencilComp"))Check(material.GetInt("_StencilComp")==8,"landscape is not restricted to aperture");
                if(material.HasProperty("_UseClipPlane"))Check(material.GetFloat("_UseClipPlane")==0,"landscape is not sliced during placement");
            }
        Check(portal.DayDoorHinge.gameObject.activeInHierarchy&&!portal.NightDoorHinge.gameObject.activeInHierarchy,"preview shows one complete door leaf without overlapping duplicate");
    }
    public static void Run()
    {
        Directory.CreateDirectory(Output);checks.Clear();
        PlayerSettings.productName="12.12";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android,"com.suzume.portal.dec1212");
        AssetDatabase.SaveAssets();
        EditorSceneManager.OpenScene("Assets/Scenes/SuzumePortal.unity");
        var portal=UnityEngine.Object.FindObjectOfType<PortalManager>();portal.BuildPortal();
        portal.physicalOpeningOnly=true;portal.frameMode=PortalConfig.FrameMode.Hidden;portal.showDoorLeaf=false;
        var camera=Camera.main;camera.transform.SetPositionAndRotation(new Vector3(0,1.6f,3),Quaternion.identity);
        camera.fieldOfView=60;camera.aspect=1.4f;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.04f,.07f,.11f);
        var marker=new GameObject("整套模型预览检查").AddComponent<DoorCornerMarker>();Call(marker,"Start");
        var occlusion=new GameObject("实体门遮挡检查").AddComponent<PhysicalDoorOcclusion>();Call(occlusion,"Awake");occlusion.Initialize(portal);
        var panel=new GameObject("放置面板检查").AddComponent<PortalSettingsPanel>();Call(panel,"Awake");panel.Initialize(camera);panel.SetOpen(false);
        typeof(DoorCornerMarker).GetMethod("ProcessInput",Hidden).Invoke(marker,new object[]{default(PortalControllerInput.Hand),default(PortalControllerInput.Hand)});
        var before=Capture(camera,"01_未放置");panel.SetOpen(true);
        var ray=new Ray(camera.transform.position,camera.transform.forward);
        Check(panel.Dispatch("placeFrame",ray)&&marker.IsTuning,"real UI action creates an editable model without BLE or recognition");
        Check(!panel.IsOpen&&!panel.Window.gameObject.activeSelf,"placement hides the central settings panel");
        AssertPreview(portal,occlusion);
        var baseParts=portal.transform.Find("PrintedLandscape").Cast<Transform>().Where(part=>part.name.StartsWith("Base_")).Select(part=>part.GetComponent<Renderer>()).ToArray();
        var baseBounds=baseParts[0].bounds;foreach(var part in baseParts)baseBounds.Encapsulate(part.bounds);
        Check(Mathf.Abs(baseBounds.size.x-.5f)<.002f&&Mathf.Abs(baseBounds.size.z-.5f)<.002f,"printed base retains the known 500 mm diameter");
        var after=Capture(camera,"02_放置后完整模型");
        int different=0;
        for(int index=0;index<before.Length;index++)
            if(Math.Abs(before[index].r-after[index].r)+Math.Abs(before[index].g-after[index].g)+Math.Abs(before[index].b-after[index].b)>30)different++;
        Check(different>10000,"real rendered view changes by "+different+" pixels after placement");
        var children=portal.transform.Cast<Transform>().ToArray();var points=children.Select(child=>child.position).ToArray();var inverse=portal.transform.worldToLocalMatrix;
        Check(panel.Dispatch("moveRight",ray)&&panel.Dispatch("rotateRight",ray)&&panel.Dispatch("scaleMore",ray),"move rotation and scale operate during unobstructed preview");
        var delta=portal.transform.localToWorldMatrix*inverse;
        for(int index=0;index<children.Length;index++)Check(Vector3.Distance(children[index].position,delta.MultiplyPoint3x4(points[index]))<.0001f,"whole-model transform includes "+children[index].name);
        Check(panel.Dispatch("confirm",ray)&&marker.IsBrowsing,"lock completes without physical anchor hardware");
        portal.UpdatePortalState();occlusion.Evaluate(Time.unscaledTime);
        Check(!portal.PlacementPreview&&occlusion.GetComponent<MeshRenderer>().enabled,"lock restores normal door masking");
        Check(portal.transform.Find("PrintedLandscape").gameObject.activeInHierarchy,"locking keeps the complete landscape visible");
        var landscape=portal.transform.Find("PrintedLandscape");
        var fixedPositions=landscape.GetComponentsInChildren<Transform>().Select(part=>part.position).ToArray();
        portal.doorOpenAngle=55;portal.UpdatePortalState();
        Check(!portal.DayDoorHinge.gameObject.activeInHierarchy&&!portal.NightDoorHinge.gameObject.activeInHierarchy,"locked physical opening has no overlapping virtual leaf");
        var verification=new GameObject("门扇识别遮挡检查").AddComponent<DoorVisualVerification>();Call(verification,"Awake");
        verification.Evidence.SetContext("",0,marker.PlacementRevision,true,true,0,0);
        verification.Evidence.SubmitVision(10,30,true,"matched",10);
        occlusion.Evaluate(10);Check(occlusion.FailClosed,"one image cannot open the physical aperture");
        verification.Evidence.SubmitVision(10.1f,30,true,"matched",10.1f);
        occlusion.Evaluate(10.1f);
        Check(!occlusion.FailClosed&&occlusion.AngleSource=="independent_vision","successive image observations drive the physical leaf without a motor connection");
        var leafBefore=occlusion.GetComponent<MeshFilter>().sharedMesh.vertices;
        verification.Evidence.SubmitVision(10.2f,55,true,"matched",10.2f);occlusion.Evaluate(10.2f);
        var leafAfter=occlusion.GetComponent<MeshFilter>().sharedMesh.vertices;
        Check(leafBefore.Length==8&&leafAfter.Length==8&&leafBefore.Where((vertex,index)=>Vector3.Distance(vertex,leafAfter[index])>.001f).Any(),"recognized angle rotates the physical occlusion mesh");
        Check(landscape.GetComponentsInChildren<Transform>().Select((part,index)=>Vector3.Distance(part.position,fixedPositions[index])<.0001f).All(value=>value),"door angle does not move water trees or ring");
        Capture(camera,"04_锁定后景观保留");
        occlusion.Evaluate(11.8f);Check(occlusion.FailClosed&&!occlusion.AngleAvailable,"expired vision cannot keep an old open-door mask");
        UnityEngine.Object.DestroyImmediate(verification.gameObject);
        Check(portal.frameMode==PortalConfig.FrameMode.Hidden&&!portal.showDoorLeaf&&portal.physicalOpeningOnly,"preview preserves original display configuration");
        Check(panel.Dispatch("adjustFrame",ray),"saved model can be adjusted again");AssertPreview(portal,occlusion);
        camera.transform.position=portal.transform.TransformPoint(new Vector3(7,6,10));camera.transform.LookAt(portal.transform.TransformPoint(new Vector3(0,1,0)));
        Capture(camera,"03_侧面完整模型");
        FrameNavigationCheck.Run(panel,marker,portal,ray);checks.Add("PASS existing controller navigation and motor exclusion regression");
        SpatialPlacementCheck.Run(panel,marker,portal,camera);checks.Add("PASS world lock, follow, back-side adjustment and pending anchor regression");
        Call(panel,"OnDestroy");Call(occlusion,"OnDestroy");Call(marker,"OnDestroy");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        Environment.SetEnvironmentVariable("SUZUME_CONTROL_CHECK_OUTPUT",Output+"/control-check");FreeDoorControlCheck.Run();
        checks.Add("PASS motor protocol snapshot regression");
        File.WriteAllLines(Output+"/模型放置检查.txt",checks);
        Debug.Log("[ModelPlacementPreviewCheck] PASS "+checks.Count+" checks; offline rendering, no headset interaction or physical motor movement");
    }
}
