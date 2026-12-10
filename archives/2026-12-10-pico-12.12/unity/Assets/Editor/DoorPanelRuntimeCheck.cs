using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

public static class DoorPanelRuntimeCheck
{
    [Serializable] public class ExpectedAlignment{public int slot,iterations;public float cc;public float[] warp;}
    [Serializable] public class Fixture{public string name,rgba,patch,descriptor;public int width,height;public Vector2[] quad;public ExpectedAlignment[] alignment;}
    [Serializable] public class Manifest{public string rgba_root,bank;public Fixture[] fixtures;}
    [Serializable] public class AlignmentRow{public int slot;public float correlationDifference,warpCornerDifference;public DoorPanelRefiner.Alignment actual;}
    [Serializable] public class Row{public string name;public int patchMaxError,patchDifferent;public double patchMeanError;public float descriptorMaxError;public List<AlignmentRow> alignment=new List<AlignmentRow>();public DoorPanelRefiner.Result result;}
    [Serializable] public class Report{public List<Row> rows=new List<Row>();public bool promoted=false,headsetTested=false;}
    [Serializable] public class FullFixture{public string name,file,rgba;public int width,height;public Vector2[] quad;}
    [Serializable] public class FullManifest{public FullFixture[] cases;}
    [Serializable] public class FullRow{public string name;public DoorPanelRefiner.Result result;}
    [Serializable] public class FullReport{public List<FullRow> rows=new List<FullRow>();}
    static Vector2 Transform(float[] m,Vector2 p){double z=(double)m[6]*p.x+(double)m[7]*p.y+m[8];return new Vector2((float)(((double)m[0]*p.x+(double)m[1]*p.y+m[2])/z),(float)(((double)m[3]*p.x+(double)m[4]*p.y+m[5])/z));}
    static float[] Floats(string path){var bytes=File.ReadAllBytes(path);var result=new float[bytes.Length/4];Buffer.BlockCopy(bytes,0,result,0,bytes.Length);return result;}
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");if(string.IsNullOrEmpty(root))throw new Exception("output required");string data=Path.Combine(root,"运行参考");var manifest=JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(data,"fixtures.json")));var net=new DoorPanelRefiner(File.ReadAllBytes(Path.Combine(data,manifest.bank)));var report=new Report();
        string images=Path.Combine(root,"Unity精修中间图");Directory.CreateDirectory(images);
        foreach(var f in manifest.fixtures)
        {
            byte[] rgba=File.ReadAllBytes(Path.Combine(manifest.rgba_root,f.rgba)),expected=File.ReadAllBytes(Path.Combine(data,f.patch));var actual=DoorPanelImage.Prepare(rgba,f.width,f.height,f.quad,out _);var row=new Row{name=f.name};
            for(int i=0;i<actual.Length;i++){int d=Math.Abs(actual[i]-expected[i]);row.patchMaxError=Math.Max(row.patchMaxError,d);row.patchMeanError+=d;if(d!=0)row.patchDifferent++;}row.patchMeanError/=actual.Length;File.WriteAllBytes(Path.Combine(images,f.name+"_prepared.u8"),actual);
            var descriptor=DoorPanelImage.Descriptor(expected);var expectedDescriptor=Floats(Path.Combine(data,f.descriptor));for(int i=0;i<descriptor.Length;i++)row.descriptorMaxError=Math.Max(row.descriptorMaxError,Math.Abs(descriptor[i]-expectedDescriptor[i]));
            foreach(var a in f.alignment)
            {
                var aligned=net.Align(expected,a.slot);float difference=0;foreach(var p in DoorPanelImage.Canonical)difference=Math.Max(difference,Vector2.Distance(Transform(a.warp,p),Transform(aligned.warp,p)));
                row.alignment.Add(new AlignmentRow{slot=a.slot,correlationDifference=Math.Abs(aligned.cc-a.cc),warpCornerDifference=difference,actual=aligned});
            }
            row.result=net.Refine(rgba,f.width,f.height,f.quad);report.rows.Add(row);Debug.Log("[DoorPanelRuntime] "+f.name+" patchMean="+row.patchMeanError+" accepted="+row.result.accepted+" ambiguous="+row.result.ambiguous+" ms="+row.result.milliseconds);
        }
        File.WriteAllText(Path.Combine(root,"Unity精修分阶段核对.json"),JsonUtility.ToJson(report,true));Debug.Log("[DoorPanelRuntime] COMPLETE stage evidence; not promoted to placement pipeline");
    }
    public static void Full()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");var manifest=JsonUtility.FromJson<FullManifest>(File.ReadAllText(Path.Combine(root,"运行参考/全量精修回放.json")));var net=new DoorPanelRefiner(File.ReadAllBytes(Path.Combine(root,"运行参考/panel_reference.bytes")));var report=new FullReport();
        foreach(var f in manifest.cases)
        {
            byte[] rgba;
            if(!string.IsNullOrEmpty(f.rgba))rgba=File.ReadAllBytes(f.rgba);
            else
            {
                var texture=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
                try{if(!texture.LoadImage(File.ReadAllBytes(f.file),false)||texture.width!=f.width||texture.height!=f.height)throw new Exception("image dimensions "+f.name);var colors=texture.GetPixels32();rgba=new byte[f.width*f.height*4];for(int y=0;y<f.height;y++)for(int x=0;x<f.width;x++){var c=colors[(f.height-1-y)*f.width+x];int at=(y*f.width+x)*4;rgba[at]=c.r;rgba[at+1]=c.g;rgba[at+2]=c.b;rgba[at+3]=255;}}
                finally{UnityEngine.Object.DestroyImmediate(texture);}
            }
            var result=net.Refine(rgba,f.width,f.height,f.quad);report.rows.Add(new FullRow{name=f.name,result=result});Debug.Log("[DoorPanelFull] "+f.name+" accepted="+result.accepted+" ambiguous="+result.ambiguous);
        }
        bool cancelled=false;try{net.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){cancelled=true;}if(!cancelled)throw new Exception("panel cancellation failed");
        File.WriteAllText(Path.Combine(root,"Unity全量精修回放.json"),JsonUtility.ToJson(report,true));Debug.Log("[DoorPanelFull] COMPLETE "+report.rows.Count+" plus cancellation; development replay only");
    }
    public static void RunAll(){Run();Full();}
}
