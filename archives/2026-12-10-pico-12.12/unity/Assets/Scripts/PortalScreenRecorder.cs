using System;
using System.IO;
using UnityEngine;

// Own surface + own MP4. Does not toggle or stop the user's system-menu recorder.
public sealed class PortalScreenRecorder : IDisposable
{
    public bool Running {get;private set;}
    public string Error {get;private set;}="";
#if UNITY_ANDROID && !UNITY_EDITOR
    AndroidJavaObject recorder,surface,service;
    bool streaming;
#endif
    public bool Start(string path)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using(var helperClass=new AndroidJavaClass("com.picoxr.tobservice.ToBServiceUtils"))
            using(var helper=helperClass.CallStatic<AndroidJavaObject>("getInstance"))
                service=helper.Call<AndroidJavaObject>("getServiceBinder");
            if(service==null)throw new InvalidOperationException("enterprise screen service missing");
            recorder=new AndroidJavaObject("android.media.MediaRecorder");
            recorder.Call("setVideoSource",2); // SURFACE, no microphone capture
            recorder.Call("setOutputFormat",2); // MPEG_4
            recorder.Call("setVideoEncoder",2); // H264
            recorder.Call("setVideoSize",1280,720);
            recorder.Call("setVideoFrameRate",30);
            recorder.Call("setVideoEncodingBitRate",6000000);
            recorder.Call("setOutputFile",path);recorder.Call("prepare");
            surface=recorder.Call<AndroidJavaObject>("getSurface");
            recorder.Call("start");Running=true;
            service.Call("pbsStartRecordScreenBySurface",surface,1280,720,0);streaming=true;
            return true;
        }
        catch(Exception e){Error=e.Message;Dispose();return false;}
#else
        Error="screen capture requires PICO";return false;
#endif
    }
    public void Dispose()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if(streaming){try{service.Call("pbsStopRecordScreenBySurface",0);}catch(Exception e){Error=e.Message;}streaming=false;}
        if(Running){try{recorder.Call("stop");}catch(Exception e){Error=e.Message;}Running=false;}
        if(recorder!=null){try{recorder.Call("reset");recorder.Call("release");}catch(Exception){}recorder.Dispose();recorder=null;}
        if(surface!=null){surface.Call("release");surface.Dispose();surface=null;}service?.Dispose();service=null;
#endif
    }
}
