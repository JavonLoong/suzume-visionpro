using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.XR.OpenXR.Features;
#endif

// Optional feature: a missing clock extension must not disable passthrough or Enterprise camera.
#if UNITY_EDITOR
[OpenXRFeature(UiName="相机曝光位置配对", BuildTargetGroups=new[]{BuildTargetGroup.Android}, Company="Suzume",
    Desc="Locate the camera exposure in Unity's current OpenXR app space.", Version="1.0.0", Required=false,
    OpenxrExtensionStrings="XR_KHR_convert_timespec_time", FeatureId=featureId)]
#endif
public sealed class DoorExposurePoseFeature : OpenXRFeature
{
    public const string featureId = "com.suzume.camera.exposurepose";
    static DoorExposurePoseFeature current;
    DoorExposurePoseResolver resolver;
    NativeRuntime native;
    ulong viewSpace, appSpace;
    static string unavailable = "openxr_pose_feature_unavailable";

    public static DoorExposurePoseSample Sample(Matrix4x4 trackingToWorld, float time)
        => current?.resolver?.Sample(trackingToWorld, time) ?? new DoorExposurePoseSample { reason = unavailable };
    public static bool ContextCurrent(DoorExposurePoseSample sample, Matrix4x4 origin)
        => current?.resolver != null && current.resolver.IsCurrent(sample, origin);
    public static bool Complete(DoorExposurePoseSample sample, long captureTime, Matrix4x4 origin, Matrix4x4 cameraInHead,
        out Matrix4x4 pose, out float time, out float age, out string reason)
    {
        pose = Matrix4x4.identity; time = 0; age = float.NaN; reason = unavailable;
        return current?.resolver != null && current.resolver.Resolve(sample,captureTime,origin,cameraInHead,out pose,out time,out age,out reason);
    }
    public static void TrackingOriginChanged()
    { if (current?.resolver != null) current.resolver.ContextChanged(current.appSpace); }

    protected override bool OnInstanceCreate(ulong xrInstance)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            if (!OpenXRRuntime.IsExtensionEnabled("XR_KHR_convert_timespec_time"))
            { unavailable = "openxr_time_extension_unavailable"; return false; }
            native = new NativeRuntime(xrInstance, xrGetInstanceProcAddr);
            current = this; unavailable = "xr_session_unavailable";
            return true;
        }
        catch(Exception e) { unavailable = "openxr_pose_entrypoints_unavailable"; Debug.LogWarning("[DoorExposurePose] " + e.Message); return false; }
#else
        return false;
#endif
    }
    protected override void OnSessionCreate(ulong xrSession)
    {
        var info = new ReferenceSpaceInfo { type = 37, referenceSpaceType = 1, orientationW = 1 };
        if (native == null || native.create(xrSession, ref info, out viewSpace) != 0 || viewSpace == 0)
        { unavailable = "openxr_view_space_unavailable"; viewSpace = 0; return; }
        native.viewSpace = viewSpace; resolver = new DoorExposurePoseResolver(native);
    }
    protected override void OnSessionBegin(ulong xrSession)
    { appSpace = GetCurrentAppSpace(); resolver?.Start(appSpace); }
    protected override void OnAppSpaceChange(ulong xrSpace)
    { appSpace = xrSpace; resolver?.ContextChanged(xrSpace); }
    protected override void OnSessionStateChange(int oldState,int newState)
    { resolver?.ContextChanged(appSpace); }
    protected override void OnSessionEnd(ulong xrSession)
    { resolver?.Stop(); }
    protected override void OnSessionDestroy(ulong xrSession) { DestroyView(); }
    protected override void OnInstanceDestroy(ulong xrInstance)
    { DestroyView(); native = null; if (current == this) current = null; unavailable = "openxr_instance_destroyed"; }
    void DestroyView()
    {
        resolver?.Stop(); resolver = null; appSpace = 0;
        if (viewSpace != 0 && native != null) native.destroy(viewSpace);
        viewSpace = 0; if (native != null) native.viewSpace = 0;
    }

    // ARM64 Android ABI: header {int type; 4-byte pad; pointer next}, then native fields.
    [StructLayout(LayoutKind.Sequential)] public struct ReferenceSpaceInfo
    {
        public int type; public IntPtr next; public int referenceSpaceType;
        public float orientationX,orientationY,orientationZ,orientationW,positionX,positionY,positionZ;
    }
    [StructLayout(LayoutKind.Sequential)] public struct SpaceLocation
    {
        public int type; public IntPtr next; public ulong flags;
        public float orientationX,orientationY,orientationZ,orientationW,positionX,positionY,positionZ;
    }
    [StructLayout(LayoutKind.Sequential)] public struct Timespec { public long seconds, nanoseconds; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetProc(ulong instance,[MarshalAs(UnmanagedType.LPStr)] string name,out IntPtr function);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int CreateSpace(ulong session,ref ReferenceSpaceInfo info,out ulong space);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DestroySpace(ulong space);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int LocateSpace(ulong space,ulong baseSpace,long time,ref SpaceLocation location);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ConvertTime(ulong instance,long time,out Timespec result);
    [DllImport("libc",CallingConvention=CallingConvention.Cdecl)] static extern int clock_gettime(int clock,out Timespec result);

    sealed class NativeRuntime : IDoorExposurePoseRuntime
    {
        readonly ulong instance;
        public ulong viewSpace;
        public readonly CreateSpace create;
        public readonly DestroySpace destroy;
        readonly LocateSpace locate;
        readonly ConvertTime convert;
        public NativeRuntime(ulong instance, IntPtr getProc)
        {
            this.instance = instance;
            var get = Marshal.GetDelegateForFunctionPointer<GetProc>(getProc);
            create = Load<CreateSpace>(get,"xrCreateReferenceSpace"); destroy = Load<DestroySpace>(get,"xrDestroySpace");
            locate = Load<LocateSpace>(get,"xrLocateSpace"); convert = Load<ConvertTime>(get,"xrConvertTimeToTimespecTimeKHR");
        }
        T Load<T>(GetProc get,string name) where T : Delegate
        { if (get(instance,name,out IntPtr p)!=0 || p==IntPtr.Zero) throw new InvalidOperationException(name+" unavailable"); return Marshal.GetDelegateForFunctionPointer<T>(p); }
        public bool MonotonicNow(out long nanoseconds)
        { nanoseconds=0; return clock_gettime(1,out Timespec t)==0 && TryNanoseconds(t,out nanoseconds); }
        public bool CaptureToMonotonic(long time,out long nanoseconds)
        { nanoseconds=0; return convert(instance,time,out Timespec t)==0 && TryNanoseconds(t,out nanoseconds); }
        public bool Locate(long time,ulong appSpace,out Pose pose,out ulong flags)
        {
            var result = new SpaceLocation { type=42 };
            int status=locate(viewSpace,appSpace,time,ref result); flags=result.flags;
            pose=new Pose(new Vector3(result.positionX,result.positionY,result.positionZ),new Quaternion(result.orientationX,result.orientationY,result.orientationZ,result.orientationW));
            return status==0;
        }
    }
    public static bool TryNanoseconds(Timespec t,out long ns)
    {
        ns=0; if(t.seconds<0 || t.nanoseconds<0 || t.nanoseconds>=1000000000) return false;
        try { ns=checked(t.seconds*1000000000+t.nanoseconds); return true; } catch(OverflowException) { return false; }
    }
}
