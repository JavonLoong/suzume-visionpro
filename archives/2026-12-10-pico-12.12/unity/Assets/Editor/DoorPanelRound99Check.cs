using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
public static class DoorPanelRound99Check
{
    [Serializable] public class Pair { public string name;public double[] originalMs=new double[6],candidateMs=new double[6]; }
    [Serializable] public class Report { public int imageCases,imageConcurrentCases,imageOwnershipCases;public int alignCases,concurrentCases,ownershipCases,fullCases,hardCases,cancellationCases;public bool productionChanged=false,headsetTested=false;public List<Pair> timing=new List<Pair>(); }
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    static string Json(DoorPanelRound99Original.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static string Json(DoorPanelRound99Refiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static double Time(Action a,int count){var w=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<count;i++)a();return w.Elapsed.TotalMilliseconds/count;}
    
    static byte[] Image(DoorPanelRuntimeCheck.FullFixture f)
    {
        if(!string.IsNullOrEmpty(f.rgba))return File.ReadAllBytes(f.rgba);var t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        try{Need(t.LoadImage(File.ReadAllBytes(f.file),false),f.name);var c=t.GetPixels32();var b=new byte[f.width*f.height*4];for(int y=0;y<f.height;y++)for(int x=0;x<f.width;x++){var p=c[(f.height-1-y)*f.width+x];int i=(y*f.width+x)*4;b[i]=p.r;b[i+1]=p.g;b[i+2]=p.b;b[i+3]=255;}return b;}finally{UnityEngine.Object.DestroyImmediate(t);}
    }
    public static void Run()
    {
        var report=new Report();string root=Environment.GetEnvironmentVariable("SUZUME_ROUND99_OUTPUT"),input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");Directory.CreateDirectory(root);
        var bank=File.ReadAllBytes(Path.Combine(input,"运行参考/panel_reference.bytes"));var old=new DoorPanelRound99Original(bank);var candidate=new DoorPanelRound99Refiner(bank);var rng=new System.Random(7196);
        var shared=new DoorPanelRound99Image.PreparationWorkspace(true);byte[] retained=null;string retainedHash=null;
        var imagesToCheck=new List<byte[]>();var quadsToCheck=new List<Vector2[]>();
        for(int test=0;test<240;test++)
        {
            const int w=128,h=256;var bytes=new byte[w*h*4];
            if(test<32)for(int i=0;i<bytes.Length;i++)bytes[i]=(byte)(test*8);
            else if(test<160)rng.NextBytes(bytes);
            else for(int y=0;y<h;y++)for(int x=0;x<w;x++)for(int c=0;c<4;c++)bytes[(y*w+x)*4+c]=(byte)((x/(1+test%13)+y/(1+test%17)+c)%2==0?255:0);
            float t=test%17;var quad=new[]{new Vector2(1+t,1+t),new Vector2(126-t,3+t),new Vector2(125-t,254-t),new Vector2(2+t,252-t)};
            var a=DoorPanelRound99OriginalImage.Prepare(bytes,w,h,quad,out var ma);var b=DoorPanelRound99Image.Prepare(bytes,w,h,quad,out var mb,shared);
            Need(Convert.ToBase64String(a)==Convert.ToBase64String(b),"image bytes "+test);Need(string.Join(",",ma)==string.Join(",",mb),"image mapping "+test);report.imageCases++;
            if(retained==null){retained=b;retainedHash=Convert.ToBase64String(b);}else{Need(Convert.ToBase64String(retained)==retainedHash&&!ReferenceEquals(retained,b),"returned patch ownership");report.imageOwnershipCases++;}
            imagesToCheck.Add(bytes);quadsToCheck.Add(quad);
        }
        Parallel.For(0,32,i=>{var a=DoorPanelRound99OriginalImage.Prepare(imagesToCheck[i+32],128,256,quadsToCheck[i+32],out _);var b=DoorPanelRound99Image.Prepare(imagesToCheck[i+32],128,256,quadsToCheck[i+32],out _);Need(Convert.ToBase64String(a)==Convert.ToBase64String(b),"concurrent image "+i);});report.imageConcurrentCases=32;
        var pool=new byte[80][];
        for(int test=0;test<pool.Length;test++)
        {
            var patch=new byte[96*216];pool[test]=patch;
            if(test<32)for(int i=0;i<patch.Length;i++)patch[i]=(byte)(test*8);
            else if(test<64)rng.NextBytes(patch);
            else for(int y=0;y<216;y++)for(int x=0;x<96;x++)patch[y*96+x]=(byte)((x/(1+test%13)+y/(1+test%17))%2==0?255:0);
            for(int slot=0;slot<old.templates.Length;slot++)
            {
                var a=old.Align(patch,slot);var b=candidate.Align(patch,slot);
                Need(JsonUtility.ToJson(a)==JsonUtility.ToJson(b),"align "+test+"/"+slot);report.alignCases++;
            }
        }
        Parallel.For(0,32,i=>{int slot=i%old.templates.Length;Need(JsonUtility.ToJson(old.Align(pool[32+i],slot))==JsonUtility.ToJson(candidate.Align(pool[32+i],slot)),"concurrent "+i);});report.concurrentCases=32;
        var held=candidate.Align(pool[64],0);string heldJson=JsonUtility.ToJson(held);for(int i=0;i<16;i++){candidate.Align(pool[i+32],i%old.templates.Length);Need(JsonUtility.ToJson(held)==heldJson,"returned best is owned");report.ownershipCases++;}
        for(int limit=0;limit<8;limit++)
        {
            int ac=0,bc=0;string ae=null,be=null;DoorPanelRound99Original.Alignment a=null;DoorPanelRound99Refiner.Alignment b=null;
            try{a=old.Align(old.templates[0].patch,0,()=>ac++<limit);}catch(Exception e){ae=e.GetType().FullName;}
            try{b=candidate.Align(candidate.templates[0].patch,0,()=>bc++<limit);}catch(Exception e){be=e.GetType().FullName;}
            Need(ae==be&&ac==bc,"cancellation callback "+limit);if(a!=null)Need(JsonUtility.ToJson(a)==JsonUtility.ToJson(b),"completed cancellation case");report.cancellationCases++;
        }
        var full=JsonUtility.FromJson<DoorPanelRuntimeCheck.FullManifest>(File.ReadAllText(Path.Combine(input,"运行参考/全量精修回放.json")));
        foreach(var f in full.cases){var bytes=Image(f);var pa=DoorPanelRound99OriginalImage.Prepare(bytes,f.width,f.height,f.quad,out var ma);var pb=DoorPanelRound99Image.Prepare(bytes,f.width,f.height,f.quad,out var mb,shared);Need(Convert.ToBase64String(pa)==Convert.ToBase64String(pb)&&string.Join(",",ma)==string.Join(",",mb),"real image "+f.name);report.imageCases++;Need(Json(old.Refine(bytes,f.width,f.height,f.quad))==Json(candidate.Refine(bytes,f.width,f.height,f.quad)),"full parity "+f.name);report.fullCases++;}
        var hard=JsonUtility.FromJson<DoorPanelRuntimeCheck.Manifest>(File.ReadAllText(Path.Combine(input,"运行参考/fixtures.json")));var images=new List<byte[]>();
        foreach(var f in hard.fixtures){var bytes=File.ReadAllBytes(Path.Combine(hard.rgba_root,f.rgba));images.Add(bytes);Need(Json(old.Refine(bytes,f.width,f.height,f.quad))==Json(candidate.Refine(bytes,f.width,f.height,f.quad)),"hard parity "+f.name);report.hardCases++;report.timing.Add(new Pair{name=f.name});}
        bool ca=false,cb=false;try{old.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){ca=true;}try{candidate.Refine(new byte[16],2,2,new Vector2[4],()=>false);}catch(OperationCanceledException){cb=true;}Need(ca&&cb,"early cancellation");report.cancellationCases++;
        Parallel.For(0,hard.fixtures.Length,i=>{var f=hard.fixtures[i];Need(Json(old.Refine(images[i],f.width,f.height,f.quad))==Json(candidate.Refine(images[i],f.width,f.height,f.quad)),"concurrent full "+f.name);});report.concurrentCases+=hard.fixtures.Length;
        for(int round=0;round<6;round++)for(int j=0;j<hard.fixtures.Length;j++)
        {
            int i=round%2==0?j:hard.fixtures.Length-1-j;var f=hard.fixtures[i];var bytes=images[i];var p=report.timing[i];Action a=()=>old.Refine(bytes,f.width,f.height,f.quad),b=()=>candidate.Refine(bytes,f.width,f.height,f.quad);
            if(round%2==0){p.originalMs[round]=Time(a,3);p.candidateMs[round]=Time(b,3);}else{p.candidateMs[round]=Time(b,3);p.originalMs[round]=Time(a,3);}
        }
        File.WriteAllText(Path.Combine(root,"精修一致性与分配计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Round99] PASS full="+report.fullCases+" align="+report.alignCases);
        DoorPanelRound99ByteCheck.Run();
    }
}
