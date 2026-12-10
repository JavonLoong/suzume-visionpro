using System;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Barracuda;
using Stopwatch=System.Diagnostics.Stopwatch;

public interface IDoorBoundaryRefinement : IDisposable
{
    bool IsRunning {get;}
    IEnumerator RefineAsync(byte[] rgba,int width,int height,Vector2[] corners,Action<DoorBoundaryRefinement.Result> complete,Func<bool> current);
}

// Only the one-shot placement path uses this stage, after an uncertain texture fit.
// Existing detection availability, physical angle, world reference and servo remain separate.
public sealed class DoorBoundaryRefinement : IDoorBoundaryRefinement
{
    [Serializable] public class Result
    {
        public Vector2[] corners;public bool applied;public string reason;
        public double milliseconds,maximumSliceMilliseconds,prepareMilliseconds,decodeMilliseconds;
    }
    readonly IWorker worker;
    bool disposed,workerDisposed,scheduled;
    public bool IsRunning {get;private set;}
    public string Stage {get;private set;}="idle";
    public static DoorBoundaryRefinement Create()
    {
        var asset=Resources.Load<NNModel>("DoorBoundary/edge");
        if(asset==null)throw new InvalidOperationException("boundary model unavailable");
        return new DoorBoundaryRefinement(ModelLoader.Load(asset));
    }
    public DoorBoundaryRefinement(Model model){worker=WorkerFactory.CreateWorker(WorkerFactory.Type.CSharpBurst,model);}
    void Release()
    {
        if(workerDisposed)return;
        try{if(scheduled)worker.FlushSchedule(blocking:true);}finally{worker.Dispose();workerDisposed=true;scheduled=false;}
    }
    public void Dispose(){if(disposed)return;disposed=true;if(!IsRunning)Release();}
    // Caller must retain the frame until completion/cancellation has drained this enumerator.
    public IEnumerator RefineAsync(byte[] rgba,int width,int height,Vector2[] corners,Action<Result> complete,Func<bool> current)
    {
        if(disposed||IsRunning)throw new InvalidOperationException("boundary worker busy/disposed");
        if(current==null||complete==null)throw new ArgumentNullException();
        IsRunning=true;bool cancelled=false;var total=Stopwatch.StartNew();var result=new Result();Tensor tensor=null;
        bool Current(){cancelled|=disposed||!current();return !cancelled;}
        void Slice(Stopwatch watch){result.maximumSliceMilliseconds=Math.Max(result.maximumSliceMilliseconds,watch.Elapsed.TotalMilliseconds);}
        try
        {
            if(!Current())yield break;
            Stage="preparing";var seed=(Vector2[])corners.Clone();var input=new float[4*64*96*6];
            var prepare=Task.Run(()=>{var watch=Stopwatch.StartNew();DoorBoundaryMath.Prepare(rgba,width,height,seed,input);return watch.Elapsed.TotalMilliseconds;});
            while(!prepare.IsCompleted){Current();yield return null;}
            if(prepare.IsFaulted)throw prepare.Exception;if(!Current())yield break;result.prepareMilliseconds=prepare.Result;
            var setup=Stopwatch.StartNew();
            tensor=new Tensor(4,64,96,6,input);
            {
                Stage="scheduling";var schedule=worker.StartManualSchedule(tensor);Slice(setup);bool more=true;var inference=Stopwatch.StartNew();
                while(more)
                {
                    Current();var slice=Stopwatch.StartNew();
                    do{scheduled=true;more=schedule.MoveNext();}while(more&&slice.Elapsed.TotalMilliseconds<1.5);
                    Unity.Jobs.JobHandle.ScheduleBatchedJobs();Slice(slice);
                    if(inference.Elapsed.TotalSeconds>5)throw new TimeoutException("boundary schedule timeout");
                    if(more)yield return null;
                }
                Stage="readback";var peek=Stopwatch.StartNew();var output=worker.PeekOutput();Slice(peek);bool ready=false;
                while(!ready)
                {
                    Current();var poll=Stopwatch.StartNew();ready=output.PrepareCacheForAccess(blocking:false);Slice(poll);
                    if(inference.Elapsed.TotalSeconds>5)throw new TimeoutException("boundary output timeout");
                    if(!ready)yield return null;
                }
                scheduled=false;if(!Current())yield break;
                var read=Stopwatch.StartNew();var logits=output.ToReadOnlyArray();Slice(read);
                if(output.shape.batch!=4||output.shape.height!=64||output.shape.width!=96||output.shape.channels!=2)throw new InvalidOperationException("boundary output shape");
                // Worker stays owned until the background decoder finishes with its output.
                Stage="decoding";var decode=Task.Run(()=>{var watch=Stopwatch.StartNew();var q=DoorBoundaryMath.Decode(logits,seed,false,width,height,out _);return (corners:q,ms:watch.Elapsed.TotalMilliseconds);});
                while(!decode.IsCompleted){Current();yield return null;}
                if(decode.IsFaulted)throw decode.Exception;if(!Current())yield break;
                result.corners=decode.Result.corners;result.decodeMilliseconds=decode.Result.ms;
                float shift=0;for(int k=0;k<4;k++)shift=Math.Max(shift,Vector2.Distance(result.corners[k],seed[k]));
                result.applied=shift>.0001f&&DoorLeafCandidateMath.ValidQuad(result.corners,width,height);
                if(!result.applied)result.corners=seed;
                result.reason=result.applied?"boundary_half_correction_unverified":"boundary_uncertain_original_retained";
                result.milliseconds=total.Elapsed.TotalMilliseconds;
                Stage="publishing";if(Current())complete(result);
            }
        }
        finally
        {
            // Fault/forced disposal must finish pending jobs before releasing their tensor.
            // Normal cancellation drains above using nonblocking polling.
            try{if(scheduled){worker.FlushSchedule(blocking:true);scheduled=false;}}
            finally{tensor?.Dispose();IsRunning=false;Stage="idle";if(disposed)Release();}
        }
    }
}
