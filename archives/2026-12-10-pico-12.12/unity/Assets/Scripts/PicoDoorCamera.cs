using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Unity.XR.PXR;
using UnityEngine;

public sealed class DoorCameraFrame
{
    public byte[] rgba; // optional tightly packed RGBA, row 0 at the top; capture requests only
    public byte[] gray; // one byte per pixel, row 0 at the top
    public int width, height;
    public float fx, fy, cx, cy, time;
    public Matrix4x4 cameraToWorld;
    public bool poseCorrected; public float captureAge;
    public long nativeCaptureTime;
    public string capturePoseStatus;
    [NonSerialized] public DoorExposurePoseSample exposure;
}

// Unity's world pose and the native reference pose must belong to the same sampled frame.
// Keep this value immutable while camera copying/inference waits on background work.
public struct DoorCameraPoseSample
{
    public Matrix4x4 headToWorld;
    public float time;
    public double displayTimeMilliseconds;
    public Pose nativeHead;
    public bool nativeValid;
    public DoorExposurePoseSample exposure;
}

// Finds the four inner corners of the door opening in a camera frame.
// Order: bottom-left, bottom-right, top-left, top-right; pixels with a top-left origin.
public interface IDoorKeypointDetector
{
    bool TryDetect(DoorCameraFrame frame, Vector2[] pixels, float[] confidence);
}

public interface IDoorGuidedDetector
{
    bool TryDetectGuided(DoorCameraFrame frame, Rect searchRegion, Vector2[] pixels, float[] confidence);
    void Reset();
}

// PICO 4 Ultra colour camera through PXR_CameraImage (system 5.15.0 or later, android.permission.CAMERA).
public sealed class PicoDoorCamera : IDisposable
{
    const string Permission = "android.permission.CAMERA";
    readonly XrCameraIdPICO _id;
    readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
    readonly object _nativeLock = new object();
    bool _device, _session, _deviceRequested, _sessionRequested;
    volatile bool _capturing, _disposed;
    long _lastCapture;
    byte[] _rgba;
    Matrix4x4 _headToCamera = Matrix4x4.identity;
    float _fx, _fy, _cx, _cy;
    EnterpriseDoorCamera _enterprise;
    string _poseStatus;

    public bool IsRunning => !_disposed && (_enterprise != null ? _enterprise.IsRunning : _capturing);
    public int Width { get; private set; }
    public int Height { get; private set; }
    public string Failure { get; private set; }

    public PicoDoorCamera(XrCameraIdPICO id = XrCameraIdPICO.XR_CAMERA_ID_RGB_LEFT_PICO) { _id = id; }

    public static bool HasPermission => UnityEngine.Android.Permission.HasUserAuthorizedPermission(Permission);
    public static void RequestPermission() => UnityEngine.Android.Permission.RequestUserPermission(Permission);

