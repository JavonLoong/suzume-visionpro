using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
#if PICO_OPENXR_SDK
using Unity.XR.OpenXR.Features.PICOSupport;
#endif

/// <summary>
/// 头显启动：把主相机放到门外，并交给 OpenXR 头部位姿。
/// 桌面 Play 模式不改相机，避免影响已有预览。
/// </summary>
public static class HeadsetBootstrap
{
    public static Transform Origin { get; private set; }
    public static bool RefreshRateApplied { get; private set; }

    public static void ResetRefreshRateState() { RefreshRateApplied = false; }

    const float StandDistance = 2.4f;
    const float FallbackEyeHeight = 1.6f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AfterSceneLoad()
    {
        if (Application.isEditor || Application.platform != RuntimePlatform.Android)
            return;

        // Avoid managed stack-walk stalls on Debug.Log during 90Hz rendering while keeping Warning/Error/Exception stacktraces.
        Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);

        var cam = Camera.main;
        if (cam == null)
            return;

        QualitySettings.vSyncCount = 0;

        var origin = new GameObject("HeadsetOrigin");
        Origin = origin.transform;
        origin.transform.SetPositionAndRotation(
            new Vector3(0f, 0f, StandDistance),
            Quaternion.Euler(0f, 180f, 0f));

        cam.transform.SetParent(origin.transform, false);
        cam.transform.localPosition = new Vector3(0f, FallbackEyeHeight, 0f);
        cam.transform.localRotation = Quaternion.identity;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.clear;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 300f;
        cam.allowHDR = false;

        foreach (var light in Object.FindObjectsOfType<Light>(true))
            light.shadows = LightShadows.None;

        RefreshRateApplied = false;
        TryRequest90HzRefreshRate(out _);

        var driver = cam.gameObject.GetComponent<TrackedPoseDriver>();
        if (driver == null)
            driver = cam.gameObject.AddComponent<TrackedPoseDriver>();

        driver.enabled = false;
        ConfigureDriver(driver);
        origin.AddComponent<PortalWorldTracking>().Initialize(cam,driver);
    }

    public static bool TryRequest90HzRefreshRate(out float appliedHz)
    {
        appliedHz = 0f;
#if UNITY_ANDROID && !UNITY_EDITOR && PICO_OPENXR_SDK
        try
        {
            if (!DisplayRefreshRateFeature.isExtensionEnable)
                return false;

            float targetHz = 90f;
            float[] available = DisplayRefreshRateFeature.GetDisplayFrequenciesAvailable();
            if (available != null && available.Length > 0)
            {
                bool has90 = false;
                float bestBelowOr90 = 0f;
                float bestAny = 0f;
                for (int i = 0; i < available.Length; i++)
                {
                    float hz = available[i];
                    if (hz <= 0f)
                        continue;
                    if (Mathf.Abs(hz - 90f) < 0.5f)
                    {
                        has90 = true;
                        targetHz = hz;
                        break;
                    }
                    if (hz <= 90.5f && hz > bestBelowOr90)
                        bestBelowOr90 = hz;
                    if (hz > bestAny)
                        bestAny = hz;
                }
                if (!has90)
                    targetHz = bestBelowOr90 > 0f ? bestBelowOr90 : (bestAny > 0f ? bestAny : 90f);
            }

            if (DisplayRefreshRateFeature.SetDisplayRefreshRate(targetHz))
            {
                float current = targetHz;
                if (DisplayRefreshRateFeature.GetDisplayRefreshRate(ref current) && current > 0f)
                    appliedHz = current;
                else
                    appliedHz = targetHz;
                Debug.Log("[HeadsetBootstrap] display refresh rate=" + appliedHz.ToString("F1") + "Hz (requested " + targetHz.ToString("F1") + "Hz)");
                // Only mark applied once ~90Hz is actually active; early startup fallback (e.g. 72Hz) lets PortalWorldTracking retry.
                RefreshRateApplied = Mathf.Abs(appliedHz - 90f) < 0.5f;
                return RefreshRateApplied;
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[HeadsetBootstrap] refresh rate setup failed: " + e.Message);
        }
#endif
        return false;
    }

    public static void ConfigureDriver(TrackedPoseDriver driver)
    {
        driver.enabled=false;
        driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
        driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
        driver.ignoreTrackingState=false;
        driver.positionInput = new InputActionProperty(
            new InputAction("HMD Position", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType:"Vector3"));
        driver.rotationInput = new InputActionProperty(
            new InputAction("HMD Rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType:"Quaternion"));
        driver.trackingStateInput = new InputActionProperty(
            new InputAction("HMD Tracking State", InputActionType.Value, "<XRHMD>/trackingState", expectedControlType:"Integer"));
        driver.enabled = true;
    }
}
