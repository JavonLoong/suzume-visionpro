using System;
using System.Threading;
using UnityEngine;

// Capture timestamps stay in OpenXR's clock until the runtime explicitly converts them.
// This interface also permits deterministic fault/clock tests without a connected headset.
public interface IDoorExposurePoseRuntime
{
    bool MonotonicNow(out long nanoseconds);
    bool CaptureToMonotonic(long xrTime, out long nanoseconds);
    bool Locate(long xrTime, ulong appSpace, out Pose rightHandPose, out ulong locationFlags);
}

public struct DoorExposurePoseSample
{
    public bool valid;
    public string reason;
    internal DoorExposurePoseResolver owner;
    internal long revision, monotonic;
    internal ulong appSpace;
    internal Matrix4x4 trackingToWorld;
    internal float unityTime;
}

// All XR space queries execute on the owning (Unity main) thread AFTER the image copy.
// The image copy can run in the background, but cannot query a destroyed XR space.
public sealed class DoorExposurePoseResolver
{
    readonly IDoorExposurePoseRuntime runtime;
    readonly int ownerThread = Thread.CurrentThread.ManagedThreadId;
    ulong space;
    long revision;
    bool running;
    const long MaximumAgeNs = 250000000, FutureToleranceNs = 2000000;
    public DoorExposurePoseResolver(IDoorExposurePoseRuntime runtime) { this.runtime = runtime; }
    public void Start(ulong appSpace) { CheckThread(); space = appSpace; running = true; revision++; }
    public void ContextChanged(ulong appSpace) { CheckThread(); space = appSpace; revision++; }
    public void Stop() { CheckThread(); running = false; space = 0; revision++; }
    void CheckThread() { if (Thread.CurrentThread.ManagedThreadId != ownerThread) throw new InvalidOperationException("XR pose must be resolved on the main thread"); }

    public DoorExposurePoseSample Sample(Matrix4x4 trackingToWorld, float unityTime)
    {
        CheckThread();
        var s = new DoorExposurePoseSample { owner = this, revision = revision, appSpace = space,
            trackingToWorld = trackingToWorld, unityTime = unityTime, reason = "xr_session_unavailable" };
        if (!running || space == 0) return s;
        if (!Rigid(trackingToWorld) || !Finite(unityTime)) { s.reason = "tracking_origin_invalid"; return s; }
        if (!runtime.MonotonicNow(out s.monotonic) || s.monotonic <= 0) { s.reason = "monotonic_clock_unavailable"; return s; }
        s.valid = true; s.reason = "awaiting_capture_pose"; return s;
    }

    public bool IsCurrent(DoorExposurePoseSample sample, Matrix4x4 currentOrigin)
    {
        CheckThread();
        if (!sample.valid || sample.owner != this || !running || space == 0 || sample.appSpace != space || sample.revision != revision || !Rigid(currentOrigin)) return false;
        for (int i = 0; i < 16; i++) if (Mathf.Abs(sample.trackingToWorld[i] - currentOrigin[i]) > .00001f) return false;
        return true;
    }

    public bool Resolve(DoorExposurePoseSample sample, long captureXrTime, Matrix4x4 currentOrigin,
        Matrix4x4 cameraInHead, out Matrix4x4 cameraToWorld, out float time, out float age, out string reason)
    {
        CheckThread(); cameraToWorld = Matrix4x4.identity; time = sample.unityTime; age = float.NaN;
        reason = sample.reason ?? "pose_sample_missing";
        if (!sample.valid) return false;
        if (!IsCurrent(sample, currentOrigin)) { reason = "tracking_context_changed"; return false; }
        if (captureXrTime <= 0 || !Rigid(cameraInHead)) { reason = "capture_metadata_invalid"; return false; }
        if (!runtime.CaptureToMonotonic(captureXrTime, out long captured) || captured <= 0)
        { reason = "capture_clock_conversion_failed"; return false; }
        if (!runtime.MonotonicNow(out long before) || before < sample.monotonic)
        { reason = "monotonic_clock_invalid"; return false; }
        if (!Age(captured, before, out age)) { reason = "capture_time_out_of_range"; return false; }
        if (!runtime.Locate(captureXrTime, sample.appSpace, out Pose pose, out ulong flags))
        { reason = "capture_pose_lookup_failed"; return false; }
        // VALID alone can describe an inferred/last-known pose during tracking loss.
        if ((flags & 15UL) != 15UL) { reason = "capture_pose_not_tracked"; return false; }
        if (!TryUnityPose(pose, out Matrix4x4 headInTracking)) { reason = "capture_pose_invalid"; return false; }
        if (!runtime.MonotonicNow(out long after) || after < before || !Age(captured, after, out age))
        { reason = "capture_expired_during_lookup"; return false; }
        double delta = ((double)(captured - sample.monotonic)) / 1000000000.0;
        if (Math.Abs(delta) > 1.0) { reason = "capture_sample_time_mismatch"; return false; }
        time = sample.unityTime + (float)delta;
        if (!Finite(time)) { reason = "capture_app_time_invalid"; return false; }
        cameraToWorld = sample.trackingToWorld * headInTracking * cameraInHead;
        reason = "openxr_capture_pose_paired"; return true;
    }

    static bool Age(long captured, long now, out float age)
    {
        // Subtract integers before conversion: uptime must not lose sub-millisecond precision.
        long delta = now - captured; age = (float)(Math.Max(0L, delta) / 1000000000.0);
        return delta >= -FutureToleranceNs && delta <= MaximumAgeNs;
    }
    public static bool TryUnityPose(Pose p, out Matrix4x4 result)
    {
        result = Matrix4x4.identity;
        float norm = Quaternion.Dot(p.rotation, p.rotation);
        if (!Finite(p.position.x) || !Finite(p.position.y) || !Finite(p.position.z) || !Finite(norm) || norm < .98f || norm > 1.02f) return false;
        var q = p.rotation.normalized;
        result = Matrix4x4.TRS(new Vector3(p.position.x, p.position.y, -p.position.z), new Quaternion(-q.x, -q.y, q.z, q.w), Vector3.one);
        return true;
    }
    static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
    public static bool Rigid(Matrix4x4 m)
    {
        for (int i = 0; i < 16; i++) if (!Finite(m[i])) return false;
        Vector3 x = m.GetColumn(0), y = m.GetColumn(1), z = m.GetColumn(2);
        return Mathf.Abs(m[3,0]) < .00001f && Mathf.Abs(m[3,1]) < .00001f && Mathf.Abs(m[3,2]) < .00001f && Mathf.Abs(m[3,3]-1) < .00001f
            && Mathf.Abs(x.sqrMagnitude-1) < .001f && Mathf.Abs(y.sqrMagnitude-1) < .001f && Mathf.Abs(z.sqrMagnitude-1) < .001f
            && Mathf.Abs(Vector3.Dot(x,y)) < .001f && Mathf.Abs(Vector3.Dot(y,z)) < .001f && Mathf.Abs(Vector3.Dot(z,x)) < .001f
            && Vector3.Dot(Vector3.Cross(x,y),z) > .999f;
    }
}
