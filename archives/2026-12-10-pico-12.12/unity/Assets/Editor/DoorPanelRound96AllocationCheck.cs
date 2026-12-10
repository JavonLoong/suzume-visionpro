using System;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
public static class DoorPanelRound96AllocationCheck
{
    [Serializable] public class Metric { public long value,count,bytesDelta;public int samples;public bool valid,byteCounterValid; }
    [Serializable] public class Pair { public string name;public Metric original,candidate; }
    [Serializable] public class Stat { public string name,unit,category; }
    [Serializable] public class Report { public List<Stat> stats=new List<Stat>();public Metric empty,oneArray,manyArrays;public long standardCounterControl;public List<Pair> full=new List<Pair>(); }
    static object keep;
    static Metric Measure(Action a)
    {
        using(var bytes=new ProfilerRecorder(ProfilerCategory.Memory,"GC Allocated In Frame",0))
        using(var rec=ProfilerRecorder.StartNew(ProfilerCategory.Internal,"GC.Alloc",32768,ProfilerRecorderOptions.CollectOnlyOnCurrentThread))
        {long before=bytes.CurrentValue;a();long after=bytes.CurrentValue;rec.Stop();var r=new Metric{samples=rec.Count,valid=rec.Valid,bytesDelta=after-before,byteCounterValid=bytes.Valid};for(int i=0;i<rec.Count;i++){var s=rec.GetSample(i);r.value+=s.Value;r.count+=s.Count;}return r;}
    }
    public static void Run()
    {
        var report=new Report();var handles=new List<ProfilerRecorderHandle>();ProfilerRecorderHandle.GetAvailable(handles);
        foreach(var h in handles){var d=ProfilerRecorderHandle.GetDescription(h);if(d.Name.Contains("GC.Alloc")||d.Name.Contains("GC Allocated"))report.stats.Add(new Stat{name=d.Name,unit=d.UnitType.ToString(),category=d.Category.ToString()});}
        long before=GC.GetAllocatedBytesForCurrentThread();keep=new byte[65536];report.standardCounterControl=GC.GetAllocatedBytesForCurrentThread()-before;
        report.empty=Measure(()=>{});report.oneArray=Measure(()=>keep=new byte[65536]);report.manyArrays=Measure(()=>{for(int i=0;i<10;i++)keep=new byte[65536];});
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND96_OUTPUT"),input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");
        var bank=File.ReadAllBytes(Path.Combine(input,"运行参考/panel_reference.bytes"));var a=new DoorPanelRound96Original(bank);var b=new DoorPanelRound96Refiner(bank);var hard=JsonUtility.FromJson<DoorPanelRuntimeCheck.Manifest>(File.ReadAllText(Path.Combine(input,"运行参考/fixtures.json")));
        foreach(var f in hard.fixtures){var bytes=File.ReadAllBytes(Path.Combine(hard.rgba_root,f.rgba));Action x=()=>keep=a.Refine(bytes,f.width,f.height,f.quad),y=()=>keep=b.Refine(bytes,f.width,f.height,f.quad);x();y();report.full.Add(new Pair{name=f.name,original=Measure(x),candidate=Measure(y)});}
        File.WriteAllText(Path.Combine(root,"分配计数器核对.json"),JsonUtility.ToJson(report,true));Debug.Log("[Round96] ALLOCATION CONTROL "+JsonUtility.ToJson(report.oneArray));
    }
}
