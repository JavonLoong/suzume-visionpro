using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor.SceneManagement;
using UnityEngine;

// Contract/geometry checks, not evidence of physical accuracy or headset speed.
public static class DoorLeafReferenceCheck
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly List<string> checks=new List<string>();
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);checks.Add("PASS "+why);}
    static object Call(object o,string n,params object[] a)=>o.GetType().GetMethod(n,Hidden).Invoke(o,a);
    static T Get<T>(object o,string n)=>(T)o.GetType().GetField(n,Hidden).GetValue(o);
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,Hidden).SetValue(o,v);
    static void Drain(IEnumerator root,Action step=null)
    {
        var stack=new Stack<IEnumerator>();stack.Push(root);var watch=System.Diagnostics.Stopwatch.StartNew();
        try{while(stack.Count>0){if(watch.Elapsed.TotalSeconds>90)throw new TimeoutException();var r=stack.Peek();if(!r.MoveNext()){(stack.Pop() as IDisposable)?.Dispose();continue;}if(r.Current is IEnumerator child)stack.Push(child);else{step?.Invoke();Thread.Sleep(1);}}}
        finally{while(stack.Count>0)(stack.Pop() as IDisposable)?.Dispose();}
    }
    static DoorLeafCandidateMath.Candidate Candidate(Vector2[] p)=>new DoorLeafCandidateMath.Candidate
    {available=true,geometryAvailable=true,corners=p,confidence=new[]{.8f,.81f,.82f,.83f},crop=new Rect(0,0,640,480)};
    static DoorLeafCandidateMath.Candidate Clone(DoorLeafCandidateMath.Candidate c)=>JsonUtility.FromJson<DoorLeafCandidateMath.Candidate>(JsonUtility.ToJson(c));
    sealed class Fake:IDoorLeafCandidateDetector
    {
        public DoorLeafCandidateMath.Candidate candidate;public int calls;public bool throwNested,disposed;
        public bool IsRunning{get;private set;}
        IEnumerator Work(){yield return null;if(throwNested)throw new InvalidOperationException("intentional nested detector failure");}
        public IEnumerator DetectAsync(byte[] data,int w,int h,Action<DoorLeafCandidateMath.Candidate> done,Func<bool> valid)
        {calls++;IsRunning=true;try{yield return Work();if(valid())done(candidate);}finally{IsRunning=false;}}
        public void Dispose(){disposed=true;}
    }
    static void MapChecks()
    {
        var p=new[]{new Vector2(100,60),new Vector2(220,65),new Vector2(210,350),new Vector2(105,345)};
        var source=Candidate(p);var dest=new Vector2[4];var score=new float[4];
        Check(DoorLeafReference.TryMap(source,640,480,dest,score),"valid moving leaf maps to reference rectangle");
        Check(dest[0]==p[3]&&dest[1]==p[2]&&dest[2]==p[0]&&dest[3]==p[1],"TL/TR/BR/BL converted to pose BL/BR/TL/TR");
        Check(score[0]==.83f&&score[1]==.82f&&score[2]==.8f&&score[3]==.81f,"confidence follows its corner");
        var alias=Clone(source);Check(DoorLeafReference.TryMap(alias,640,480,alias.corners,alias.confidence)&&alias.corners[0]==p[3]&&alias.corners[3]==p[1]&&alias.confidence[3]==.81f,"aliased output does not corrupt source order");
        void Reject(Action<DoorLeafCandidateMath.Candidate> change,string reason){var c=Clone(source);change(c);var before=(Vector2[])dest.Clone();Check(!DoorLeafReference.TryMap(c,640,480,dest,score),reason);Check(dest[0]==before[0]&&dest[3]==before[3],reason+" leaves output unchanged");}
        Reject(c=>c.available=false,"unavailable candidate rejected");Reject(c=>c.geometryAvailable=false,"unverified geometry rejected");
        Reject(c=>c.role="fixed_inner_opening","wrong geometry role rejected");Reject(c=>c.cornerOrder="BL_BR_TL_TR","wrong order contract rejected");
        Reject(c=>c.confidence[2]=.349f,"weak corner rejected");Reject(c=>c.confidence[1]=float.NaN,"NaN confidence rejected");
        Reject(c=>c.corners[0]=new Vector2(-1,2),"outside image rejected");Reject(c=>c.corners[1]=c.corners[3],"crossed/degenerate polygon rejected");
        Check(Mathf.Abs(DoorLeafReference.Width-.0453026727f)<1e-8f&&Mathf.Abs(DoorLeafReference.Height-.109324163f)<1e-8f,"reference uses rectangular STL face rather than hinge envelope or old opening size");
        Check(!source.precisionVerified&&!source.hingeIdentityVerified&&!source.usableAsAngleMeasurement,"placement mapping does not certify angle or measured precision");
    }
    static Vector2[] Project(DoorCameraFrame f,Vector3 position,Quaternion rotation)
    {
        var world=DoorQuadPlacement.Rectangle(position,rotation,DoorLeafReference.Width,DoorLeafReference.Height);
        var pose=new Vector2[4];for(int i=0;i<4;i++){var c=f.cameraToWorld.inverse.MultiplyPoint3x4(world[i]);pose[i]=new Vector2(f.cx+f.fx*c.x/c.z,f.cy-f.fy*c.y/c.z);}
        return new[]{pose[2],pose[3],pose[1],pose[0]};
    }
    static void FlowChecks()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/SuzumePortal.unity");var portal=UnityEngine.Object.FindObjectOfType<PortalManager>();portal.BuildPortal();
        var marker=new GameObject("门板定位流程检查").AddComponent<DoorCornerMarker>();Call(marker,"Start");
        var locator=new GameObject("门板识别流程检查").AddComponent<DoorAutoLocator>();locator.refineLeafPanel=false;Call(locator,"Awake");
        var detector=new Fake();Set(locator,"_leafDetector",detector);var previous=DoorAutoLocator.Detector;DoorAutoLocator.Detector=null;
        const string key="SuzumePortal.Calibration.V2";bool had=PlayerPrefs.HasKey(key);string prefs=PlayerPrefs.GetString(key,"");
        var pose=new Vector3(.012f,-.04f,.45f);var rotation=Quaternion.Euler(3,173,1);
        var frame=Get<DoorCameraFrame>(locator,"_frame");frame.width=640;frame.height=480;frame.fx=frame.fy=600;frame.cx=320;frame.cy=240;
        frame.rgba=new byte[640*480*4];frame.gray=new byte[640*480];frame.cameraToWorld=Matrix4x4.identity;frame.poseCorrected=true;frame.captureAge=.01f;
        var mode=typeof(DoorCornerMarker).GetNestedType("Mode",BindingFlags.NonPublic);var ray=new Ray(Vector3.zero,pose+rotation*Vector3.up*(DoorLeafReference.Height*.5f));
        void Start(){Set(marker,"_mode",Enum.Parse(mode,"Guide"));Check(locator.BeginGuided(ray),"explicit leaf search starts without legacy detector");frame.time=Time.unscaledTime;Set(locator,"_acquireColor",true);detector.candidate=Candidate(Project(frame,pose,rotation));}
        void Process(){Set(locator,"_processing",true);Drain((IEnumerator)Call(locator,"ProcessAsync",marker,locator.hint.Revision));}
        try
        {
            Check(locator.useLeafReference&&locator.ReferenceRole=="door_leaf_reference","current default targets unframed leaf");
            Start();Set(locator,"_acquireColor",false);int calls=detector.calls;Process();Check(detector.calls==calls&&Get<string>(locator,"_diagnosticGate")=="leaf_color_missing","retained old RGBA is not used for new grayscale capture");
            Start();frame.poseCorrected=false;Process();Check(detector.calls==calls&&Get<string>(locator,"_diagnosticGate")=="camera_pose","uncorrected exposure pose prevents false spatial placement");frame.poseCorrected=true;
            Start();frame.captureAge=float.NaN;Process();Check(detector.calls==calls,"unknown capture age rejected before inference");frame.captureAge=.01f;
            Start();frame.time=Time.unscaledTime-2;Process();Check(detector.calls==calls,"stale capture rejected before inference");
            Start();detector.throwNested=true;Process();Check(!Get<bool>(locator,"_processing")&&!detector.IsRunning&&Get<string>(locator,"_diagnosticGate")=="model_error","nested inference error releases buffer ownership and gives diagnosis");detector.throwNested=false;
            Start();bool cancelled=false;Set(locator,"_processing",true);Drain((IEnumerator)Call(locator,"ProcessAsync",marker,locator.hint.Revision),()=>{if(!cancelled){locator.CancelGuided();cancelled=true;}});
            Check(cancelled&&!marker.HasImageCandidate&&locator.stabilizer.ObservationCount==0&&!Get<bool>(locator,"_processing"),"cancelling while detector yields does not publish placement");
            Start();bool retarget=false;Set(locator,"_processing",true);Drain((IEnumerator)Call(locator,"ProcessAsync",marker,locator.hint.Revision),()=>{if(!retarget){locator.BeginGuided(ray);retarget=true;}});
            Check(retarget&&locator.stabilizer.ObservationCount==0,"retargeted request cannot publish old result");
            Start();int attempts=0;for(;attempts<12&&marker.CanRunGuided;attempts++){frame.time=Time.unscaledTime-.012f+attempts*.001f;Process();}
            Check(marker.IsEditing&&!marker.IsBrowsing&&portal.calibrationHidden,"stable synthetic leaf produces preview but requires explicit confirmation");
            Check(!Get<bool>(locator,"_refinementAttempted")&&!Get<bool>(locator,"_refinementApplied"),"legacy gray corner model never refines moving-leaf output");
            Check(Mathf.Abs(portal.portalWidth-DoorLeafReference.Width)<1e-6f&&Mathf.Abs(portal.portalHeight-DoorLeafReference.Height)<1e-6f,"preview uses actual rectangular face dimensions");
            Check(Vector3.Distance(portal.portalPosition,pose)<.0002f&&Quaternion.Angle(portal.portalRotation,rotation)<.2f,"known projected geometry returns same pose without corner mirroring");
            var task=(Task)Call(marker,"Confirm");Check(task.IsCompleted&&marker.IsBrowsing&&!portal.calibrationHidden&&!locator.hint.Active,"explicit confirm freezes current-session reference");
            int revision=marker.PlacementRevision;var fixedCorners=portal.GetWorldCorners();calls=detector.calls;
            detector.candidate=Candidate(Project(frame,pose+new Vector3(.08f,.01f,0),Quaternion.Euler(0,120,0)));frame.time=Time.unscaledTime;Process();
            Check(detector.calls==calls&&marker.PlacementRevision==revision,"later moved leaf does not trigger placement inference");
            var after=portal.GetWorldCorners();for(int i=0;i<4;i++)Check(after[i]==fixedCorners[i],"confirmed world corner remains fixed "+i);
            Check(!marker.ShowDetectedDoor(default,.2f,.3f),"diagnostic leaf cannot overwrite confirmed reference");
        }
        // In EditMode these objects were never active in a player lifecycle, so Unity
        // does not promise OnDestroy; exercise it explicitly, as Awake/Start above.
        finally{DoorAutoLocator.Detector=previous;Call(locator,"OnDestroy");UnityEngine.Object.DestroyImmediate(locator.gameObject);Call(marker,"OnDestroy");UnityEngine.Object.DestroyImmediate(marker.gameObject);if(had)PlayerPrefs.SetString(key,prefs);else PlayerPrefs.DeleteKey(key);PlayerPrefs.Save();}
        Check(detector.disposed,"locator disposes its leaf worker");
    }
    public static void Run()
    {
        checks.Clear();MapChecks();FlowChecks();
        typeof(GuidedDoorTrialCheck).GetMethod("FlowChecks",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);checks.Add("PASS legacy explicit opening-mode flow remains compatible");
        string output=Environment.GetEnvironmentVariable("SUZUME_LEAF_REFERENCE_OUTPUT");if(string.IsNullOrEmpty(output))throw new Exception("output required");Directory.CreateDirectory(output);
        File.WriteAllLines(Path.Combine(output,"门板定位流程检查.txt"),checks);Debug.Log("[DoorLeafReferenceCheck] PASS "+checks.Count+"; synthetic contracts only, no physical precision/headset FPS claim");
    }
    [Serializable] public class ReplayRow {public string name,gate;public bool found;public Vector2[] posePixels;public double milliseconds,maxSliceMilliseconds;public int modelPasses;public DoorPanelRefiner.Result panel;}
    [Serializable] public class ReplayReport {public bool syntheticCameraCalibration=true,physicalAccuracyCertified=false,headsetFpsMeasured=false;public List<ReplayRow> rows=new List<ReplayRow>();}
    public static void Replay()
    {
        string fixtures=Environment.GetEnvironmentVariable("SUZUME_LEAF_FIXTURES"),output=Environment.GetEnvironmentVariable("SUZUME_LEAF_REFERENCE_OUTPUT");
        if(string.IsNullOrEmpty(fixtures)||string.IsNullOrEmpty(output))throw new Exception("fixture/output path required");
        var manifest=JsonUtility.FromJson<DoorLeafRuntimeParityCheck.Manifest>(File.ReadAllText(Path.Combine(fixtures,"manifest.json")));
        var expected=JsonUtility.FromJson<DoorLeafCameraPipelineCheck.Report>(File.ReadAllText(Path.Combine(fixtures,"Unity实际门板通道_加速后第二次.json")));
        var report=new ReplayReport();EditorSceneManager.OpenScene("Assets/Scenes/SuzumePortal.unity");var portal=UnityEngine.Object.FindObjectOfType<PortalManager>();portal.BuildPortal();
        var marker=new GameObject("实拍定位入口回放").AddComponent<DoorCornerMarker>();Call(marker,"Start");
        var locator=new GameObject("实拍定位入口模型").AddComponent<DoorAutoLocator>();locator.refineLeafPanel=Environment.GetEnvironmentVariable("SUZUME_LEAF_EXPECT_PANEL")=="1";Call(locator,"Awake");
        var mode=typeof(DoorCornerMarker).GetNestedType("Mode",BindingFlags.NonPublic);var frame=Get<DoorCameraFrame>(locator,"_frame");
        bool burst=Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously;Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=true;
        try
        {
            for(int i=0;i<manifest.cases.Length;i++)
            {
                var c=manifest.cases[i];var prior=expected.results[i];Check(c.name==prior.name,"replay fixture identity "+c.name);
                frame.width=c.width;frame.height=c.height;frame.rgba=File.ReadAllBytes(Path.Combine(fixtures,c.rgba));frame.gray=new byte[c.width*c.height];
                // Deliberately synthetic calibration. Replay only checks wiring/order;
                // it cannot establish physical depth, pose or the camera exposure timing.
                frame.cameraToWorld=Matrix4x4.identity;frame.fx=frame.fy=c.width;frame.cx=c.width*.5f;frame.cy=c.height*.5f;frame.poseCorrected=true;frame.captureAge=.01f;
                Vector2 centre=Vector2.zero;foreach(var v in prior.candidate.corners)centre+=v*.25f;
                var ray=new Ray(Vector3.zero,new Vector3((centre.x-frame.cx)/frame.fx,(frame.cy-centre.y)/frame.fy,1));
                Set(marker,"_mode",Enum.Parse(mode,"Guide"));Check(locator.BeginGuided(ray),"real model opens via placement entry "+c.name);frame.time=Time.unscaledTime;Set(locator,"_acquireColor",true);Set(locator,"_processing",true);
                Drain((IEnumerator)Call(locator,"ProcessAsync",marker,locator.hint.Revision));var actual=Get<Vector2[]>(locator,"_pixels");var detector=Get<IDoorLeafCandidateDetector>(locator,"_leafDetector") as DoorLeafCandidateDetector;
                var mapped=new Vector2[4];bool found=DoorLeafReference.TryMap(prior.candidate,c.width,c.height,mapped,new float[4]);
                var panel=locator.LastLeafRefinement;
                if(panel!=null&&(panel.accepted||panel.boundaryApplied)){mapped[0]=panel.corners[3];mapped[1]=panel.corners[2];mapped[2]=panel.corners[0];mapped[3]=panel.corners[1];}
                Check(!Get<bool>(locator,"_processing")&&!detector.IsRunning&&Get<string>(locator,"_diagnosticGate")!="model_error","real inference releases processing ownership "+c.name);
                if(found){for(int k=0;k<4;k++)Check(Vector2.Distance(actual[k],mapped[k])<.05f,"real model corner reaches solver in correct order "+c.name+"/"+k);}
                else Check(Get<string>(locator,"_diagnosticGate")=="not_detected"&&locator.stabilizer.ObservationCount==0&&panel==null,"negative cannot enter refinement or pose stabilization "+c.name);
                Check(!marker.IsBrowsing&&marker.PlacementRevision==0,"single image never auto-confirms "+c.name);
                if(locator.refineLeafPanel&&found)Check(panel!=null,"explicit placement ran panel refinement "+c.name);
                report.rows.Add(new ReplayRow{name=c.name,gate=Get<string>(locator,"_diagnosticGate"),found=found,posePixels=(Vector2[])actual.Clone(),milliseconds=detector.LastMilliseconds,maxSliceMilliseconds=detector.MaximumSliceMilliseconds,modelPasses=detector.LastPasses,panel=panel});
                Debug.Log("[DoorLeafReferenceReplay] "+c.name+" gate="+Get<string>(locator,"_diagnosticGate")+" found="+found);
            }
        }
        finally{Unity.Burst.BurstCompiler.Options.EnableBurstCompileSynchronously=burst;Call(locator,"OnDestroy");UnityEngine.Object.DestroyImmediate(locator.gameObject);Call(marker,"OnDestroy");UnityEngine.Object.DestroyImmediate(marker.gameObject);File.WriteAllText(Path.Combine(output,"实拍定位入口回放.json"),JsonUtility.ToJson(report,true));}
        Check(report.rows.Count==19,"all real/negative replay fixtures reached production placement code");
        File.WriteAllLines(Path.Combine(output,"实拍定位入口检查.txt"),checks);
    }
    public static void RunAll(){Run();Replay();DoorAngleEvidenceCheck.RunRegression();Debug.Log("[DoorLeafReferenceRound16] COMPLETE; no APK built or headset FPS measured");}
}
