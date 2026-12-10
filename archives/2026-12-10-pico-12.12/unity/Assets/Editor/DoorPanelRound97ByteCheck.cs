using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Profiling;
public static class DoorPanelRound97ByteCheck
{
    [Serializable] public class Row { public string marker;public long bytes;public int allocations,frame; }
    [Serializable] public class Report { public string method="RawFrameDataView GC.Alloc metadata within explicit markers";public bool headsetTested=false;public List<Row> rows=new List<Row>(); }
    static readonly List<Action> actions=new List<Action>();static readonly List<string> names=new List<string>();static readonly HashSet<string> seen=new HashSet<string>();static readonly Report report=new Report();
    static object keep;static string output;static int phase;static double deadline;
    static void Add(string name,Action action){names.Add("Round97Allocation/"+name);actions.Add(action);}
    public static void Run()
    {
        output=Environment.GetEnvironmentVariable("SUZUME_ROUND97_OUTPUT");string input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");
        var bank=File.ReadAllBytes(Path.Combine(input,"运行参考/panel_reference.bytes"));var a=new DoorPanelRound97Original(bank);var b=new DoorPanelRound97Refiner(bank);var hard=JsonUtility.FromJson<DoorPanelRuntimeCheck.Manifest>(File.ReadAllText(Path.Combine(input,"运行参考/fixtures.json")));
        Add("empty",()=>{});Add("oneArray",()=>keep=new byte[65536]);Add("tenArrays",()=>{for(int i=0;i<10;i++)keep=new byte[65536];});
        foreach(var f in hard.fixtures){var bytes=File.ReadAllBytes(Path.Combine(hard.rgba_root,f.rgba));Action x=()=>keep=a.Refine(bytes,f.width,f.height,f.quad),y=()=>keep=b.Refine(bytes,f.width,f.height,f.quad);x();y();Add(f.name+"/original",x);Add(f.name+"/candidate",y);}
        ProfilerDriver.ClearAllFrames();ProfilerDriver.profileEditor=true;ProfilerDriver.enabled=true;Profiler.enabled=true;deadline=EditorApplication.timeSinceStartup+45;EditorApplication.update+=Update;
    }
    static void Update()
    {
        try
        {
            if(phase++<3)return;
            if(phase==4){for(int i=0;i<actions.Count;i++){Profiler.BeginSample(names[i]);try{actions[i]();}finally{Profiler.EndSample();}}return;}
            for(int frame=ProfilerDriver.firstFrameIndex;frame<=ProfilerDriver.lastFrameIndex;frame++)
            {
                using(var data=ProfilerDriver.GetRawFrameDataView(frame,0))
                {
                    if(!data.valid)continue;int marker=data.GetMarkerId("GC.Alloc");
                    for(int i=0;i<data.sampleCount;i++)
                    {
                        string n=data.GetSampleName(i);if(!n.StartsWith("Round97Allocation/",StringComparison.Ordinal)||seen.Contains(n))continue;
                        var row=new Row{marker=n,frame=frame};int end=i+1+data.GetSampleChildrenCountRecursive(i);
                        for(int j=i+1;j<end;j++)if(data.GetSampleMarkerId(j)==marker){if(data.GetSampleMetadataCount(j)<1)throw new Exception("Missing allocation size");row.bytes+=data.GetSampleMetadataAsLong(j,0);row.allocations++;}
                        report.rows.Add(row);seen.Add(n);
                    }
                }
            }
            if(seen.Count==names.Count)
            {
                File.WriteAllText(Path.Combine(output,"精修真实分配字节.json"),JsonUtility.ToJson(report,true));
                var empty=report.rows.Find(r=>r.marker.EndsWith("/empty"));var one=report.rows.Find(r=>r.marker.EndsWith("/oneArray"));var ten=report.rows.Find(r=>r.marker.EndsWith("/tenArrays"));
                if(empty.bytes!=0||empty.allocations!=0||one.bytes<65536||one.allocations!=1||ten.bytes!=10*one.bytes||ten.allocations!=10)throw new Exception("Allocation positive controls failed");
                Debug.Log("[Round97] BYTE CONTROL PASS "+one.bytes+" bytes per65536byte array");Finish(0);
            }
            else if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Profiler frame capture timeout "+seen.Count+"/"+names.Count);
        }
        catch(Exception e){Debug.LogException(e);Finish(1);}
    }
    static void Finish(int code){EditorApplication.update-=Update;Profiler.enabled=false;ProfilerDriver.enabled=false;ProfilerDriver.profileEditor=false;EditorApplication.Exit(code);}
}