    public async Task<bool> StartAsync(int preferredWidth = 2048)
    {
        if (_disposed) return false;
        var token = _lifetime.Token;
        try
        {
            var available = PXR_CameraImage.GetAvailableCameras(out var cameras);
            if (available != PxrResult.SUCCESS || cameras == null || Array.IndexOf(cameras, _id) < 0)
            {
                Debug.LogWarning("[DoorCamera] OpenXR enumeration=" + available + "; checking enterprise camera compatibility");
                if (!EnterpriseDoorCamera.IsSupportedDevice()) return Fail("camera API unavailable on this device/system");
                _enterprise = new EnterpriseDoorCamera();
                if (!await _enterprise.StartAsync(token)) return _disposed ? false : Fail(_enterprise.Failure);
                if (_disposed) { Release(); return false; }
                Width = _enterprise.Width; Height = _enterprise.Height;
                return true;
            }
            if (PXR_CameraImage.GetCameraImageResolutionCapability(_id, out var resolutions) != PxrResult.SUCCESS || resolutions.Length == 0)
                return Fail("no resolution list");
            // The door is only a few centimetres tall, so take the resolution closest to the preferred width.
            var chosen = resolutions[0];
            foreach (var r in resolutions)
                if (Math.Abs(r.width - preferredWidth) < Math.Abs(chosen.width - preferredWidth)) chosen = r;
            lock (_nativeLock) { if (_disposed) return false; _deviceRequested = true; }
            var result = await PXR_CameraImage.CreateCameraDeviceAsync(_id, token);
            lock (_nativeLock)
            {
                if (result == PxrResult.SUCCESS) _device = true;
                if (_disposed) { ReleaseLocked(); return false; }
            }
            if (result != PxrResult.SUCCESS) return Fail("create device " + result);
            lock (_nativeLock) { if (_disposed) { ReleaseLocked(); return false; } _sessionRequested = true; }
            result = await PXR_CameraImage.CreateCameraCaptureSessionAsync(_id, chosen.width, chosen.height,
                XrCameraImageFpsPICO.XR_CAMERA_IMAGE_FPS_30_PICO, XrCameraImageFormatPICO.XR_CAMERA_IMAGE_FORMAT_RGBA_8888_PICO,
                XrCameraDataTransferTypePICO.XR_CAMERA_DATA_TRANSFER_TYPE_RAW_BUFFER_PICO, XrCameraModelPICO.XR_CAMERA_MODEL_PINHOLE_PICO, token);
            lock (_nativeLock)
            {
                if (result == PxrResult.SUCCESS) _session = true;
                if (_disposed) { ReleaseLocked(); return false; }
            }
            if (result != PxrResult.SUCCESS) return Fail("create session " + result);
            if (PXR_CameraImage.GetCameraIntrinsics(_id, out var intrinsics) != PxrResult.SUCCESS) return Fail("intrinsics");
            if (PXR_CameraImage.GetCameraExtrinsics(_id, out var extrinsics) != PxrResult.SUCCESS) return Fail("extrinsics");
            _fx = intrinsics.focalLength.X; _fy = intrinsics.focalLength.Y; _cx = intrinsics.principalPoint.X; _cy = intrinsics.principalPoint.Y;
            var pose = extrinsics.pose;
            _headToCamera = Matrix4x4.TRS(new Vector3(pose.Position.X, pose.Position.Y, pose.Position.Z),
                new Quaternion(pose.Orientation.X, pose.Orientation.Y, pose.Orientation.Z, pose.Orientation.W), Vector3.one);
            lock (_nativeLock)
            {
                if (_disposed) { ReleaseLocked(); return false; }
                result = PXR_CameraImage.BeginCameraCapture(_id);
                if (result == PxrResult.SUCCESS) { Width = chosen.width; Height = chosen.height; _capturing = true; }
            }
            if (result != PxrResult.SUCCESS) return Fail("begin capture " + result);
            Debug.Log($"[DoorCamera] {_id} {Width}x{Height} f=({_fx:F1},{_fy:F1}) c=({_cx:F1},{_cy:F1}) fov=({intrinsics.fov.X:F1},{intrinsics.fov.Y:F1}) offset={_headToCamera.GetColumn(3)}");
            return true;
        }
        catch (OperationCanceledException) { Release(); return false; }
        catch (Exception e) { return _disposed ? false : Fail(e.Message); }
        finally { if (_disposed) Release(); }
    }

    // Call on the main thread in the same frame as sampling Camera.main, BEFORE Task.Run.
    public DoorCameraPoseSample SamplePose(Transform head, float time)
    {
        var headToWorld=Matrix4x4.TRS(head.position,head.rotation,Vector3.one);
        if(_enterprise!=null)return _enterprise.SamplePose(headToWorld,time);
        var sample=new DoorCameraPoseSample{headToWorld=headToWorld,time=time};
        // TrackedPoseDriver writes the OpenXR centre-eye pose directly under this origin.
        // Reject an unexpected camera hierarchy instead of guessing its tracking transform.
        var origin=HeadsetBootstrap.Origin;
        if(origin==null||head.parent!=origin){sample.exposure.reason="tracking_origin_missing";return sample;}
        try{sample.exposure=DoorExposurePoseFeature.Sample(origin.localToWorldMatrix,time);}
        catch(Exception e){sample.exposure.reason="exposure_sample_failed";LogPoseStatus(sample.exposure.reason+": "+e.Message);}
        return sample;
    }

    // Called on Unity's main thread once the background copy has completed.
    // A raw training photo is still usable when pose lookup fails; spatial placement is not.
    public void CompleteFramePose(DoorCameraFrame frame)
    {
        if(_enterprise!=null)return; // Existing Enterprise timestamp/pose path remains intact.
        frame.poseCorrected=false;frame.captureAge=float.NaN;
        var origin=HeadsetBootstrap.Origin;
        if(origin==null){frame.capturePoseStatus="tracking_origin_missing";return;}
        try
        {
            bool paired=DoorExposurePoseFeature.Complete(frame.exposure,frame.nativeCaptureTime,origin.localToWorldMatrix,_headToCamera,
                out var pose,out float time,out float age,out string reason);
            frame.capturePoseStatus=reason;frame.captureAge=age;
            if(paired){frame.cameraToWorld=pose;frame.time=time;frame.poseCorrected=true;}
        }
        catch(Exception e){frame.capturePoseStatus="exposure_lookup_exception";LogPoseStatus(frame.capturePoseStatus+": "+e.Message);}
        LogPoseStatus(frame.capturePoseStatus);
    }
    void LogPoseStatus(string status)
    {if(status==_poseStatus)return;_poseStatus=status;Debug.Log("[DoorCamera] exposure="+status);}
    public static bool FrameContextCurrent(DoorCameraFrame frame)
    {
        if(frame==null)return false;
        if(frame.nativeCaptureTime==0)return true; // Enterprise / recorded replay; existing guards apply.
        var origin=HeadsetBootstrap.Origin;
        return origin!=null&&DoorExposurePoseFeature.ContextCurrent(frame.exposure,origin.localToWorldMatrix);
    }

