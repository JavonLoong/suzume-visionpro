using System;
using System.Threading.Tasks;
using UnityEngine;

// Pixel-space inspection is separate from placement: no diagnostic edge can lock the door.
public sealed class DoorVisionDiagnostics : MonoBehaviour
{
    [Serializable] public class Result
    {
        public int revision,width,height,attempt;
        public float frameTime,reportedTime,latencyMs,minimumConfidence,minimumDoorPixels,rms;
        public Rect crop;public Vector2[] corners;public float[] confidence;
        public bool found,usable,accepted;
        public string gate="idle",pixelOrigin="top_left",annotationStatus="unreviewed";
        public string targetRole="fixed_inner_opening";public bool precisionVerified=false;
    }
    public static DoorVisionDiagnostics Instance {get;private set;}
    public Result Latest {get;private set;}=new Result();
    public Texture2D Preview {get;private set;}
    public bool ShowEdges=true;
    public bool WantsFrames=>PortalSettingsPanel.Instance?.Page==8&&PortalSettingsPanel.Instance.IsOpen;
    public float LastFrameTime {get;private set;}=-100;
    public string CameraError {get;private set;}="";
    Task<Color32[]> imageTask;int imageWidth,imageHeight;float nextImage;bool destroyed;
    public void Awake(){Instance=this;}
    public void ResetSearch(int revision){Latest=new Result{revision=revision,gate="search",reportedTime=Time.unscaledTime};CameraError="";}
    public void Failure(string gate,string detail=""){Latest.gate=gate;Latest.reportedTime=Time.unscaledTime;CameraError=detail;}
    public void Report(DoorCameraFrame f,Rect crop,Vector2[] points,float[] scores,string gate,bool found,bool usable,bool accepted,float ms,float threshold,float minPixels,float rms,string targetRole="fixed_inner_opening")
    {
        Latest=new Result{revision=Latest.revision,attempt=Latest.attempt+1,width=f.width,height=f.height,frameTime=f.time,reportedTime=Time.unscaledTime,crop=crop,corners=(Vector2[])points.Clone(),confidence=(float[])scores.Clone(),gate=gate,found=found,usable=usable,accepted=accepted,latencyMs=ms,minimumConfidence=threshold,minimumDoorPixels=minPixels,rms=rms,targetRole=targetRole};
        DoorTestRecorder.Instance?.Event("recognition",JsonUtility.ToJson(Latest));
    }
    public void Observe(DoorCameraFrame f)
    {
        LastFrameTime=Time.unscaledTime;CameraError="";
        if(!WantsFrames||Time.unscaledTime<nextImage||imageTask!=null)return;
        nextImage=Time.unscaledTime+.33f;
        imageWidth=384;imageHeight=Mathf.Max(1,Mathf.RoundToInt(imageWidth*f.height/(float)f.width));
        var small=new byte[imageWidth*imageHeight];
        for(int y=0;y<imageHeight;y++)for(int x=0;x<imageWidth;x++)small[y*imageWidth+x]=f.gray[(y*f.height/imageHeight)*f.width+x*f.width/imageWidth];
        int w=imageWidth,h=imageHeight,fw=f.width,fh=f.height;bool edges=ShowEdges;
        // Only overlay results belonging to this image; never paint old corners on a newer frame.
        Result r=Mathf.Abs(Latest.frameTime-f.time)<.001f?Latest:null;
        imageTask=Task.Run(()=>Render(small,w,h,fw,fh,r,edges));
    }
    public static Color32[] Render(byte[] gray,int w,int h,int fw,int fh,Result r,bool edges)
    {
        if(gray==null||gray.Length!=w*h||w<3||h<3)throw new ArgumentException("invalid diagnostic image");
        var colors=new Color32[w*h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){byte g=gray[y*w+x];colors[(h-1-y)*w+x]=new Color32(g,g,g,255);}
        if(edges)for(int y=1;y<h-1;y++)for(int x=1;x<w-1;x++)
        {int i=y*w+x,dx=-gray[i-w-1]+gray[i-w+1]-2*gray[i-1]+2*gray[i+1]-gray[i+w-1]+gray[i+w+1],dy=-gray[i-w-1]-2*gray[i-w]-gray[i-w+1]+gray[i+w-1]+2*gray[i+w]+gray[i+w+1];if(Math.Abs(dx)+Math.Abs(dy)>180)colors[(h-1-y)*w+x]=new Color32(0,185,220,255);}
        void Line(Vector2 a,Vector2 b,Color32 color)
        {a=new Vector2(a.x*w/fw,a.y*h/fh);b=new Vector2(b.x*w/fw,b.y*h/fh);int steps=Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(a,b)),1,2*(w+h));for(int k=0;k<=steps;k++){Vector2 p=Vector2.Lerp(a,b,k/(float)steps);int x=Mathf.RoundToInt(p.x),y=Mathf.RoundToInt(p.y);for(int j=-1;j<=1;j++)if(x>=0&&x<w&&y+j>=0&&y+j<h)colors[(h-1-y-j)*w+x]=color;}}
        if(r!=null)
        {
            var c=r.crop;var blue=new Color32(40,100,255,255);Line(new Vector2(c.xMin,c.yMin),new Vector2(c.xMax,c.yMin),blue);Line(new Vector2(c.xMax,c.yMin),new Vector2(c.xMax,c.yMax),blue);Line(new Vector2(c.xMax,c.yMax),new Vector2(c.xMin,c.yMax),blue);Line(new Vector2(c.xMin,c.yMax),new Vector2(c.xMin,c.yMin),blue);
            if(r.corners!=null&&r.corners.Length==4&&r.confidence!=null&&r.confidence.Length==4)foreach(int i in new[]{0,1,3,2}){var p=r.corners[i];if(r.confidence[i]>0&&!float.IsNaN(p.x+p.y)&&!float.IsInfinity(p.x+p.y)&&p.x>=0&&p.x<fw&&p.y>=0&&p.y<fh){var color=r.confidence[i]>=r.minimumConfidence?new Color32(255,160,0,255):new Color32(255,40,60,255);Line(p-new Vector2(12,0),p+new Vector2(12,0),color);Line(p-new Vector2(0,12),p+new Vector2(0,12),color);}}
        }
        return colors;
    }
    public static string Explain(string gate,bool leaf=false)
    {
        string target=leaf?"门板":"门洞";
        switch(gate)
        {
            case "idle":return "先指向"+target+"，再开始识别";
            case "search":return "正在取图并搜索"+target;
            case "camera":return "相机没有新画面，请检查相机权限";
            case "leaf_color_missing":return "等待当前彩色画面";
            case "camera_pose":return "相机坐标尚未同步，请停稳后重试";
            case "model_error":return "识别运算出错，请重新点击一键识别";
            case "offscreen":return "指向不在相机画面内，请重新指向";
            case "not_detected":return target+"轮廓不完整，请靠近并停稳";
            case "corner_quality":return "角点不完整、尺寸太小或形状异常";
            case "pose_fit":return "已找到角点，但空间位置计算失败";
            case "off_target":return "候选门偏离指向，未采用";
            case "alignment":return "多帧位置对不上，请暂时保持门不动";
            case "stabilizing":return "已找到候选，正在多帧核对";
            case "locked":return leaf?"候选已稳定，请核对门板四边并确认":"候选已稳定，请检查内沿并确认";
            case "stale":return "画面过期或指向已改变，请停稳重试";
            default:return "等待识别结果";
        }
    }
    void Update(){if(imageTask==null||!imageTask.IsCompleted)return;var t=imageTask;imageTask=null;if(t.IsFaulted||destroyed)return;if(Preview==null||Preview.width!=imageWidth||Preview.height!=imageHeight){if(Preview!=null)Destroy(Preview);Preview=new Texture2D(imageWidth,imageHeight,TextureFormat.RGBA32,false);}Preview.SetPixels32(t.Result);Preview.Apply(false);}
    void OnDestroy(){destroyed=true;if(Instance==this)Instance=null;if(Preview!=null)Destroy(Preview);}
}
