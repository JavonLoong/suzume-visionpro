using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Independent read-only camera channel. Proposal results cannot relocate the aperture,
// set a motor zero, certify angle, or turn on the virtual scene.
public sealed class DoorLeafCameraBridge : MonoBehaviour
{
    [Serializable] public sealed class Observation
    {
        public string pipeline="p12_mixed_base",state;
        public int width,height,placementRevision;
        public float imageTime,completedTime,captureAge;
        public bool poseCorrected,spatialVerificationPassed=false;
        public float fx,fy,cx,cy;public Matrix4x4 cameraToWorld;
        public double wallMs,maxScheduleSliceMs;public int modelPasses;
        public DoorLeafCandidateMath.Candidate candidate;
    }
    public static DoorLeafCameraBridge Instance {get;private set;}
    public Observation Latest {get;private set;}
    public bool Busy {get;private set;}
    public bool NeedsCandidate=>PhysicalDoorOcclusion.Instance?.ForceServoOnly!=true&&DoorVisualVerification.Instance?.State=="frame_mismatch";
    public bool WantsFrames=>NeedsCandidate&&!failed&&!paused&&focused&&!Busy&&Time.unscaledTime>=nextFrame&&
        DoorCornerMarker.Instance?.CanRunGuided!=true&&
        (DoorCornerMarker.Instance?.PlacementTrackingValid==true||DoorTestRecorder.Instance?.Recording==true);
    public bool CandidateFresh=>Latest?.candidate?.available==true&&Time.unscaledTime-Latest.imageTime<=.45f&&
        Latest.placementRevision==(DoorCornerMarker.Instance?.PlacementRevision??-1)&&!paused&&focused;
    DoorLeafCandidateDetector detector;IEnumerator activeRun;byte[] rgba;bool failed,paused,focused=true;float nextFrame;int generation;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot(){if(!Application.isEditor&&Application.platform==RuntimePlatform.Android&&(Application.identifier=="com.suzume.portal.bletrial"||Application.identifier=="com.suzume.portal.dec1210"||Application.identifier=="com.suzume.portal.dec1212"||Application.identifier=="com.suzume.portal.fix1212"))new GameObject("DoorLeafCameraBridge").AddComponent<DoorLeafCameraBridge>();}
    void Awake(){Instance=this;}
    public static bool FrameUsable(DoorCameraFrame frame,bool capturedColor,float now)
    {
        return capturedColor&&frame!=null&&frame.width>0&&frame.height>0&&frame.rgba!=null&&
            (long)frame.rgba.Length==(long)frame.width*frame.height*4&&
            !float.IsNaN(frame.time)&&!float.IsInfinity(frame.time)&&!float.IsNaN(now)&&!float.IsInfinity(now)&&
            frame.time<=now+.02f&&now-frame.time<=.45f;
    }
    public bool Observe(DoorCameraFrame frame,bool capturedColor)
    {
        float now=Time.unscaledTime;if(!WantsFrames||!FrameUsable(frame,capturedColor,now))return false;
        if(detector==null)try{detector=DoorLeafCandidateDetector.Create();}catch(Exception e){failed=true;Debug.LogError("[DoorLeafCamera] model_start_failed "+e.Message);return false;}
        if(rgba==null||rgba.Length!=frame.rgba.Length)rgba=new byte[frame.rgba.Length];Buffer.BlockCopy(frame.rgba,0,rgba,0,rgba.Length);
        var observation=new Observation{width=frame.width,height=frame.height,imageTime=frame.time,captureAge=frame.captureAge,poseCorrected=frame.poseCorrected,
            fx=frame.fx,fy=frame.fy,cx=frame.cx,cy=frame.cy,cameraToWorld=frame.cameraToWorld,placementRevision=DoorCornerMarker.Instance?.PlacementRevision??-1};
        // Single flight; no queue of old camera frames. Start conservatively at <=2 Hz.
        Busy=true;nextFrame=now+.5f;activeRun=Run(observation,generation);StartCoroutine(activeRun);return true;
    }
    IEnumerator Run(Observation o,int ticket)
    {
        bool ContextCurrent()=>!paused&&focused&&ticket==generation&&o.placementRevision==(DoorCornerMarker.Instance?.PlacementRevision??-1);
        // Slow completed snapshots remain useful in recorded diagnostics, with their
        // original timestamp. The live-candidate .45 s freshness gate stays unchanged.
        bool Current()=>ContextCurrent()&&Time.unscaledTime-o.imageTime<=2f;
        var stack=new Stack<IEnumerator>();stack.Push(detector.DetectAsync(rgba,o.width,o.height,r=>o.candidate=r,Current));string error=null;
        try
        {
            // Drive nested routines here so faults in a nested Barracuda pass release Busy.
            while(stack.Count>0)
            {
                var top=stack.Peek();bool moved=false;object yielded=null;
                try{moved=top.MoveNext();if(moved)yielded=top.Current;}catch(Exception e){error=e.Message;}
                if(error!=null)break;
                if(!moved){(stack.Pop() as IDisposable)?.Dispose();continue;}
                if(yielded is IEnumerator nested){stack.Push(nested);continue;}
                yield return null;
            }
            o.completedTime=Time.unscaledTime;o.wallMs=detector.LastMilliseconds;o.maxScheduleSliceMs=detector.MaximumSliceMilliseconds;o.modelPasses=detector.LastPasses;
            o.state=error!=null?"model_error":!Current()?"stale_or_context_changed":Time.unscaledTime-o.imageTime>.45f?"recorded_snapshot_not_live":o.candidate?.reason??"candidate_missing";
            if(error!=null)Debug.LogWarning("[DoorLeafCamera] "+error);
            if(!Current()||error!=null)o.candidate=null;
            Latest=o;DoorTestRecorder.Instance?.Event("moving_leaf_candidate",JsonUtility.ToJson(o));
            Debug.Log("[DoorLeafCamera] state="+o.state+" imageTime="+o.imageTime+" age="+(o.completedTime-o.imageTime)+" passes="+o.modelPasses+" wallMs="+o.wallMs+" maxSliceMs="+o.maxScheduleSliceMs+" spatialVerified=false");
        }
        finally
        {
            activeRun=null;
            while(stack.Count>0)(stack.Pop() as IDisposable)?.Dispose();Busy=false;
            // Measured completion cost determines idle interval; never backlog camera work.
            nextFrame=Math.Max(nextFrame,Time.unscaledTime+(float)Math.Max(.25,detector!=null?detector.LastMilliseconds*.001:0));
        }
    }
    void OnApplicationPause(bool value){paused=value;if(value){generation++;Latest=null;}}
    void OnApplicationFocus(bool value){focused=value;if(!value){generation++;Latest=null;}}
    void OnDestroy()
    {
        generation++;StopAllCoroutines();
        var run=activeRun;activeRun=null;
        try{(run as IDisposable)?.Dispose();}finally{detector?.Dispose();if(Instance==this)Instance=null;}
    }
}
