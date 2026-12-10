using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using Unity.Barracuda;
using UnityEditor;

public static class DoorBoundaryRound30Check
{
    [Serializable] public class Case{public string name,rgba;public int width,height;public Vector2[] quad,expected_quad;public bool accepted,negative;}
    [Serializable] public class Manifest{public Case[] cases;}
    [Serializable] public class Row{public string name;public float difference;public DoorPanelRefiner.Result result;}
    [Serializable] public class Report{public List<Row> rows=new List<Row>();public List<string> checks=new List<string>();public bool headsetTested=false;}
    static Report report;
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);report.checks.Add("PASS "+why);}
    static void Drain(IEnumerator root,Action tick=null)
    {
        var stack=new Stack<IEnumerator>();stack.Push(root);var watch=System.Diagnostics.Stopwatch.StartNew();
        try{while(stack.Count>0){if(watch.Elapsed.TotalSeconds>15)throw new TimeoutException("boundary test drain");var r=stack.Peek();if(!r.MoveNext()){(stack.Pop() as IDisposable)?.Dispose();continue;}if(r.Current is IEnumerator nested)stack.Push(nested);else{tick?.Invoke();Thread.Sleep(1);}}}
        finally{while(stack.Count>0)(stack.Pop() as IDisposable)?.Dispose();}
    }
    sealed class Fake:IDoorBoundaryRefinement
    {
        public bool IsRunning{get;private set;}public int calls;public string mode="good";
        public IEnumerator RefineAsync(byte[] bytes,int w,int h,Vector2[] seed,Action<DoorBoundaryRefinement.Result> done,Func<bool> current)
        {
            calls++;IsRunning=true;
            try{yield return null;if(mode=="throw")throw new InvalidOperationException("intentional boundary fault");yield return null;
                var q=(Vector2[])seed.Clone();for(int k=0;k<4;k++)q[k]+=Vector2.right*2;if(mode=="invalid")q[0].x=-100;
                // Deliberately tries to publish even when cancelled; outer owner must reject it.
                done(new DoorBoundaryRefinement.Result{applied=true,corners=q,reason="fixture"});
            }finally{IsRunning=false;}
        }
        public void Dispose(){}
    }
    static void Lifecycle(Case f,Case accepted,byte[] bank)
    {
        var bytes=File.ReadAllBytes(f.rgba);var yes=File.ReadAllBytes(accepted.rgba);var fake=new Fake();
        using(var panel=new DoorPanelRefinement(bank,fake))
        {
            DoorPanelRefiner.Result result=null;
            Drain(panel.RefineAsync(yes,accepted.width,accepted.height,accepted.quad,r=>result=r,()=>true));Check(result.accepted&&!result.boundaryAttempted&&fake.calls==0,"accepted texture bypasses boundary stage");
            Drain(panel.RefineAsync(bytes,f.width,f.height,f.quad,r=>result=r,()=>true));Check(!result.accepted&&result.boundaryAttempted&&result.boundaryApplied&&!result.precisionVerified,"boundary correction never certifies template or measured precision");
            fake.mode="invalid";Drain(panel.RefineAsync(bytes,f.width,f.height,f.quad,r=>result=r,()=>true));Check(!result.boundaryApplied&&result.corners[0]==f.quad[0],"invalid boundary result retains original");
            fake.mode="throw";Drain(panel.RefineAsync(bytes,f.width,f.height,f.quad,r=>result=r,()=>true));Check(!result.boundaryApplied&&panel.LastFailure!=null&&!panel.IsRunning,"boundary failure falls back and releases owner");
            fake.mode="good";Drain(panel.RefineAsync(bytes,f.width,f.height,f.quad,r=>result=r,()=>true));Check(result.boundaryApplied&&panel.LastFailure==null,"panel reusable after boundary failure");
            bool valid=true,seen=false;int callbacks=0;
            Drain(panel.RefineAsync(bytes,f.width,f.height,f.quad,r=>callbacks++,()=>valid),()=>{if(fake.IsRunning){valid=seen;seen=true;}});
            Check(seen&&callbacks==0&&!panel.IsRunning,"invalidated boundary request cannot revive or publish");
        }
        using(var boundary=DoorBoundaryRefinement.Create())
        {
            foreach(string phase in new[]{"preparing","scheduling","readback","decoding","publishing"})
            {
                int callbacks=0;bool invalidated=false;
                bool Valid(){if(boundary.Stage==phase&&!invalidated){invalidated=true;return false;}return true;}
                Drain(boundary.RefineAsync(bytes,f.width,f.height,f.quad,r=>callbacks++,Valid));
                Check(invalidated&&callbacks==0&&!boundary.IsRunning,"real worker cancellation drained at "+phase);
                DoorBoundaryRefinement.Result recovered=null;Drain(boundary.RefineAsync(bytes,f.width,f.height,f.quad,r=>recovered=r,()=>true));
                Check(recovered!=null&&!boundary.IsRunning,"real worker reusable after "+phase);
            }
            var first=boundary.RefineAsync(bytes,f.width,f.height,f.quad,r=>{},()=>true);Check(first.MoveNext()&&boundary.IsRunning,"first operation owns worker while pending");bool busy=false;
            try{var second=boundary.RefineAsync(bytes,f.width,f.height,f.quad,r=>{},()=>true);second.MoveNext();}catch(InvalidOperationException){busy=true;}
            Check(busy,"concurrent request cannot reuse tensors");Drain(first);
        }
        using(var boundary=DoorBoundaryRefinement.Create())
        {
            bool disposed=false;int callbacks=0;
            Drain(boundary.RefineAsync(bytes,f.width,f.height,f.quad,r=>callbacks++,()=>true),()=>{if(!disposed){boundary.Dispose();disposed=true;}});
            Check(disposed&&callbacks==0&&!boundary.IsRunning,"dispose drains worker with no late publication");
        }
    }
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND30_OUTPUT");report=new Report();var manifest=JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(root,"完整流程回放输入.json")));
        byte[] bank=Resources.Load<TextAsset>("DoorPanel/panel_reference").bytes;
        Case no=null,yes=null;foreach(var f in manifest.cases){if(!f.negative){if(f.accepted&&yes==null)yes=f;if(!f.accepted&&no==null)no=f;}}
        if(no==null||yes==null)throw new Exception("both texture outcomes required");Lifecycle(no,yes,bank);
        using(var pipeline=DoorPanelRefinement.Create())
        {
            foreach(var f in manifest.cases)
            {
                var rgba=File.ReadAllBytes(f.rgba);DoorPanelRefiner.Result result=null;int calls=0;
                Drain(pipeline.RefineAsync(rgba,f.width,f.height,f.quad,r=>{result=r;calls++;},()=>true));
                Check(calls==1&&result!=null&&!pipeline.IsRunning,"one complete production callback "+f.name);
                Check(result.accepted==f.accepted,"template decision preserved "+f.name);
                Check(result.boundaryAttempted!=f.accepted,"only uncertain template launches boundary "+f.name);
                var row=new Row{name=f.name,result=result};
                if(!f.negative){for(int k=0;k<4;k++)row.difference=Math.Max(row.difference,Vector2.Distance(result.corners[k],f.expected_quad[k]));Check(row.difference<.02f,"production result matches verified candidate "+f.name);}
                report.rows.Add(row);Debug.Log("[Boundary30] "+f.name+" difference="+row.difference+" applied="+result.boundaryApplied);
            }
        }
        File.WriteAllText(Path.Combine(root,"异步完整流程回放.json"),JsonUtility.ToJson(report,true));Debug.Log("[Boundary30] COMPLETE "+report.rows.Count+" checks="+report.checks.Count);
    }
    public static void Regression(){Run();DoorLeafReferenceCheck.RunAll();DoorExposurePoseRound21Check.Run();}
    public static void RegressionOnly(){DoorLeafReferenceCheck.RunAll();DoorExposurePoseRound21Check.Run();}
    public static void VisualOnly()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND30_OUTPUT");DoorVisualReleaseCheck.Out=Path.Combine(root,"视觉渲染回归");Directory.CreateDirectory(DoorVisualReleaseCheck.Out);
        UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
        var flags=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic;
        foreach(var name in new[]{"ImageChecks","FusionChecks","RenderChecks"})typeof(DoorVisualReleaseCheck).GetMethod(name,flags).Invoke(null,null);
        var checks=(List<string>)typeof(DoorVisualReleaseCheck).GetField("checks",flags).GetValue(null);File.WriteAllLines(Path.Combine(root,"视觉与渲染检查.txt"),checks);Debug.Log("[Boundary30] VISUAL PASS "+checks.Count);
    }
    [Serializable] class AssetRow{public string name,sha256;public int bytes;}
    [Serializable] class AssetReport{public List<AssetRow> models=new List<AssetRow>();}
    public static void Build()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND30_OUTPUT");var asset=Resources.Load<NNModel>("DoorBoundary/edge");if(asset?.modelData?.Value==null)throw new Exception("boundary asset missing");
        File.WriteAllBytes(Path.Combine(root,"Editor导入边界模型.bytes"),asset.modelData.Value);DoorExposurePoseRound21Check.BuildTestPackage();
        string manifest=Environment.GetEnvironmentVariable("SUZUME_RELEASE_ASSET_CHECK");var hashes=JsonUtility.FromJson<AssetReport>(File.ReadAllText(manifest));
        using(var hash=System.Security.Cryptography.SHA256.Create())hashes.models.Add(new AssetRow{name="edge",bytes=asset.modelData.Value.Length,sha256=BitConverter.ToString(hash.ComputeHash(asset.modelData.Value)).Replace("-","").ToLowerInvariant()});
        File.WriteAllText(manifest,JsonUtility.ToJson(hashes,true));
    }
}
