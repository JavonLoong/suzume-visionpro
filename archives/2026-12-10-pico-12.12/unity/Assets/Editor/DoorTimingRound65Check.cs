using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using UnityEditor.SceneManagement;
using UnityEngine;

// Controlled scheduler delay verifies accounting, not real headset performance.
public static class DoorTimingRound65Check
{
    const BindingFlags Fields=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    [Serializable] public class Row
    {
        public bool corrected,clockRunningDuringPoseWait;
        public float reportedMs,controlledWaitMs,wallMs;
        public string gate;
        public Vector2[] corners;
        public Vector3 position;
        public Quaternion rotation;
        public int observations;
    }
    [Serializable] public class Report
    {
        public string scope="crop_ready_to_diagnostic";
        public bool controlledDelayOnly=true,headsetTested=false;
        public List<Row> rows=new List<Row>();
        public List<string> checks=new List<string>();
    }
    static Report report;
    static object Call(object o,string n,params object[] a)=>o.GetType().GetMethod(n,Fields).Invoke(o,a);
    static T Get<T>(object o,string n)=>(T)o.GetType().GetField(n,Fields).GetValue(o);
    static void Set(object o,string n,object v)=>o.GetType().GetField(n,Fields).SetValue(o,v);
    static void Check(bool value,string message){if(!value)throw new Exception(message);report.checks.Add(message);}
    sealed class ImmediateDetector:IDoorLeafCandidateDetector
    {
        public DoorLeafCandidateMath.Candidate candidate;
        public bool completed;
        public bool IsRunning=>false;
        public IEnumerator DetectAsync(byte[] data,int w,int h,Action<DoorLeafCandidateMath.Candidate> done,Func<bool> valid)
        {if(valid())done(candidate);completed=true;yield break;}
        public void Dispose(){}
    }
    static Vector2[] Project(DoorCameraFrame f,Vector3 p,Quaternion r)
    {
        var world=DoorQuadPlacement.Rectangle(p,r,DoorLeafReference.Width,DoorLeafReference.Height);
        var q=new Vector2[4];for(int i=0;i<4;i++){var c=f.cameraToWorld.inverse.MultiplyPoint3x4(world[i]);q[i]=new Vector2(f.cx+f.fx*c.x/c.z,f.cy-f.fy*c.y/c.z);}
        return new[]{q[2],q[3],q[1],q[0]};
    }
    static Row Sample(bool corrected)
    {
        EditorSceneManager.OpenScene("Assets/Scenes/SuzumePortal.unity");
        UnityEngine.Object.FindObjectOfType<PortalManager>().BuildPortal();
        var marker=new GameObject("计时定位检查").AddComponent<DoorCornerMarker>();Call(marker,"Start");
        var diagnostics=new GameObject("计时记录检查").AddComponent<DoorVisionDiagnostics>();diagnostics.Awake();
        var go=new GameObject("计时实际流程");Component locator=corrected?(Component)go.AddComponent<DoorAutoLocator>():go.AddComponent<DoorAutoLocatorRound65Original>();
        Call(locator,"Awake");Set(locator,"refineLeafPanel",false);Set(locator,"_nextDiagnostic",float.MaxValue);
        var detector=new ImmediateDetector();Set(locator,"_leafDetector",detector);
        var frame=Get<DoorCameraFrame>(locator,"_frame");frame.width=640;frame.height=480;frame.fx=frame.fy=600;frame.cx=320;frame.cy=240;
        frame.rgba=new byte[640*480*4];frame.gray=new byte[640*480];frame.cameraToWorld=Matrix4x4.identity;frame.poseCorrected=true;frame.captureAge=.01f;
        var pose=new Vector3(.012f,-.04f,.45f);var rotation=Quaternion.Euler(3,173,1);
        detector.candidate=new DoorLeafCandidateMath.Candidate{available=true,geometryAvailable=true,corners=Project(frame,pose,rotation),confidence=new[]{.8f,.81f,.82f,.83f},crop=new Rect(0,0,640,480)};
        var mode=typeof(DoorCornerMarker).GetNestedType("Mode",BindingFlags.NonPublic);Set(marker,"_mode",Enum.Parse(mode,"Guide"));
        var ray=new Ray(Vector3.zero,pose+rotation*Vector3.up*(DoorLeafReference.Height*.5f));
        var result=new Row{corrected=corrected};var stack=new Stack<IEnumerator>();
        try
        {
            Check((bool)Call(locator,"BeginGuided",ray),"synthetic timing search starts");frame.time=Time.unscaledTime;Set(locator,"_acquireColor",true);
            var root=(IEnumerator)Call(locator,"ProcessFrame",marker,Get<DoorSearchHint>(locator,"hint").Revision);stack.Push(root);
            var wall=System.Diagnostics.Stopwatch.StartNew();
            while(stack.Count>0)
            {
                if(wall.Elapsed.TotalSeconds>5)throw new TimeoutException("timing sample");
                var routine=stack.Peek();if(!routine.MoveNext()){(stack.Pop() as IDisposable)?.Dispose();continue;}
                if(routine.Current is IEnumerator child){stack.Push(child);continue;}
                if(detector.completed&&ReferenceEquals(routine,root)&&result.controlledWaitMs==0)
                {
                    System.Diagnostics.Stopwatch clock=null;
                    foreach(var field in root.GetType().GetFields(Fields))if(field.FieldType==typeof(System.Diagnostics.Stopwatch))clock=(System.Diagnostics.Stopwatch)field.GetValue(root);
                    Check(clock!=null,"actual coroutine stopwatch found after detector completion");result.clockRunningDuringPoseWait=clock.IsRunning;
                    var wait=System.Diagnostics.Stopwatch.StartNew();Thread.Sleep(80);result.controlledWaitMs=(float)wait.Elapsed.TotalMilliseconds;
                }
                Thread.Sleep(1);
            }
            result.wallMs=(float)wall.Elapsed.TotalMilliseconds;result.reportedMs=diagnostics.Latest.latencyMs;result.gate=diagnostics.Latest.gate;
            result.corners=(Vector2[])Get<Vector2[]>(locator,"_pixels").Clone();var stabilizer=Get<DoorPoseStabilizer>(locator,"stabilizer");
            result.position=stabilizer.Current.position;result.rotation=stabilizer.Current.rotation;result.observations=stabilizer.ObservationCount;
            Check(result.observations==1&&diagnostics.Latest.usable,"timing sample completed actual pose stabilization");return result;
        }
        finally
        {
            while(stack.Count>0)(stack.Pop() as IDisposable)?.Dispose();
            Call(locator,"OnDestroy");UnityEngine.Object.DestroyImmediate(go);
            Call(marker,"OnDestroy");UnityEngine.Object.DestroyImmediate(marker.gameObject);
            UnityEngine.Object.DestroyImmediate(diagnostics.gameObject);
        }
    }
    public static void Run()
    {
        report=new Report();
        // A very fast task can finish before the coroutine yields; retry that sample, without changing production scheduling.
        foreach(bool corrected in new[]{false,true})
        {
            int retained=0;
            for(int attempt=0;attempt<16&&retained<3;attempt++)
            {
                var row=Sample(corrected);if(row.controlledWaitMs<75)continue;retained++;report.rows.Add(row);
                Check(row.clockRunningDuringPoseWait==corrected,"clock running state matches corrected/old implementation");
                if(corrected)Check(row.reportedMs>=row.controlledWaitMs*.98f,"corrected report includes controlled pose-stage wait");
                else Check(row.wallMs-row.reportedMs>=row.controlledWaitMs*.98f,"old report omits controlled pose-stage wait");
                Check(row.reportedMs<=row.wallMs+2,"reported duration does not exceed enclosing wall clock");
            }
            Check(retained==3,"three real coroutine timing samples retained");
        }
        var first=report.rows[0];foreach(var row in report.rows)
        {
            for(int i=0;i<4;i++)Check(row.corners[i]==first.corners[i],"timing fix preserves corner "+i);
            Check(Vector3.Distance(row.position,first.position)<1e-7f&&Quaternion.Angle(row.rotation,first.rotation)<.001f&&row.gate==first.gate,"timing fix preserves pose and decision");
        }
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND30_OUTPUT");File.WriteAllText(Path.Combine(root,"全程计时实际协程核对.json"),JsonUtility.ToJson(report,true));
        Debug.Log("[DoorTiming65] PASS samples="+report.rows.Count+" checks="+report.checks.Count+"; controlled wait, not headset timing");
    }
    public static void Regression(){Run();DoorBoundaryRound30Check.Regression();DoorBoundaryRound30Check.VisualOnly();}
}
