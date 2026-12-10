using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

// Reproduce the missing-frame dependency in the currently active image path.
// Synthetic images with known geometry; not a neural-model or physical accuracy test.
public static class DoorFramelessIntegrationAudit
{
    [Serializable] class Row{public float angle;public bool paintedFrame;public DoorLeafImageCheck.Result result;public string grayFile;}
    [Serializable] class Report{public int framedAccepted,framelessAccepted;public bool dependencyReproduced;public string scope="synthetic image diagnosis of current runtime code; no head-mounted test";public List<Row> rows=new List<Row>();}
    static Vector2 Project(DoorCameraFrame f,Vector3 p)
    {p=f.cameraToWorld.inverse.MultiplyPoint3x4(p);return new Vector2(f.fx*p.x/p.z+f.cx,f.cy-f.fy*p.y/p.z);}
    static Vector3[] Opening()=>new[]{new Vector3(.054f,-.12f,0),new Vector3(-.054f,-.12f,0),new Vector3(.054f,.12f,0),new Vector3(-.054f,.12f,0)};
    static DoorCameraFrame Fixture(float angle,bool frame,float eye)
    {
        var f=new DoorCameraFrame{width=1280,height=960,fx=900,fy=900,cx=640,cy=480,time=10,poseCorrected=true,cameraToWorld=Matrix4x4.TRS(new Vector3(eye,0,.6f),Quaternion.Euler(0,180,0),Vector3.one),gray=new byte[1280*960]};
        for(int i=0;i<f.gray.Length;i++)f.gray[i]=85;
        var opening=Opening();var p=new Vector2[4];
        for(int i=0;i<4;i++)p[i]=Project(f,opening[i]);
        void Line(Vector2 a,Vector2 b)
        {int n=Math.Max(1,(int)Vector2.Distance(a,b)*2);for(int i=0;i<=n;i++){var at=Vector2.Lerp(a,b,i/(float)n);int x=(int)at.x,y=(int)at.y;for(int dx=-2;dx<=2;dx++)for(int dy=-2;dy<=2;dy++)if(x+dx>=0&&x+dx<f.width&&y+dy>=0&&y+dy<f.height)f.gray[(y+dy)*f.width+x+dx]=0;}}
        if(frame){Line(p[0],p[1]);Line(p[1],p[3]);Line(p[3],p[2]);Line(p[2],p[0]);}
        double a=angle*Math.PI/180;float pivot=.054f;
        for(int i=0;i<4;i++){var q=opening[i];p[i]=Project(f,new Vector3(pivot+(float)Math.Cos(a)*(q.x-pivot),q.y,-(float)Math.Sin(a)*(q.x-pivot)));}
        int[] ring={0,1,3,2};
        for(int y=0;y<f.height;y++)for(int x=0;x<f.width;x++)
        {
            bool plus=false,minus=false;var at=new Vector2(x+.5f,y+.5f);
            for(int i=0;i<4;i++){var start=p[ring[i]];var edge=p[ring[(i+1)%4]]-start;var q=at-start;float z=edge.x*q.y-edge.y*q.x;plus|=z>0;minus|=z<0;}
            if(!(plus&&minus))f.gray[y*f.width+x]=220;
        }
        return f;
    }
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_FRAMELESS_AUDIT_OUTPUT");if(string.IsNullOrEmpty(root))throw new Exception("Output required");Directory.CreateDirectory(root);var report=new Report();
        foreach(float angle in new[]{20f,40f,60f,80f,100f})foreach(bool frame in new[]{true,false})
        {
            var f=Fixture(angle,frame,angle>=80?.04f:0);var result=DoorLeafImageCheck.Analyze(f,Opening(),true,true);
            if(result.accepted){if(frame)report.framedAccepted++;else report.framelessAccepted++;}
            string name="合成_"+angle+"度_"+(frame?"有框":"无框")+"_1280x960.gray";File.WriteAllBytes(Path.Combine(root,name),f.gray);
            report.rows.Add(new Row{angle=angle,paintedFrame=frame,result=result,grayFile=name});
        }
        report.dependencyReproduced=report.framedAccepted>report.framelessAccepted;
        File.WriteAllText(Path.Combine(root,"无框旧流程诊断.json"),JsonUtility.ToJson(report,true));
        Debug.Log("[DoorFramelessAudit] framed="+report.framedAccepted+" frameless="+report.framelessAccepted+" dependencyReproduced="+report.dependencyReproduced+" FIX_NOT_IMPLEMENTED");
        if(!report.dependencyReproduced)throw new Exception("Expected frame-dependency diagnosis was not reproduced; inspect actual output rather than claim it.");
    }
}
