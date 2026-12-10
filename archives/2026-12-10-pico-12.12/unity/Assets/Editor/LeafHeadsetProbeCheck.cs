using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Unity.Barracuda;
public static class LeafHeadsetProbeCheck
{
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_LEAF_CHECK_OUTPUT");if(string.IsNullOrEmpty(root))throw new Exception("fixture directory required");
        foreach(string kind in new[]{"global","local"})
        {
            var asset=AssetDatabase.LoadAssetAtPath<NNModel>("Assets/Editor/LeafCandidateModels/"+(kind=="global"?"global_leaf":"leaf_final")+".onnx");
            ModelWriter.Save(Path.Combine(root,kind+".nn"),ModelLoader.Load(asset));
        }
        var results=new List<LeafBackendProbe.Result>();var run=LeafBackendProbe.Run(root,WorkerFactory.Type.CSharpBurst,results);
        try{while(run.MoveNext())System.Threading.Thread.Sleep(1);}finally{(run as IDisposable)?.Dispose();}
        var report=LeafBackendProbe.MakeReport(results);
        File.WriteAllText(Path.Combine(root,"Editor-runtime-probe-check.json"),JsonUtility.ToJson(report,true));
        if(results.Count!=18||!report.allPassed)throw new Exception("runtime probe did not preserve all reference outputs");
        // Cancellation must dispose an in-flight worker, then allow a fresh run.
        var cancelled=LeafBackendProbe.Run(root,WorkerFactory.Type.CSharpBurst,new List<LeafBackendProbe.Result>());
        try{cancelled.MoveNext();}finally{(cancelled as IDisposable)?.Dispose();}
        var resumedResults=new List<LeafBackendProbe.Result>();
        var resumed=LeafBackendProbe.Run(root,WorkerFactory.Type.CSharpBurst,resumedResults);
        try{while(resumed.MoveNext())System.Threading.Thread.Sleep(1);}finally{(resumed as IDisposable)?.Dispose();}
        var resumedReport=LeafBackendProbe.MakeReport(resumedResults);
        if(resumedResults.Count!=18||!resumedReport.allPassed)throw new Exception("fresh run after cancellation failed");
        File.WriteAllText(Path.Combine(root,"Editor-runtime-probe-after-cancel.json"),JsonUtility.ToJson(resumedReport,true));
        UnityEngine.Debug.Log("[LeafHeadsetProbeCheck] PASS 18 runtime numerical checks, in-flight disposal and 18 fresh checks after cancellation; no hardware control calls.");
    }
}