    // The snapshot is already paired; the copy and grey conversion may run on a worker.
    public bool TryAcquire(DoorCameraPoseSample sample, DoorCameraFrame frame, bool color = false)
    {
        if (_enterprise != null)
        {
            frame.nativeCaptureTime=0;frame.exposure=default;
            bool acquired=_enterprise.TryAcquire(sample,frame,color);
            frame.capturePoseStatus=frame.poseCorrected?"enterprise_capture_pose_paired":"enterprise_pose_unverified";
            return acquired;
        }
        int width, height, stride, step;
        long captured;
        lock (_nativeLock)
        {
            if (_disposed || !_capturing) return false;
            if (PXR_CameraImage.AcquireCameraImage(_id, _lastCapture, out ulong image, out captured) != PxrResult.SUCCESS) return false;
            if (captured > _lastCapture) _lastCapture = captured;
            try
            {
                if (PXR_CameraImage.GetCameraImageData(_id, image, out var data) != PxrResult.SUCCESS || data.buffer == IntPtr.Zero) return false;
                width = (int)data.width; height = (int)data.height; stride = (int)data.stride; step = (int)data.pixelStride;
                if (width <= 0 || height <= 0 || step < 3 || stride < width * step || data.bufferSize < (uint)(stride * (height - 1) + width * step)) return false;
                if (_rgba == null || _rgba.Length < data.bufferSize) _rgba = new byte[data.bufferSize];
                Marshal.Copy(data.buffer, _rgba, 0, (int)data.bufferSize);
            }
            finally { PXR_CameraImage.ReleaseCameraImage(_id, image); }
        }
        CopyFramePixels(_rgba,width,height,stride,step,frame,color);
        // Intrinsics are reported for the session size; rescale if the buffer differs.
        float sx = width / (float)Width, sy = height / (float)Height;
        frame.width = width; frame.height = height; frame.time = sample.time;
        frame.fx = _fx * sx; frame.fy = _fy * sy; frame.cx = _cx * sx; frame.cy = _cy * sy;
        frame.cameraToWorld = sample.headToWorld * _headToCamera;
        frame.poseCorrected = false; frame.captureAge = float.NaN;
        frame.nativeCaptureTime=captured;frame.exposure=sample.exposure;
        frame.capturePoseStatus=sample.exposure.reason;
        return true;
    }

    // Input shape is validated by TryAcquire before copying. Keep gray/color
    // aligned to the same native frame; ignore input alpha as before.
    static void CopyFramePixels(byte[] pixels,int width,int height,int stride,int step,DoorCameraFrame frame,bool color)
    {
        if(frame.gray==null||frame.gray.Length!=width*height)frame.gray=new byte[width*height];
        if(color)
        {
            if(frame.rgba==null||frame.rgba.Length!=width*height*4)frame.rgba=new byte[width*height*4];
            var gray=frame.gray;var rgba=frame.rgba;
            for(int y=0;y<height;y++)
            {
                int source=y*stride,target=y*width,destination=target*4;
                for(int x=0;x<width;x++,source+=step,target++,destination+=4)
                {
                    byte r=pixels[source],g=pixels[source+1],b=pixels[source+2];
                    gray[target]=(byte)((r*77+g*150+b*29)>>8);
                    rgba[destination]=r;rgba[destination+1]=g;rgba[destination+2]=b;rgba[destination+3]=255;
                }
            }
        }
        else
        {
            for (int y = 0; y < height; y++)
            {
                int source = y * stride, target = y * width;
                for (int x = 0; x < width; x++, source += step)
                    frame.gray[target + x] = (byte)((pixels[source] * 77 + pixels[source + 1] * 150 + pixels[source + 2] * 29) >> 8);
            }

        }
    }

    bool Fail(string reason)
    {
        Failure = reason;
        Debug.LogWarning("[DoorCamera] unavailable: " + reason);
        Release();
        return false;
    }
    void Release()
    {
        EnterpriseDoorCamera enterprise;
        lock (_nativeLock)
        {
            enterprise = _enterprise;
            _enterprise = null;
            ReleaseLocked();
        }
        enterprise?.Dispose();
    }
    void ReleaseLocked()
    {
        bool capturing = _capturing, session = _session || _sessionRequested, device = _device || _deviceRequested;
        _capturing = _session = _device = _sessionRequested = _deviceRequested = false;
        if (capturing) PXR_CameraImage.EndCameraCapture(_id);
        if (session) PXR_CameraImage.DestroyCameraCaptureSession(_id);
        if (device) PXR_CameraImage.DestroyCameraDevice(_id);
    }
    public void Dispose()
    {
        lock (_nativeLock)
        {
            if (_disposed) return;
            _disposed = true;
        }
        try { _lifetime.Cancel(); } catch (ObjectDisposedException) {}
        Release();
    }
}
