using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#if PICO_OPENXR_SDK
using Unity.XR.OpenXR.Features.PICOSupport;
#endif

// One stable tracking origin for the head, hand rays and anchor coordinates.
// Records actual runtime poses so a static desktop screenshot is never mistaken for a tracking test.
[DefaultExecutionOrder(3000)]
public sealed class PortalWorldTracking : MonoBehaviour
{
    const int MaxRefreshRateAttempts = 10;
    const float RefreshRateRetryInterval = 1.0f;
    static readonly object writeLock = new object();
    static volatile bool writing;

    Camera view; TrackedPoseDriver driver; PortalManager portal;
    readonly List<XRInputSubsystem> systems=new List<XRInputSubsystem>();
    XRInputSubsystem subscribed;
    bool originChosen;int refreshRateAttempts;float nextOrigin,nextRefreshAttempt,nextRecord;
    string statusFilePath;
    int renderSamples,beforeRenderInputs,frameSamples;float frameTotal,maxFrame,maxPoseError,maxModelStep;
    readonly List<float> frameTimes=new List<float>(256);
    Vector3 lastModelPosition;bool modelObserved;
    public static string OriginMode {get;private set;}="waiting";
    public static bool HeadPoseValid {get;private set;}
    public void Initialize(Camera camera,TrackedPoseDriver poseDriver)
    {
        view=camera;
        driver=poseDriver;
        statusFilePath=Path.Combine(Application.persistentDataPath,"world-tracking-status.txt");
        ChooseOrigin();
        refreshRateAttempts=0;
        nextRefreshAttempt=0f;
        if(!HeadsetBootstrap.RefreshRateApplied)TryEnsureRefreshRate();
    }
    void TryEnsureRefreshRate()
    {
        if(HeadsetBootstrap.RefreshRateApplied||refreshRateAttempts>=MaxRefreshRateAttempts)return;
        nextRefreshAttempt=Time.unscaledTime+RefreshRateRetryInterval;
        if(Application.isEditor||Application.platform!=RuntimePlatform.Android){refreshRateAttempts=MaxRefreshRateAttempts;return;}
        refreshRateAttempts++;
        HeadsetBootstrap.TryRequest90HzRefreshRate(out _);
    }
    void ResetRefreshRateRetries(){HeadsetBootstrap.ResetRefreshRateState();refreshRateAttempts=0;nextRefreshAttempt=0f;}
    void OnApplicationFocus(bool focus){if(focus)ResetRefreshRateRetries();}
    void OnApplicationPause(bool pause){if(!pause)ResetRefreshRateRetries();}
    static float QueryRefreshRateHz()
    {
#if UNITY_ANDROID && !UNITY_EDITOR && PICO_OPENXR_SDK
        try
        {
            float hz=0f;
            if(DisplayRefreshRateFeature.isExtensionEnable&&DisplayRefreshRateFeature.GetDisplayRefreshRate(ref hz)&&hz>0f)return hz;
        }
        catch(Exception){}
#endif
        return (float)Screen.currentResolution.refreshRateRatio.value;
    }
    void OnEnable(){Application.onBeforeRender+=SampleBeforeRender;InputSystem.onAfterUpdate+=SampleInput;}
    void OnDisable(){Application.onBeforeRender-=SampleBeforeRender;InputSystem.onAfterUpdate-=SampleInput;}
    void SampleInput(){if(InputState.currentUpdateType==InputUpdateType.BeforeRender)beforeRenderInputs++;}
    [BeforeRenderOrder(10000)]
    void SampleBeforeRender()
    {
        if(view==null||driver==null)return;
        renderSamples++;
        var action=driver.positionInput.action;
        if(action!=null&&action.enabled)maxPoseError=Mathf.Max(maxPoseError,Vector3.Distance(action.ReadValue<Vector3>(),view.transform.localPosition)*1000);
    }
    void ChooseOrigin()
    {
        SubsystemManager.GetSubsystems(systems);
        foreach(var system in systems)
        {
            if(!system.running)continue;
            if(subscribed!=system){if(subscribed!=null)subscribed.trackingOriginUpdated-=TrackingOriginChanged;subscribed=system;subscribed.trackingOriginUpdated+=TrackingOriginChanged;}
            // TPD owns head pose. Its Awake can precede XR startup; avoid applying native pose twice.
            if(view!=null)XRDevice.DisableAutoXRCameraTracking(view,true);
            var supported=system.GetSupportedTrackingOriginModes();
            var current=system.GetTrackingOriginMode();
            if((supported&TrackingOriginModeFlags.Floor)!=0&&current!=TrackingOriginModeFlags.Floor)
                system.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
            OriginMode=system.GetTrackingOriginMode().ToString();originChosen=true;
            Debug.Log("[WorldTracking] origin="+OriginMode+" supported="+supported+"; origin transform is stationary");
            return;
        }
    }
    void TrackingOriginChanged(XRInputSubsystem system){DoorExposurePoseFeature.TrackingOriginChanged();}
    void OnDestroy(){if(subscribed!=null)subscribed.trackingOriginUpdated-=TrackingOriginChanged;}
    void LateUpdate()
    {
        float milliseconds=Time.unscaledDeltaTime*1000;frameSamples++;frameTotal+=milliseconds;maxFrame=Mathf.Max(maxFrame,milliseconds);if(frameTimes.Count<1024)frameTimes.Add(milliseconds);
        if(portal==null)portal=FindObjectOfType<PortalManager>();
        if(portal!=null)
        {
            if(modelObserved)maxModelStep=Mathf.Max(maxModelStep,Vector3.Distance(lastModelPosition,portal.transform.position)*1000);
            lastModelPosition=portal.transform.position;modelObserved=true;
        }
        var tracking=driver?.trackingStateInput.action;
        int tracked=tracking!=null&&tracking.enabled?tracking.ReadValue<int>():0;
        HeadPoseValid=(tracked&3)==3;
        if(!originChosen&&Time.unscaledTime>=nextOrigin){nextOrigin=Time.unscaledTime+1;ChooseOrigin();}
        if(!HeadsetBootstrap.RefreshRateApplied&&refreshRateAttempts<MaxRefreshRateAttempts&&Time.unscaledTime>=nextRefreshAttempt)TryEnsureRefreshRate();
        if(view==null||driver==null||Time.unscaledTime<nextRecord)return;
        nextRecord=Time.unscaledTime+2;
        float frameP95Ms=0f;
        if(frameTimes.Count>0)
        {
            frameTimes.Sort();
            int p95Index=Mathf.Clamp(Mathf.CeilToInt(frameTimes.Count*0.95f)-1,0,frameTimes.Count-1);
            frameP95Ms=frameTimes[p95Index];
            frameTimes.Clear();
        }
        float refreshRateHz=QueryRefreshRateHz();
        var p=driver.positionInput.action;var r=driver.rotationInput.action;var s=driver.trackingStateInput.action;
        int state=s!=null&&s.enabled?s.ReadValue<int>():0;
        var raw=p!=null&&p.enabled?p.ReadValue<Vector3>():Vector3.zero;
        var rot=r!=null&&r.enabled?r.ReadValue<Quaternion>():Quaternion.identity;
        if(portal==null)portal=FindObjectOfType<PortalManager>();
        var panel=PortalSettingsPanel.Instance;
        var lv=view.GetStereoViewMatrix(Camera.StereoscopicEye.Left).inverse;
        var rv=view.GetStereoViewMatrix(Camera.StereoscopicEye.Right).inverse;
        Vector3 leftEye=lv.GetColumn(3),rightEye=rv.GetColumn(3),eyeCenter=(leftEye+rightEye)*.5f;
        string line="time="+Time.unscaledTime.ToString("F2")+" origin="+OriginMode+" state="+state+" positionBindings="+(p?.controls.Count??0)+" rotationBindings="+(r?.controls.Count??0)
            +" raw="+raw.ToString("F5")+" cameraLocal="+view.transform.localPosition.ToString("F5")
            +" positionErrorMm="+(1000*Vector3.Distance(raw,view.transform.localPosition)).ToString("F3")+" rotationErrorDeg="+Quaternion.Angle(rot,view.transform.localRotation).ToString("F3")
            +" cameraWorld="+view.transform.position.ToString("F5")+" cameraRotation="+view.transform.rotation.ToString("F5")
            +" stereo="+view.stereoEnabled+" eyeSeparationMm="+(1000*Vector3.Distance(leftEye,rightEye)).ToString("F2")+" eyeCenterErrorMm="+(1000*Vector3.Distance(eyeCenter,view.transform.position)).ToString("F2")
            +" panelWorld="+(panel?.Window==null?"none":panel.Window.position.ToString("F5"))+" panelHeadChild="+(panel?.Window!=null&&panel.Window.IsChildOf(view.transform))
            +" dragging="+(panel!=null&&panel.IsDragging)+" portalWorld="+(portal==null?"none":portal.transform.position.ToString("F5"))+" portalHeadChild="+(portal!=null&&portal.transform.IsChildOf(view.transform))
            +" doorState="+(DoorCornerMarker.Instance?.PanelState??"none")
            +" follow="+(DoorCornerMarker.Instance?.FollowsView??false)+" modelStepMm="+maxModelStep.ToString("F3")
            +" anchorDifferenceMm="+(DoorCornerMarker.Instance?.AnchorPositionDifferenceMm??0).ToString("F3")
            +" anchorDifferenceDeg="+(DoorCornerMarker.Instance?.AnchorRotationDifferenceDegrees??0).ToString("F3")
            +" frameMeanMs="+(frameTotal/Mathf.Max(1,frameSamples)).ToString("F2")+" frameMaxMs="+maxFrame.ToString("F2")
            +" beforeRenderInputs="+beforeRenderInputs+" renderSamples="+renderSamples+" renderPoseErrorMm="+maxPoseError.ToString("F3")
            +" refreshRateHz="+refreshRateHz.ToString("F1")+" vSyncCount="+QualitySettings.vSyncCount+" antiAliasing="+QualitySettings.antiAliasing
            +" frameP95Ms="+frameP95Ms.ToString("F2");
        frameSamples=renderSamples=beforeRenderInputs=0;frameTotal=maxFrame=maxPoseError=maxModelStep=0;
        Debug.Log("[WorldTracking] "+line);
        WriteStatusAsync(line);
    }
    void WriteStatusAsync(string payload)
    {
        if(writing)return;
        if(string.IsNullOrEmpty(statusFilePath))statusFilePath=Path.Combine(Application.persistentDataPath,"world-tracking-status.txt");
        string path=statusFilePath;
        lock(writeLock)
        {
            if(writing)return;
            writing=true;
        }
        try
        {
            Task.Run(()=>
            {
                try{File.WriteAllText(path,payload);}
                catch(IOException){}
                catch(UnauthorizedAccessException){}
                finally{lock(writeLock){writing=false;}}
            });
        }
        catch(Exception)
        {
            lock(writeLock){writing=false;}
        }
    }
}
