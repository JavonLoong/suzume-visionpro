using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

public static class DoorPanelAsyncCheck
{
    static void Drain(IEnumerator routine,Action step=null){var stack=new Stack<IEnumerator>();stack.Push(routine);var watch=System.Diagnostics.Stopwatch.StartNew();try{while(stack.Count>0){if(watch.Elapsed.TotalSeconds>15)throw new TimeoutException();var r=stack.Peek();if(!r.MoveNext()){(stack.Pop() as IDisposable)?.Dispose();continue;}if(r.Current is IEnumerator nested)stack.Push(nested);else{step?.Invoke();Thread.Sleep(1);}}}finally{while(stack.Count>0)(stack.Pop() as IDisposable)?.Dispose();}}
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");var manifest=JsonUtility.FromJson<DoorPanelRuntimeCheck.Manifest>(File.ReadAllText(Path.Combine(root,"运行参考/fixtures.json")));var f=manifest.fixtures[0];var rgba=File.ReadAllBytes(Path.Combine(manifest.rgba_root,f.rgba));byte[] bank=File.ReadAllBytes(Path.Combine(root,"运行参考/panel_reference.bytes"));var checks=new List<string>();
        void Check(bool ok,string text){if(!ok)throw new Exception(text);checks.Add("PASS "+text);}
        using(var net=new DoorPanelRefinement(bank))
        {
            DoorPanelRefiner.Result result=null;int callbacks=0,yields=0;
            Drain(net.RefineAsync(rgba,f.width,f.height,f.quad,r=>{result=r;callbacks++;},()=>true),()=>yields++);Check(result?.accepted==true&&yields>0&&!net.IsRunning,"real refinement yields while worker runs and returns accepted geometry");
            callbacks=0;Drain(net.RefineAsync(rgba,f.width,f.height,f.quad,r=>callbacks++,()=>false));Check(callbacks==0&&!net.IsRunning,"cancel before worker launch produces no callback");
            bool valid=true;Drain(net.RefineAsync(rgba,f.width,f.height,f.quad,r=>callbacks++,()=>valid),()=>valid=false);Check(callbacks==0&&!net.IsRunning,"cancel after yield drains worker without publication");
            int polls=0;Drain(net.RefineAsync(rgba,f.width,f.height,f.quad,r=>callbacks++,()=>++polls!=2));Check(callbacks==0&&!net.IsRunning,"invalidated request cannot revive when predicate later returns true");
            result=null;Drain(net.RefineAsync(new byte[1],f.width,f.height,f.quad,r=>{result=r;callbacks++;},()=>true));Check(callbacks==1&&result==null&&net.LastFailure!=null&&!net.IsRunning,"bad image falls back without keeping frame ownership");
            Drain(net.RefineAsync(rgba,f.width,f.height,f.quad,r=>result=r,()=>true));Check(result?.accepted==true&&net.LastFailure==null&&!net.IsRunning,"worker reusable after cancellation and bad image");
        }
        using(var net=new DoorPanelRefinement(bank)){bool disposed=false;int callbacks=0;Drain(net.RefineAsync(rgba,f.width,f.height,f.quad,r=>callbacks++,()=>true),()=>{if(!disposed){net.Dispose();disposed=true;}});Check(disposed&&callbacks==0&&!net.IsRunning,"dispose during background work produces no late result");}
        File.WriteAllLines(Path.Combine(root,"精修后台取消与恢复检查.txt"),checks);Debug.Log("[DoorPanelAsyncCheck] PASS "+checks.Count);
    }
}
