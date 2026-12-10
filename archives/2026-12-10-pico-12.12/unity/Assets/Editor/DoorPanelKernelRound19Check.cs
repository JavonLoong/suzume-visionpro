using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;

// Run the same production methods in separate before/after compilations.
// No duplicated implementation or substitute decoder is timed here.
public static class DoorPanelKernelRound19Check
{
    [Serializable] public class Row {public string name,patchHash,output;public double[] prepareMs,warpMs,refineMs;}
    [Serializable] public class Report {public string tag;public List<Row> rows=new List<Row>();public List<string> stressHashes=new List<string>();public bool headsetTested=false;}
    static string Hash(byte[] data){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(data)).Replace("-","");}
    static string Hash(float[] data){var b=new byte[data.Length*4];Buffer.BlockCopy(data,0,b,0,b.Length);return Hash(b);}
    static double Time(Action action,int n){var w=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<n;i++)action();return w.Elapsed.TotalMilliseconds/n;}
    public static void Run()
    {
        string input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT"),output=Environment.GetEnvironmentVariable("SUZUME_ROUND19_OUTPUT"),tag=Environment.GetEnvironmentVariable("SUZUME_KERNEL_TAG");
        if(string.IsNullOrEmpty(input)||string.IsNullOrEmpty(output)||string.IsNullOrEmpty(tag))throw new Exception("input, output and tag required");
        var manifest=JsonUtility.FromJson<DoorPanelRuntimeCheck.Manifest>(File.ReadAllText(Path.Combine(input,"运行参考/fixtures.json")));
        var net=new DoorPanelRefiner(File.ReadAllBytes(Path.Combine(input,"运行参考/panel_reference.bytes")));var report=new Report{tag=tag};var frames=new List<byte[]>();var patches=new List<byte[]>();
        foreach(var f in manifest.fixtures)
        {
            var rgba=File.ReadAllBytes(Path.Combine(manifest.rgba_root,f.rgba));var patch=DoorPanelImage.Prepare(rgba,f.width,f.height,f.quad,out _);frames.Add(rgba);patches.Add(patch);
            var result=net.Refine(rgba,f.width,f.height,f.quad);result.milliseconds=0;
            report.rows.Add(new Row{name=f.name,patchHash=Hash(patch),output=JsonUtility.ToJson(result),prepareMs=new double[4],warpMs=new double[4],refineMs=new double[4]});
        }
        // Alternate forward/reverse fixture order. Time the same call site in all builds.
        var identity=new float[]{1,0,0,0,1,0,0,0,1};var values=new float[DoorPanelRefiner.Samples];
        for(int round=0;round<4;round++)for(int j=0;j<manifest.fixtures.Length;j++)
        {
            int i=(round&1)==0?j:manifest.fixtures.Length-1-j;var f=manifest.fixtures[i];var row=report.rows[i];
            row.prepareMs[round]=Time(()=>DoorPanelImage.Prepare(frames[i],f.width,f.height,f.quad,out _),8);
            row.warpMs[round]=Time(()=>DoorPanelImage.WarpMask(patches[i],identity,values),30);
            row.refineMs[round]=Time(()=>net.Refine(frames[i],f.width,f.height,f.quad),1);
        }
        // Seeded stress cases cover borders and coordinate rounding, not just accepted doors.
        var rng=new System.Random(1907);var randomPatch=new byte[96*216];rng.NextBytes(randomPatch);
        for(int i=0;i<200;i++)
        {
            float F(float n)=>(float)(rng.NextDouble()*2-1)*n;
            var m=new float[]{1+F(.4f),F(.2f),F(140),F(.2f),1+F(.4f),F(250),F(.001f),F(.001f),1};
            DoorPanelImage.WarpMask(randomPatch,m,values);report.stressHashes.Add(Hash(values));
        }
        for(int i=0;i<20;i++)
        {
            const int w=151,h=269;var rgba=new byte[w*h*4];rng.NextBytes(rgba);
            var q=new[]{new Vector2(1+rng.Next(20),1+rng.Next(20)),new Vector2(125+rng.Next(25),1+rng.Next(20)),new Vector2(125+rng.Next(25),245+rng.Next(23)),new Vector2(1+rng.Next(20),245+rng.Next(23))};
            report.stressHashes.Add(Hash(DoorPanelImage.Prepare(rgba,w,h,q,out _)));
        }
        Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,tag+".json"),JsonUtility.ToJson(report,true));Debug.Log("[DoorPanelKernelRound19] COMPLETE "+tag+" production calls, 13 fixtures and 220 stress hashes; desktop only");
    }
}
