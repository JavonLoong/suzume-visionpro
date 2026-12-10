using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
public static class DoorPanelProfileRound38Check
{
    [Serializable] public class Row{public string name;public int round,iterations;public double totalMs,warpMs,statsMs,solveMs,prepareMs,regionalMs;}
    [Serializable] public class Report{public int fullExact,hardExact;public List<Row> rows=new List<Row>();public bool productionChanged=false,headsetTested=false;}
    static void Need(bool condition,string text){if(!condition)throw new Exception(text);}
    static string Normalize(DoorPanelRefiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static string Normalize(DoorPanelProfileRound38Refiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static byte[] ReadImage(DoorPanelRuntimeCheck.FullFixture f)
    {
        if(!string.IsNullOrEmpty(f.rgba))return File.ReadAllBytes(f.rgba);
        var texture=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
        try{Need(texture.LoadImage(File.ReadAllBytes(f.file),false)&&texture.width==f.width&&texture.height==f.height,"image "+f.name);var colors=texture.GetPixels32();var rgba=new byte[f.width*f.height*4];for(int y=0;y<f.height;y++)for(int x=0;x<f.width;x++){var c=colors[(f.height-1-y)*f.width+x];int at=(y*f.width+x)*4;rgba[at]=c.r;rgba[at+1]=c.g;rgba[at+2]=c.b;rgba[at+3]=255;}return rgba;}
        finally{UnityEngine.Object.DestroyImmediate(texture);}
    }
    public static void Run()
    {
        string input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT"),output=Environment.GetEnvironmentVariable("SUZUME_ROUND38_OUTPUT");var bank=File.ReadAllBytes(Path.Combine(input,"运行参考/panel_reference.bytes"));var actual=new DoorPanelRefiner(bank);var profile=new DoorPanelProfileRound38Refiner(bank);var report=new Report();
        var manifest=JsonUtility.FromJson<DoorPanelRuntimeCheck.FullManifest>(File.ReadAllText(Path.Combine(input,"运行参考/全量精修回放.json")));var cache=new List<byte[]>();
        foreach(var f in manifest.cases){var rgba=ReadImage(f);cache.Add(rgba);Need(Normalize(actual.Refine(rgba,f.width,f.height,f.quad))==Normalize(profile.Refine(rgba,f.width,f.height,f.quad)),"profile full parity "+f.name);report.fullExact++;}
        var hard=JsonUtility.FromJson<DoorPanelRuntimeCheck.Manifest>(File.ReadAllText(Path.Combine(input,"运行参考/fixtures.json")));
        foreach(var f in hard.fixtures){var rgba=File.ReadAllBytes(Path.Combine(hard.rgba_root,f.rgba));Need(Normalize(actual.Refine(rgba,f.width,f.height,f.quad))==Normalize(profile.Refine(rgba,f.width,f.height,f.quad)),"profile hard parity "+f.name);report.hardExact++;}
        double factor=1000.0/System.Diagnostics.Stopwatch.Frequency;
        for(int round=0;round<3;round++)for(int j=0;j<manifest.cases.Length;j++)
        {
            int i=(round&1)==0?j:manifest.cases.Length-1-j;var f=manifest.cases[i];var result=profile.Refine(cache[i],f.width,f.height,f.quad);
            report.rows.Add(new Row{name=f.name,round=round,iterations=profile.iterationCount,totalMs=result.milliseconds,warpMs=profile.warpTicks*factor,statsMs=profile.statsTicks*factor,solveMs=profile.solveTicks*factor,prepareMs=profile.prepareTicks*factor,regionalMs=profile.regionalTicks*factor});
        }
        File.WriteAllText(Path.Combine(output,"纹理精修分段计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Profile38] PASS "+report.fullExact+" hard "+report.hardExact);
    }
}
