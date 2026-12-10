using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

// User-requested samples, independent of detector output. No bounding box is treated as ground truth.
public sealed class DoorTrainingCapture : MonoBehaviour
{
    [Serializable] public class Metadata
    {
        public int schema=2,width,height;
        public string id,session,utc,appVersion,source="pico_left_rgb_camera",pixelOrigin="top_left",image="image.png",userTag="unclassified";
        public string purpose="training_collection";
        public string annotationStatus="unreviewed",coordinates="cameraToWorld: Unity metres, row-major matrix";
        public bool containsUi=false,poseCorrected;
        public long nativeCaptureTime;
        public string capturePoseStatus;
        public float fx,fy,cx,cy,captureAgeSeconds,frameTime,doorWidth,doorHeight;
        public float[] cameraToWorld;
    }
    public static DoorTrainingCapture Instance {get;private set;}
    public string Root {get;private set;}
    public string State {get;private set;}="photo_loading";
    public string Tag {get;private set;}="unclassified";
    public int Count=>samples.Count;
    public int Selected=>selected;
    public bool Busy {get;private set;}
    public bool Initialized {get;private set;}
    public Texture2D Preview {get;private set;}
    public bool CanCapture=>Initialized&&!Busy&&focused&&!paused&&DoorAutoLocator.Instance!=null;
    readonly List<string> samples=new List<string>();
    readonly string session=DateTime.UtcNow.ToString("yyyyMMdd_HHmmss")+"_"+Guid.NewGuid().ToString("N").Substring(0,8);
    int selected=-1,previewRevision;
    bool focused=true,paused,destroyed;
    CancellationTokenSource cancellation;
    void Awake(){Instance=this;}
    public async void Initialize(string root=null)
    {
        if(Root!=null)return;
        Root=root??Path.Combine(Application.persistentDataPath,"TrainingCaptures");
        try
        {
            var paths=await Task.Run(()=>FindSamples(Root));
            if(destroyed)return;samples.AddRange(paths);Initialized=true;
            State=Count>0?"photo_saved":"photo_ready";
            if(Count>0)Select(Count-1);
        }
        catch(Exception e){State="photo_storage";Debug.LogWarning("[DoorPhoto] index "+e.Message);}
    }
    public static string[] FindSamples(string root)
    {
        Directory.CreateDirectory(root);
        return Directory.GetDirectories(root,"*",SearchOption.TopDirectoryOnly)
            .Where(p=>!p.EndsWith(".tmp",StringComparison.Ordinal)&&File.Exists(Path.Combine(p,"metadata.json"))&&File.Exists(Path.Combine(p,"image.png"))&&File.Exists(Path.Combine(p,"thumbnail.png")))
            .OrderBy(p=>p,StringComparer.Ordinal).ToArray();
    }
    public bool SetTag(string tag)
    {if(Busy||(tag!="unclassified"&&tag!="door"&&tag!="background"))return false;Tag=tag;return true;}
    public bool Request(int delay=0,bool verification=false)
    {
        if(!CanCapture||delay<0||delay>3)return false;
        Busy=true;cancellation=new CancellationTokenSource();_=Capture(delay,cancellation,verification);return true;
    }
    async Task Capture(int delay,CancellationTokenSource request,bool verification)
    {
        try
        {
            for(int n=delay;n>0;n--){State="photo_count"+n;await Task.Delay(1000,request.Token);}
            request.Token.ThrowIfCancellationRequested();State="photo_camera";
            var frame=await DoorAutoLocator.Instance.CapturePhotoAsync();
            request.Token.ThrowIfCancellationRequested();
            var record=Describe(frame,Tag,session,Application.version);
            record.purpose=verification?"installation_check":"training_collection";
            string json=JsonUtility.ToJson(record,true),root=Root;
            State="photo_writing";
            string path=await Task.Run(()=>WriteSample(root,record.id,frame,json));
            if(destroyed)return;
            samples.Add(path);State="photo_saved";Select(samples.Count-1);
            Debug.Log("[DoorPhoto] SAVED "+record.id+" "+frame.width+"x"+frame.height+" tag="+record.userTag);
        }
        catch(OperationCanceledException){if(!destroyed)State="photo_cancelled";}
        catch(Exception e){if(!destroyed)State=e is IOException||e is UnauthorizedAccessException?"photo_storage":"photo_failed";Debug.LogWarning("[DoorPhoto] failed "+e);}
        finally{request.Dispose();if(cancellation==request)cancellation=null;Busy=false;}
    }
    public static Metadata Describe(DoorCameraFrame f,string tag,string session,string version)
    {
        if(f==null||f.width<=0||f.height<=0||f.rgba==null||(long)f.width*f.height*4!=f.rgba.Length)throw new ArgumentException("No full colour frame");
        var m=new Metadata{id=DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff")+"_"+Guid.NewGuid().ToString("N").Substring(0,10),session=session,utc=DateTime.UtcNow.ToString("o"),appVersion=version,width=f.width,height=f.height,userTag=tag,
            fx=f.fx,fy=f.fy,cx=f.cx,cy=f.cy,frameTime=f.time,poseCorrected=f.poseCorrected,captureAgeSeconds=float.IsNaN(f.captureAge)||float.IsInfinity(f.captureAge)?-1:f.captureAge,
            nativeCaptureTime=f.nativeCaptureTime,capturePoseStatus=f.capturePoseStatus,
            doorWidth=DoorPhysicalSize.Width,doorHeight=DoorPhysicalSize.Height,cameraToWorld=new float[16]};
        for(int r=0;r<4;r++)for(int c=0;c<4;c++)m.cameraToWorld[r*4+c]=f.cameraToWorld[r,c];
        return m;
    }
    // PNG encoding is thread-safe in Unity 2022.3. Input rows below are converted from camera top-down to Unity bottom-up.
    public static byte[] EncodeTopDown(byte[] rgba,int width,int height)
    {
        if(width<=0||height<=0||rgba==null||(long)width*height*4!=rgba.Length)throw new ArgumentException("invalid colour buffer");
        var bottomUp=new byte[rgba.Length];int stride=width*4;
        for(int y=0;y<height;y++)Buffer.BlockCopy(rgba,y*stride,bottomUp,(height-1-y)*stride,stride);
        return ImageConversion.EncodeArrayToPNG(bottomUp,GraphicsFormat.R8G8B8A8_UNorm,(uint)width,(uint)height);
    }
    public static string WriteSample(string root,string id,DoorCameraFrame frame,string json)
    {
        if(string.IsNullOrEmpty(id)||Path.GetFileName(id)!=id||id.Contains(".."))throw new ArgumentException("invalid sample id");
        Directory.CreateDirectory(root);string final=Path.Combine(root,id),temp=final+".tmp";
        if(Directory.Exists(final)||Directory.Exists(temp))throw new IOException("duplicate sample id");
        Directory.CreateDirectory(temp);
        try
        {
            File.WriteAllBytes(Path.Combine(temp,"image.png"),EncodeTopDown(frame.rgba,frame.width,frame.height));
            int w=Math.Min(320,frame.width),h=Math.Max(1,(int)Math.Round(w*(double)frame.height/frame.width));var small=new byte[w*h*4];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)Buffer.BlockCopy(frame.rgba,((y*frame.height/h)*frame.width+x*frame.width/w)*4,small,(y*w+x)*4,4);
            File.WriteAllBytes(Path.Combine(temp,"thumbnail.png"),EncodeTopDown(small,w,h));
            File.WriteAllText(Path.Combine(temp,"metadata.json"),json);
            Directory.Move(temp,final);return final;
        }
        catch { // Only this newly created, exact sample directory is removed on failure.
            try{Directory.Delete(temp,true);}catch(IOException){}throw;
        }
    }
    public bool Browse(int delta){if(Busy||Count==0)return false;Select((selected+delta+Count)%Count);return true;}
    async void Select(int index)
    {
        selected=index;int revision=++previewRevision;
        try
        {
            string path=Path.Combine(samples[index],"thumbnail.png");byte[] bytes=await Task.Run(()=>File.ReadAllBytes(path));
            if(destroyed||revision!=previewRevision)return;
            var texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
            if(!texture.LoadImage(bytes)){Destroy(texture);throw new IOException("thumbnail decode failed");}
            if(Preview!=null)Destroy(Preview);Preview=texture;
        }
        catch(Exception e){if(!destroyed)State="photo_storage";Debug.LogWarning("[DoorPhoto] preview "+e.Message);}
    }
    void CancelPending(){if(Busy){cancellation?.Cancel();DoorAutoLocator.Instance?.CancelPhoto();}}
    void OnApplicationPause(bool value){paused=value;if(value)CancelPending();}
    void OnApplicationFocus(bool value){focused=value;if(!value)CancelPending();}
    void OnDestroy(){destroyed=true;CancelPending();if(Preview!=null)Destroy(Preview);if(Instance==this)Instance=null;}
}
