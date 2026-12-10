using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
public static class DoorPanelRound73Check
{
    [Serializable] public class Stage{public string name;public double totalMs,warpMs,normalizeMs,solveMs,prepareMs;public int warpCalls,normalizeCalls,solveCalls,prepareCalls,identityCalls;}
    [Serializable] public class Micro{public string name;public double[] originalMs=new double[6],candidateMs=new double[6];}
    [Serializable] public class Report{public bool productionChanged=false,headsetTested=false;public int parityCases;public List<Stage> stages=new List<Stage>();public List<Micro> micro=new List<Micro>();}
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    static string Json(DoorPanelRefiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static string Json(DoorPanelRound73ProfileRefiner.Result r){r.milliseconds=0;return JsonUtility.ToJson(r);}
    static double Time(Action a){var w=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<512;i++)a();return w.Elapsed.TotalMilliseconds/512;}
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND73_OUTPUT"),input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");var report=new Report();var bank=File.ReadAllBytes(Path.Combine(input,"运行参考/panel_reference.bytes"));var old=new DoorPanelRefiner(bank);var profiler=new DoorPanelRound73ProfileRefiner(bank);var hard=JsonUtility.FromJson<DoorPanelRuntimeCheck.Manifest>(File.ReadAllText(Path.Combine(input,"运行参考/fixtures.json")));double msPerTick=1000d/System.Diagnostics.Stopwatch.Frequency;
        foreach(var f in hard.fixtures)
        {
            var bytes=File.ReadAllBytes(Path.Combine(hard.rgba_root,f.rgba));Need(Json(old.Refine(bytes,f.width,f.height,f.quad))==Json(profiler.Refine(bytes,f.width,f.height,f.quad)),"profile preserves output "+f.name);report.parityCases++;DoorPanelRound73ProfileRefiner.ClearProfile();var wall=System.Diagnostics.Stopwatch.StartNew();for(int n=0;n<3;n++)profiler.Refine(bytes,f.width,f.height,f.quad);double total=wall.Elapsed.TotalMilliseconds;
            report.stages.Add(new Stage{name=f.name,totalMs=total/3,warpMs=DoorPanelRound73ProfileRefiner.warpTicks*msPerTick/3,normalizeMs=DoorPanelRound73ProfileRefiner.normalizeTicks*msPerTick/3,solveMs=DoorPanelRound73ProfileRefiner.solveTicks*msPerTick/3,prepareMs=DoorPanelRound73ProfileRefiner.prepareTicks*msPerTick/3,warpCalls=DoorPanelRound73ProfileRefiner.warpCalls/3,normalizeCalls=DoorPanelRound73ProfileRefiner.normalizeCalls/3,solveCalls=DoorPanelRound73ProfileRefiner.solveCalls/3,prepareCalls=DoorPanelRound73ProfileRefiner.prepareCalls/3,identityCalls=DoorPanelRound73ProfileRefiner.identityCalls/3});
        }
        var patch=new byte[96*216];new System.Random(73).NextBytes(patch);var dest=new byte[14400];var matrices=new[]{new float[]{1,0,0,0,1,0,0,0,1},new float[]{1.02f,.01f,.23f,-.01f,.98f,-.1f,0,0,1},new float[]{1.02f,.01f,.23f,-.01f,.98f,-.1f,.0001f,-.0001f,1}};var names=new[]{"identity","affine","perspective"};
        for(int i=0;i<3;i++){report.micro.Add(new Micro{name=names[i]});DoorPanelImage.WarpMask(patch,matrices[i],dest);DoorPanelRound71Image.WarpMask(patch,matrices[i],dest);}
        for(int round=0;round<6;round++)for(int i=0;i<3;i++)
        {
            var m=matrices[i];var pair=report.micro[i];if(round%2==0){pair.originalMs[round]=Time(()=>DoorPanelImage.WarpMask(patch,m,dest));pair.candidateMs[round]=Time(()=>DoorPanelRound71Image.WarpMask(patch,m,dest));}else{pair.candidateMs[round]=Time(()=>DoorPanelRound71Image.WarpMask(patch,m,dest));pair.originalMs[round]=Time(()=>DoorPanelImage.WarpMask(patch,m,dest));}
        }
        File.WriteAllText(Path.Combine(root,"实际精修分段计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Round73] PROFILE COMPLETE fixtures="+report.parityCases);
    }
}
