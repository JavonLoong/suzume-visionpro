using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Object=UnityEngine.Object;

public static class PhysicalDoorOcclusionTrialCheck
{
    static string Out{get{string env=Environment.GetEnvironmentVariable("SUZUME_CHECK_OUTPUT");return string.IsNullOrEmpty(env)?"Builds/door-occlusion-trial-check":env;}}
    const string Key="SuzumePortal.PhysicalLeafSync.V1";
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly List<string> results=new List<string>();
    static void Check(bool v,string label){if(!v)throw new Exception("Door occlusion: "+label);results.Add("PASS "+label);}
    public static void BuildChecked(){Run();BuildPicoApk.BuildSeparateTrial();}
    public static void EnsureMaterial()
    {
        var shader=Shader.Find("Suzume/PhysicalDoorLeafMask");Check(shader!=null,"physical leaf shader found");
        const string path="Assets/Resources/DoorMark/PhysicalDoorLeafMask.mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(material==null){material=new Material(shader);AssetDatabase.CreateAsset(material,path);}else material.shader=shader;
        material.SetFloat("_StencilPass",0);material.SetFloat("_DepthTest",4);
        material.enableInstancing=true;EditorUtility.SetDirty(material);AssetDatabase.SaveAssets();
        Check(!UnityEditor.ShaderUtil.ShaderHasError(shader),"physical leaf shader compiles");
    }
    public static void Run()
    {
        Directory.CreateDirectory(Out);results.Clear();EnsureMaterial();
        bool existed=PlayerPrefs.HasKey(Key);string previous=PlayerPrefs.GetString(Key,"");
        try {Geometry();CalibrationAndUI();Rendering();DepthRendering();SpatialPreview();}
        finally{if(existed)PlayerPrefs.SetString(Key,previous);else PlayerPrefs.DeleteKey(Key);PlayerPrefs.Save();}
        File.WriteAllLines(Out+"/checks.txt",results);Debug.Log("[PhysicalDoorOcclusionTrialCheck] ALL CHECKS PASSED "+results.Count);
    }
    static Vector3[] Opening()=>new[]{new Vector3(.025f,-.055f,0),new Vector3(-.025f,-.055f,0),new Vector3(.025f,.055f,0),new Vector3(-.025f,.055f,0)};
    static void Geometry()
    {
        var p=Opening();var closed=PhysicalDoorLeafGeometry.Vertices(p,0,true,true,0,0);
        for(int i=0;i<4;i++)Check((closed[i]-p[i]).magnitude<1e-6f,"closed corner "+i);
        foreach(bool left in new[]{true,false})foreach(bool toward in new[]{true,false})
        {
            var open=PhysicalDoorLeafGeometry.Vertices(p,90,left,toward,0,0);int hinge=left?0:1,tip=left?1:0;
            Check((open[hinge]-p[hinge]).magnitude<1e-6f,"hinge stays still "+left+" "+toward);
            Check(Mathf.Abs(Vector3.Distance(open[0],open[1])-.05f)<1e-6f,"rigid width "+left+" "+toward);
            Check((toward?open[tip].z>0:open[tip].z<0),"opening direction "+left+" "+toward);
        }
        var q=Quaternion.Euler(12,35,9);var moved=new Vector3[4];for(int i=0;i<4;i++)moved[i]=q*p[i]+new Vector3(1,2,3);
        var a=PhysicalDoorLeafGeometry.Vertices(p,48,true,true,.002f,.0005f,.003f,.001f);
        var b=PhysicalDoorLeafGeometry.Vertices(moved,48,true,true,.002f,.0005f,.003f,.001f);
        for(int i=0;i<8;i++)Check((q*a[i]+new Vector3(1,2,3)-b[i]).magnitude<1e-5f,"world-space rigid geometry "+i);
        Check(PhysicalDoorLeafGeometry.Vertices(new Vector3[4],0,true,true,0,0)==null,"degenerate opening rejected");
    }
    static string last;
    static void Reply(ServoDeskProtocol p,string value,float time){p.Feed(last.Split('|')[0]+"|OK|"+value+"\n",time);}
    static void Ready(ServoDeskProtocol p,int position)
    {float now=Time.unscaledTime;p.Connected(now);Reply(p,"ServoDesk2",now);Reply(p,"1",now);Reply(p,position.ToString(),now);}
    static void CalibrationAndUI()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/SuzumePortal.unity");
        var portal=Object.FindObjectOfType<PortalManager>();portal.calibrationHidden=false;
        var link=new GameObject("DoorSyncTestBLE").AddComponent<PicoDoorBleLink>();typeof(PicoDoorBleLink).GetMethod("Awake",Hidden).Invoke(link,null);
        typeof(PicoDoorBleLink).GetProperty("IsServo").SetValue(link,true);typeof(PicoDoorBleLink).GetProperty("DeviceAddress").SetValue(link,"TEST-BOARD");
        var sent=new List<string>();link.Servo.Transmit+=v=>{last=v;sent.Add(v);};Ready(link.Servo,1500);
        PlayerPrefs.DeleteKey(Key);
        var sync=new GameObject("DoorSyncTest").AddComponent<PhysicalDoorOcclusion>();
        // Awake is not guaranteed in editor when not playing.
        if(PhysicalDoorOcclusion.Instance!=sync)typeof(PhysicalDoorOcclusion).GetMethod("Awake",Hidden).Invoke(sync,null);
        sync.Initialize(portal);sync.Evaluate(Time.unscaledTime);Check(sync.FailClosed,"uncalibrated hides VR");
        int before=sent.Count;Check(sync.Capture(false),"capture closed");Check(!sync.Capture(true),"same-position open rejected");Check(sent.Count==before,"teaching never sends motor command");
        Ready(link.Servo,2167);Check(sync.Capture(true)&&sync.Settings.Valid,"capture physical 90-degree point");
        Check(sync.Settings.TryAngle("test-board",1,1833,out float angle)&&Mathf.Abs(angle-45)<.1f,"intermediate angle from position");
        Check(!sync.Settings.TryAngle("OTHER",1,1833,out _)&&!sync.Settings.TryAngle("TEST-BOARD",3,1833,out _),"board and mode binding");
        Check(!sync.Settings.TryAngle("TEST-BOARD",1,500,out _),"out-of-calibrated-range closes VR");
        sync.Evaluate(Time.unscaledTime);Check(!sync.FailClosed&&Mathf.Abs(sync.DoorAngle-90)<.01f,"fresh actual position drives mask");
        Check(sync.GetComponent<Renderer>().sharedMaterial.GetFloat("_StencilPass")==2&&sync.GetComponent<Renderer>().sharedMaterial.GetFloat("_DepthTest")==4,"tracked leaf clears stencil on 3D prism with depth test");
        sync.Evaluate(Time.unscaledTime+1.25f);Check(sync.FailClosed,"stale (>1.2s) feedback hides VR");
        Check(sync.GetComponent<Renderer>().sharedMaterial.GetFloat("_StencilPass")==2&&sync.GetComponent<Renderer>().sharedMaterial.GetFloat("_DepthTest")==8,"stale fallback erases opening regardless of depth");
        Check(link.Servo.TrackPosition,"position tracking enabled");
        float pollNow=Time.unscaledTime+1;before=sent.Count;link.Servo.Tick(pollNow);
        Check(sent.Count==before+1&&last.Contains("|Q\n"),"tracking polls position only");
        link.Servo.Tick(pollNow+.1f);Check(sent.Count==before+1,"only one pending tracking query");
        Reply(link.Servo,"2167",pollNow+.11f);link.Servo.Tick(pollNow+.12f);
        Check(sent.Count==before+2&&last.Contains("|Q\n"),"tracking resumes after reply");
        Ready(link.Servo,2167);sync.Evaluate(Time.unscaledTime);
        var restored=JsonUtility.FromJson<PhysicalDoorOcclusion.Calibration>(PlayerPrefs.GetString(Key));Check(restored.Valid&&restored.open90==2167,"software calibration roundtrip");
        restored.closed=2167;restored.open90=1500;Check(restored.TryAngle("TEST-BOARD",1,1833,out angle)&&Mathf.Abs(angle-45)<.1f,"reverse position direction mapping");
        var cam=Camera.main;cam.transform.SetPositionAndRotation(new Vector3(0,.2f,1),Quaternion.identity);
        var panel=new GameObject("DoorSyncPanelTest").AddComponent<PortalSettingsPanel>();typeof(PortalSettingsPanel).GetMethod("Awake",Hidden).Invoke(panel,null);panel.Initialize(cam);panel.SetOpen(true);
        var ray=new Ray(cam.transform.position,cam.transform.forward);Check(panel.Dispatch("syncPage",ray)&&panel.Page==6,"sync page entry");
        before=sent.Count;Check(panel.Dispatch("syncRight",ray)&&!sync.Settings.left,"hinge selection");Check(panel.Dispatch("syncAway",ray)&&!sync.Settings.toward,"opening direction selection");
        Check(panel.Dispatch("syncThicknessPlus",ray)&&sync.Settings.thicknessMm==2.5f,"thickness control");Check(panel.Dispatch("syncMarginPlus",ray)&&sync.Settings.marginMm==.75f,"edge margin control");
        Check(panel.Dispatch("syncHingePlus",ray)&&sync.Settings.hingeOffsetMm==.5f,"hinge offset control");Check(panel.Dispatch("syncDepthMinus",ray)&&sync.Settings.depthOffsetMm==-.5f,"depth offset control");
        Check(sent.Count==before,"all geometry settings send no motor commands");
        foreach(Transform child in panel.transform.Find("FloatingSettings"))
        {
            if(!child.gameObject.activeSelf||!child.name.StartsWith("sync"))continue;
            object[] args={new Ray(cam.transform.position,(child.position-cam.transform.position).normalized),Vector3.zero};
            Check((string)typeof(PortalSettingsPanel).GetMethod("Hit",Hidden).Invoke(panel,args)==child.name,"controller hit "+child.name);
            Check(child.GetComponent<Renderer>().sharedMaterial.mainTexture!=null,"button texture "+child.name);
        }
        cam.fieldOfView=65;cam.aspect=1.4f;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.08f,.11f,.15f);
        var image=Snapshot(cam,1680,1200);File.WriteAllBytes(Out+"/门板遮挡设置_模拟预览.png",image.EncodeToPNG());Object.DestroyImmediate(image);
        link.Servo.Disconnect();sync.Evaluate(Time.unscaledTime);Check(sync.FailClosed,"disconnect hides VR");Check(!panel.Can("syncClosed"),"cannot teach without position");
        Object.DestroyImmediate(panel.gameObject);Object.DestroyImmediate(sync.gameObject);Object.DestroyImmediate(link.gameObject);
    }
    static Mesh MakeMesh(Vector3[] vertices,int[] triangles)
    {var m=new Mesh();m.vertices=vertices;m.triangles=triangles;var colors=new Color[vertices.Length];for(int i=0;i<colors.Length;i++)colors[i]=Color.white;m.colors=colors;m.RecalculateNormals();m.RecalculateBounds();return m;}
    static GameObject MeshObject(string name,Mesh mesh,Material material)
    {var g=new GameObject(name);g.AddComponent<MeshFilter>().sharedMesh=mesh;g.AddComponent<MeshRenderer>().sharedMaterial=material;return g;}
    static Texture2D Snapshot(Camera camera,int w,int h)
    {
        var rt=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32);rt.antiAliasing=1;rt.Create();camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
        var image=new Texture2D(w,h,TextureFormat.RGBA32,false);image.ReadPixels(new Rect(0,0,w,h),0,0);image.Apply();camera.targetTexture=null;RenderTexture.active=null;rt.Release();Object.DestroyImmediate(rt);return image;
    }
    // Independent ray/triangle oracle, including both sides, for rendered visibility.
    static bool Triangle(Ray ray,Vector3 a,Vector3 b,Vector3 c)
    {
        var e1=b-a;var e2=c-a;var h=Vector3.Cross(ray.direction,e2);float det=Vector3.Dot(e1,h);if(Mathf.Abs(det)<1e-9f)return false;
        var s=ray.origin-a;float u=Vector3.Dot(s,h)/det;if(u<0||u>1)return false;var q=Vector3.Cross(s,e1);float v=Vector3.Dot(ray.direction,q)/det;
        return v>=0&&u+v<=1&&Vector3.Dot(e2,q)/det>0;
    }
    static bool Hit(Ray ray,Vector3[] v,int[] t){for(int i=0;i<t.Length;i+=3)if(Triangle(ray,v[t[i]],v[t[i+1]],v[t[i+2]]))return true;return false;}
    static void Rendering()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var p=Opening();int[] quad={0,2,1,1,2,3};
        var maskMat=new Material(Shader.Find("Suzume/PortalMask"));var leafMat=new Material(Shader.Find("Suzume/PhysicalDoorLeafMask"));var dreamMat=new Material(Shader.Find("Suzume/PortalTarget"));
        dreamMat.SetColor("_Color",new Color(.05f,.65f,1,1));dreamMat.SetFloat("_Unlit",1);dreamMat.SetFloat("_UseClipPlane",0);dreamMat.SetFloat("_WindStrength",0);dreamMat.SetFloat("_StencilComp",3);
        var maskMesh=MakeMesh(p,quad);MeshObject("Opening",maskMesh,maskMat);
        var leafMesh=MakeMesh(PhysicalDoorLeafGeometry.Vertices(p,0,true,true,.002f,.0005f),PhysicalDoorLeafGeometry.Triangles);MeshObject("Leaf",leafMesh,leafMat);
        var back=new[]{new Vector3(1,-1,-.2f),new Vector3(-1,-1,-.2f),new Vector3(1,1,-.2f),new Vector3(-1,1,-.2f)};var backMesh=MakeMesh(back,quad);MeshObject("VR color",backMesh,dreamMat);
        var camera=new GameObject("RenderTestCamera").AddComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;camera.nearClipPlane=.01f;camera.farClipPlane=2;camera.fieldOfView=36;camera.aspect=1;camera.allowHDR=false;camera.allowMSAA=false;
        const int size=512;var counts=new List<string>{"angle,head_x_m,visible_pixels,checked_pixels,mismatches"};
        foreach(float head in new[]{-.04f,-.032f,0,.032f,.04f})foreach(float angle in new[]{0f,30f,60f,90f})
        {
            camera.transform.position=new Vector3(head,0,.25f);camera.transform.LookAt(Vector3.zero);
            var leaf=PhysicalDoorLeafGeometry.Vertices(p,angle,true,true,.002f,.0005f);leafMesh.vertices=leaf;leafMesh.RecalculateBounds();
            var image=Snapshot(camera,size,size);var pixels=image.GetPixels32();int visible=0,checkedPixels=0,wrong=0,outside=0;
            for(int y=2;y<size-2;y++)for(int x=2;x<size-2;x++)
            {
                bool actual=pixels[y*size+x].a>127;if(actual)visible++;
                var ray=camera.ScreenPointToRay(new Vector3((x+.5f)*camera.pixelWidth/size,(y+.5f)*camera.pixelHeight/size,0));
                bool inside=Hit(ray,p,quad),expected=inside&&!Hit(ray,leaf,PhysicalDoorLeafGeometry.Triangles);
                // Ignore a 2-pixel silhouette boundary; test only stable interior regions.
                bool stable=true;
                foreach(var delta in new[]{new Vector2(-2,0),new Vector2(2,0),new Vector2(0,-2),new Vector2(0,2)})
                {var r=camera.ViewportPointToRay(new Vector3((x+.5f+delta.x)/size,(y+.5f+delta.y)/size,0));if((Hit(r,p,quad)&&!Hit(r,leaf,PhysicalDoorLeafGeometry.Triangles))!=expected){stable=false;break;}}
                if(!stable)continue;checkedPixels++;if(actual!=expected)wrong++;if(actual&&!inside)outside++;
            }
            Check(wrong==0&&outside==0,"render/ray match angle="+angle+" view="+head+" mismatch="+wrong);
            if(angle==0)Check(visible==0,"closed alpha stays transparent view="+head);
            if(angle==90&&head==0)Check(visible>1000,"open door reveals VR");
            counts.Add(angle+","+head+","+visible+","+checkedPixels+","+wrong);
            File.WriteAllBytes(Out+"/render_"+angle+"_"+head.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture)+".png",image.EncodeToPNG());Object.DestroyImmediate(image);
        }
        File.WriteAllLines(Out+"/render-check.csv",counts);
        Object.DestroyImmediate(maskMat);Object.DestroyImmediate(leafMat);Object.DestroyImmediate(dreamMat);Object.DestroyImmediate(maskMesh);Object.DestroyImmediate(leafMesh);Object.DestroyImmediate(backMesh);
    }
    static float TriangleDepth(Ray ray,Vector3 a,Vector3 b,Vector3 c)
    {
        var e1=b-a;var e2=c-a;var h=Vector3.Cross(ray.direction,e2);float det=Vector3.Dot(e1,h);if(Mathf.Abs(det)<1e-9f)return float.PositiveInfinity;
        var s=ray.origin-a;float u=Vector3.Dot(s,h)/det;if(u<0||u>1)return float.PositiveInfinity;var q=Vector3.Cross(s,e1);float v=Vector3.Dot(ray.direction,q)/det;
        float t=Vector3.Dot(e2,q)/det;return v>=0&&u+v<=1&&t>0?t:float.PositiveInfinity;
    }
    static float Depth(Ray ray,Vector3[] v,int[] t)
    {float d=float.PositiveInfinity;for(int i=0;i<t.Length;i+=3)d=Mathf.Min(d,TriangleDepth(ray,v[t[i]],v[t[i+1]],v[t[i+2]]));return d;}
    static void DepthRendering()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        int[] quad={0,2,1,1,2,3};var p=Opening();
        var openingMat=new Material(Shader.Find("Suzume/PortalMask"));var leafMat=new Material(Shader.Find("Suzume/PhysicalDoorLeafMask"));
        var targetMat=new Material(Shader.Find("Suzume/PortalTarget"));
        targetMat.SetColor("_Color",new Color(.95f,.38f,.08f,1));targetMat.SetFloat("_Unlit",1);targetMat.SetFloat("_WindStrength",0);
        // Use the actual behind-opening clip plane as in the application.
        targetMat.SetFloat("_UseClipPlane",1);targetMat.SetVector("_ClipPlane",new Vector4(0,0,-1,0));targetMat.SetFloat("_StencilComp",3);
        var openingMesh=MakeMesh(p,quad);MeshObject("DepthOpening",openingMesh,openingMat);
        var leaf=PhysicalDoorLeafGeometry.Vertices(p,60,true,false,.002f,0);
        var leafMesh=MakeMesh(leaf,PhysicalDoorLeafGeometry.Triangles);MeshObject("DepthLeaf",leafMesh,leafMat);
        var target=new[]{new Vector3(.12f,-.12f,-.025f),new Vector3(-.12f,-.12f,-.025f),new Vector3(.12f,.12f,-.025f),new Vector3(-.12f,.12f,-.025f)};
        var targetMesh=MakeMesh(target,quad);MeshObject("DepthVirtualSurface",targetMesh,targetMat);
        var camera=new GameObject("ParallelEyeCamera").AddComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;
        camera.nearClipPlane=.01f;camera.farClipPlane=2;camera.fieldOfView=42;camera.aspect=1;camera.allowHDR=false;camera.allowMSAA=false;
        const int size=384;var rows=new List<string>{"head_x_m,head_y_m,head_z_m,target_z_m,front_visible,behind_hidden,checked,mismatched"};
        int frontAll=0,behindAll=0;Vector2[] offsets={new Vector2(-2,0),new Vector2(2,0),new Vector2(0,-2),new Vector2(0,2)};
        // Same orientation for both eyes, plus vertical and near/far head movement.
        Vector3[] eyes={new Vector3(-.032f,0,.25f),new Vector3(.032f,0,.25f),new Vector3(0,0,.25f),new Vector3(0,.035f,.25f),new Vector3(0,-.035f,.25f),new Vector3(0,0,.18f),new Vector3(0,0,.35f)};
        foreach(var eye in eyes)foreach(float z in new[]{-.008f,-.025f,-.09f})
        {
            camera.transform.SetPositionAndRotation(eye,Quaternion.Euler(0,180,0));
            for(int i=0;i<4;i++)target[i].z=z;targetMesh.vertices=target;targetMesh.RecalculateBounds();
            var image=Snapshot(camera,size,size);var pixels=image.GetPixels32();int front=0,behind=0,wrong=0,count=0;
            bool Expected(float x,float y)
            {var ray=camera.ViewportPointToRay(new Vector3(x/size,y/size,0));return Hit(ray,p,quad)&&Depth(ray,target,quad)<Depth(ray,leaf,PhysicalDoorLeafGeometry.Triangles);}
            for(int y=2;y<size-2;y++)for(int x=2;x<size-2;x++)
            {
                bool expected=Expected(x+.5f,y+.5f),stable=true;
                foreach(var delta in offsets)if(Expected(x+.5f+delta.x,y+.5f+delta.y)!=expected){stable=false;break;}
                if(!stable)continue;count++;bool actual=pixels[y*size+x].a>127;if(expected!=actual)wrong++;
                var ray=camera.ViewportPointToRay(new Vector3((x+.5f)/size,(y+.5f)/size,0));float leafDepth=Depth(ray,leaf,PhysicalDoorLeafGeometry.Triangles);
                if(!Hit(ray,p,quad)||float.IsInfinity(leafDepth))continue;
                float targetDepth=Depth(ray,target,quad);
                if(targetDepth<leafDepth-.0002f&&actual)front++;
                if(targetDepth>leafDepth+.0002f&&!actual)behind++;
            }
            Check(wrong==0,"depth comparison eye="+eye+" targetZ="+z+" mismatch="+wrong);
            frontAll+=front;behindAll+=behind;rows.Add(eye.x+","+eye.y+","+eye.z+","+z+","+front+","+behind+","+count+","+wrong);
            string suffix=Array.IndexOf(eyes,eye)+"_"+z.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture);
            File.WriteAllBytes(Out+"/depth_"+suffix+".png",image.EncodeToPNG());Object.DestroyImmediate(image);
        }
        Check(frontAll>1000,"virtual fragments in FRONT of door remain visible within opening");
        Check(behindAll>1000,"virtual fragments BEHIND door remain transparent for passthrough");
        // A missing-feedback fallback must hide even virtual fragments in front of its proxy plane.
        camera.transform.SetPositionAndRotation(new Vector3(0,0,.25f),Quaternion.Euler(0,180,0));
        var fallback=PhysicalDoorLeafGeometry.Vertices(p,0,true,true,0,.0005f);leafMesh.vertices=fallback;leafMesh.RecalculateBounds();
        // Temporarily allow a front-of-opening virtual surface to prove the stencil fail-safe,
        // rather than accidentally relying on the ordinary behind-opening clip plane.
        targetMat.SetFloat("_UseClipPlane",0);
        for(int i=0;i<4;i++)target[i].z=.008f;targetMesh.vertices=target;targetMesh.RecalculateBounds();
        leafMat.SetFloat("_StencilPass",2);leafMat.SetFloat("_DepthTest",8);
        var stopped=Snapshot(camera,size,size);int leaked=0;foreach(var pixel in stopped.GetPixels32())if(pixel.a>127)leaked++;
        Check(leaked==0,"fail-closed clears all virtual depth layers");Object.DestroyImmediate(stopped);
        File.WriteAllLines(Out+"/depth-check.csv",rows);
        Object.DestroyImmediate(openingMat);Object.DestroyImmediate(leafMat);Object.DestroyImmediate(targetMat);Object.DestroyImmediate(openingMesh);Object.DestroyImmediate(leafMesh);Object.DestroyImmediate(targetMesh);
    }
    public static void SpatialPreview()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var p=Opening();int[] quad={0,2,1,1,2,3};
        var mask=new Material(Shader.Find("Suzume/PortalMask"));var depth=new Material(Shader.Find("Suzume/PhysicalDoorLeafMask"));
        var white=new Material(Shader.Find("Standard"));white.color=new Color(.85f,.83f,.75f);white.SetFloat("_Glossiness",.1f);white.renderQueue=1999;
        white.EnableKeyword("_EMISSION");white.SetColor("_EmissionColor",new Color(.34f,.32f,.27f));
        var orange=new Material(Shader.Find("Suzume/PortalTarget"));orange.SetColor("_Color",new Color(1,.42f,.06f));orange.SetFloat("_UseClipPlane",1);orange.SetVector("_ClipPlane",new Vector4(0,0,-1,0));orange.SetFloat("_WindStrength",0);orange.SetFloat("_Unlit",0);
        var blue=new Material(orange);blue.SetColor("_Color",new Color(.05f,.65f,1));
        var opening=MakeMesh(p,quad);MeshObject("Preview aperture",opening,mask);
        var leaf=MakeMesh(PhysicalDoorLeafGeometry.Vertices(p,60,true,false,.002f,0),PhysicalDoorLeafGeometry.Triangles);
        MeshObject("Real door depth",leaf,depth);
        // The white copy is a visible stand-in for the camera image, ONLY in this editor illustration.
        MeshObject("Physical door illustration",leaf,white);
        void Cube(string name,Vector3 position,Vector3 size,Material mat)
        {var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=name;g.transform.position=position;g.transform.localScale=size;g.GetComponent<Renderer>().sharedMaterial=mat;}
        Cube("Frame left",new Vector3(.028f,0,0),new Vector3(.006f,.122f,.006f),white);
        Cube("Frame right",new Vector3(-.028f,0,0),new Vector3(.006f,.122f,.006f),white);
        Cube("Frame top",new Vector3(0,.058f,0),new Vector3(.05f,.006f,.006f),white);
        Cube("Frame bottom",new Vector3(0,-.058f,0),new Vector3(.05f,.006f,.006f),white);
        Cube("Virtual near cube",new Vector3(.014f,.018f,-.009f),new Vector3(.012f,.015f,.009f),orange);
        Cube("Virtual far cube",new Vector3(.014f,-.018f,-.06f),new Vector3(.024f,.023f,.016f),blue);
        Cube("Virtual far left cube",new Vector3(-.018f,-.018f,-.06f),new Vector3(.02f,.023f,.016f),blue);
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.55f,.55f,.55f);var light=new GameObject("Preview light").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1;light.transform.rotation=Quaternion.Euler(35,160,0);
        var camera=new GameObject("Spatial preview camera").AddComponent<Camera>();camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.10f,.14f,.18f);camera.nearClipPlane=.01f;camera.farClipPlane=3;camera.fieldOfView=40;camera.aspect=1;
        camera.transform.position=new Vector3(-.025f,.025f,.18f);camera.transform.LookAt(new Vector3(0,0,-.01f));
        foreach(bool old in new[]{false,true})
        {
            depth.SetFloat("_StencilPass",old?2:0);depth.SetFloat("_DepthTest",old?8:4);
            var im=Snapshot(camera,900,900);File.WriteAllBytes(Out+(old?"/旧投影遮挡_示意.png":"/三维深度遮挡_示意.png"),im.EncodeToPNG());Object.DestroyImmediate(im);
        }
        Object.DestroyImmediate(mask);Object.DestroyImmediate(depth);Object.DestroyImmediate(white);Object.DestroyImmediate(orange);Object.DestroyImmediate(blue);Object.DestroyImmediate(opening);Object.DestroyImmediate(leaf);
    }
}
