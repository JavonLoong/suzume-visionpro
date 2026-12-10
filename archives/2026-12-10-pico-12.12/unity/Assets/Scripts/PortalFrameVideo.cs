using System;
using System.Threading.Tasks;
using UnityEngine;

// A live video stream with capture timestamps; never fabricates intermediate frames.
public sealed class PortalFrameVideo : IDisposable
{
    public int Frames {get;private set;} public int Dropped {get;private set;}
    public string Error {get;private set;}="";
    public bool Valid {get;private set;}
    readonly string path;readonly int width,height;bool stopped;
#if UNITY_ANDROID && !UNITY_EDITOR
    AndroidJavaObject writer;
#endif
    public PortalFrameVideo(string path,int width,int height)
    {
        this.path=path;this.width=width;this.height=height;
#if UNITY_ANDROID && !UNITY_EDITOR
        try{writer=new AndroidJavaObject("com.suzume.door.DoorVideoWriter",path,width,height);}catch(Exception e){Error=e.Message;}
#else
        Error="Native MP4 encoding requires Android; no video created in editor";
#endif
    }
    public bool Offer(byte[] rgba,int sourceWidth,int sourceHeight,double seconds,bool bottomUp=false)
    {
        if(stopped||!string.IsNullOrEmpty(Error))return false;
#if UNITY_ANDROID && !UNITY_EDITOR
        try {
            Error=writer.Call<string>("getError");if(Error!="")return false;
            byte[] scaled=Scale(rgba,sourceWidth,sourceHeight,width,height,bottomUp);
            // Unity's byte[] JNI path emits two stack-trace warnings on every frame.
            // Copy bits into the supported signed-byte array; pixel values are unchanged.
            var nativePixels=new sbyte[scaled.Length];Buffer.BlockCopy(scaled,0,nativePixels,0,scaled.Length);
            return writer.Call<bool>("offer",nativePixels,(long)(Math.Max(0,seconds)*1000000));
        }catch(Exception e){Error=e.Message;}
#endif
        return false;
    }
    public static byte[] Scale(byte[] rgba,int sw,int sh,int w,int h,bool bottomUp)
    {
        if(rgba==null||sw<1||sh<1||w<1||h<1||(long)sw*sh*4>rgba.Length)throw new ArgumentException("invalid video pixels");
        if(sw==w&&sh==h&&!bottomUp&&rgba.Length==w*h*4)return rgba;
        var output=new byte[w*h*4];
        for(int y=0;y<h;y++){int sy=Math.Min(sh-1,(int)((y+.5)*sh/h));if(bottomUp)sy=sh-1-sy;for(int x=0;x<w;x++){int sx=Math.Min(sw-1,(int)((x+.5)*sw/w));int s=(sy*sw+sx)*4,d=(y*w+x)*4;output[d]=rgba[s];output[d+1]=rgba[s+1];output[d+2]=rgba[s+2];output[d+3]=255;}}
        return output;
    }
    public async Task FinishAsync()
    {
        if(stopped)return;stopped=true;
#if UNITY_ANDROID && !UNITY_EDITOR
        if(writer==null)return;
        try {
            var owned=writer;
            await Task.Run(()=>{AndroidJNI.AttachCurrentThread();try{owned.Call("finish");}finally{AndroidJNI.DetachCurrentThread();}});
            Frames=writer.Call<int>("getWritten");Dropped=writer.Call<int>("getDropped");Error=writer.Call<string>("getError");
            if(Error=="")using(var type=new AndroidJavaClass("com.suzume.door.DoorVideoWriter"))Error=type.CallStatic<string>("validate",path);
            Valid=Error==""&&Frames>=2;
        }catch(Exception e){Error=e.Message;Valid=false;}
        finally{writer.Dispose();writer=null;}
#else
        await Task.CompletedTask;
#endif
    }
    public static string Validate(string path)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try{using(var type=new AndroidJavaClass("com.suzume.door.DoorVideoWriter"))return type.CallStatic<string>("validate",path);}catch(Exception e){return e.Message;}
#else
        return "Video validation requires Android";
#endif
    }
    public void Dispose(){if(!stopped)_=FinishAsync();}
}
