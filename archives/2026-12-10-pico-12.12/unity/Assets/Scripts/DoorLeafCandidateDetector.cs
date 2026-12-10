using System;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Barracuda;
using Stopwatch=System.Diagnostics.Stopwatch;

// Runtime implementation of the P12 mixed BASE proposal model only.
// P7 fallback, texture matching and the P13 one-shot precision refiner are NOT included.
// Candidate output never changes the fixed aperture or sends servo commands.
public interface IDoorLeafCandidateDetector : IDisposable
{
    bool IsRunning {get;}
    IEnumerator DetectAsync(byte[] rgba,int width,int height,Action<DoorLeafCandidateMath.Candidate> complete,Func<bool> current);
}
public sealed class DoorLeafCandidateDetector : IDoorLeafCandidateDetector
{
    readonly IWorker global,local;
    readonly float[] globalInput=new float[384*216*5],localInput=new float[320*320*5];
    readonly DoorLeafCandidateMath.Workspace globalMemory=new DoorLeafCandidateMath.Workspace(),localMemory=new DoorLeafCandidateMath.Workspace();
    bool disposed,globalScheduled,localScheduled;
    public bool IsRunning {get;private set;}
    public double MaximumSliceMilliseconds {get;private set;}
    public double LastMilliseconds {get;private set;}
    public int LastPasses {get;private set;}
    public static DoorLeafCandidateDetector Create()
    {
        var a=Resources.Load<NNModel>("DoorLeaf/global");var b=Resources.Load<NNModel>("DoorLeaf/local");
        if(a==null||b==null)throw new InvalidOperationException("moving leaf models missing");
        return new DoorLeafCandidateDetector(ModelLoader.Load(a),ModelLoader.Load(b));
    }
    public DoorLeafCandidateDetector(Model a,Model b)
    {
        global=WorkerFactory.CreateWorker(WorkerFactory.Type.CSharpBurst,a);
        try{local=WorkerFactory.CreateWorker(WorkerFactory.Type.CSharpBurst,b);}catch{global.Dispose();throw;}
    }
    bool IsScheduled(IWorker worker)=>worker==global?globalScheduled:localScheduled;
    void SetScheduled(IWorker worker,bool value){if(worker==global)globalScheduled=value;else localScheduled=value;}
    IEnumerator Forward(IWorker worker,float[] data,int w,int h,Action<float[]> complete,Func<bool> current)
    {
        using(var input=new Tensor(1,h,w,5,data))
        {
            try
            {
                var watch=Stopwatch.StartNew();var schedule=worker.StartManualSchedule(input);bool more=true,cancelled=false;
                while(more)
                {
                    if(disposed)yield break;
                    cancelled|=!current(); // Drain scheduled jobs before input/worker reuse.
                    var slice=Stopwatch.StartNew();do{more=schedule.MoveNext();SetScheduled(worker,true);}while(more&&slice.Elapsed.TotalMilliseconds<1.5);
                    Unity.Jobs.JobHandle.ScheduleBatchedJobs();MaximumSliceMilliseconds=Math.Max(MaximumSliceMilliseconds,slice.Elapsed.TotalMilliseconds);
                    if(watch.Elapsed.TotalSeconds>5)throw new TimeoutException("leaf schedule timed out");if(more)yield return null;
                }
                if(disposed)yield break;
                var output=worker.PeekOutput();
                while(!output.PrepareCacheForAccess(blocking:false))
                {if(disposed)yield break;cancelled|=!current();if(watch.Elapsed.TotalSeconds>5)throw new TimeoutException("leaf readback timed out");yield return null;}
                SetScheduled(worker,false);
                if(disposed||cancelled||!current())yield break;
                var values=output.ToReadOnlyArray();if(values.Length!=w*h*5)throw new InvalidOperationException("leaf output is not five-channel full resolution");
                // Output belongs to this worker and stays valid until the next call on it;
                // caller finishes its background decoder before reusing the same worker.
                complete(values);LastPasses++;
            }
            finally
            {
                if(!disposed&&IsScheduled(worker)){SetScheduled(worker,false);worker.FlushSchedule(blocking:true);}
            }
        }
    }
    // Caller retains RGBA ownership until this enumerator is disposed/completed.
    public IEnumerator DetectAsync(byte[] rgba,int width,int height,Action<DoorLeafCandidateMath.Candidate> complete,Func<bool> current)
    {
        if(disposed||IsRunning)throw new InvalidOperationException("leaf detector busy/disposed");
        if(current==null||complete==null)throw new ArgumentNullException();
        IsRunning=true;MaximumSliceMilliseconds=0;LastPasses=0;var watch=Stopwatch.StartNew();
        try
        {
            if(!current())yield break;
            var preprocess=Task.Run(()=>DoorLeafInput.Global(rgba,width,height,globalInput));
            while(!preprocess.IsCompleted)yield return null;
            if(preprocess.IsFaulted)throw preprocess.Exception;if(disposed||!current())yield break;var map=preprocess.Result;
            float[] logits=null;yield return Forward(global,globalInput,384,216,x=>logits=x,current);
            if(logits==null||disposed||!current())yield break;
            var decode=Task.Run(()=>DoorLeafCandidateMath.Decode(logits,384,216,globalMemory,map));while(!decode.IsCompleted)yield return null;
            if(decode.IsFaulted)throw decode.Exception;if(disposed||!current())yield break;
            var crop=DoorLeafCandidateMath.LocalCrop(decode.Result,map);DoorLeafCandidateMath.Candidate best=null;
            for(int attempt=0;attempt<2;attempt++)
            {
                var activeCrop=DoorLeafCandidateMath.Expand(crop,attempt==0?1:1.35f);
                var prepare=Task.Run(()=>DoorLeafInput.Local(rgba,width,height,activeCrop,localInput));while(!prepare.IsCompleted)yield return null;
                if(prepare.IsFaulted)throw prepare.Exception;if(disposed||!current())yield break;
                logits=null;yield return Forward(local,localInput,320,320,x=>logits=x,current);
                if(logits==null||disposed||!current())yield break;
                decode=Task.Run(()=>DoorLeafCandidateMath.Decode(logits,320,320,localMemory));while(!decode.IsCompleted)yield return null;
                if(decode.IsFaulted)throw decode.Exception;if(disposed||!current())yield break;
                var candidate=DoorLeafCandidateMath.ToCandidate(decode.Result,activeCrop,width,height);
                if(candidate.geometryAvailable){best=candidate;break;}
                if(best==null||candidate.rank>best.rank)best=candidate;
            }
            if(!disposed&&current())complete(best);
        }
        finally{LastMilliseconds=watch.Elapsed.TotalMilliseconds;IsRunning=false;}
    }
    static void DisposeWorker(IWorker worker,ref bool scheduled)
    {
        try{if(scheduled){scheduled=false;worker.FlushSchedule(blocking:true);}}finally{worker.Dispose();}
    }
    public void Dispose()
    {
        if(disposed)return;disposed=true;
        try{DisposeWorker(global,ref globalScheduled);}finally{DisposeWorker(local,ref localScheduled);}
    }
}
