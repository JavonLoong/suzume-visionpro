using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

// One frame owner, background CPU work, cancellation drained before frame reuse.
// Only explicit placement requests call this; the render loop does not.
public sealed class DoorPanelRefinement : IDisposable
{
    readonly DoorPanelRefiner engine;
    readonly IDoorBoundaryRefinement boundary;
    CancellationTokenSource cancellation;
    bool disposed;
    public bool IsRunning{get;private set;}
    public string LastFailure{get;private set;}
    public static DoorPanelRefinement Create()
    {
        var asset=Resources.Load<TextAsset>("DoorPanel/panel_reference");if(asset==null)throw new InvalidOperationException("door panel reference bank missing");
        IDoorBoundaryRefinement boundary=null;
        try{boundary=DoorBoundaryRefinement.Create();}catch(Exception e){Debug.LogWarning("[DoorBoundary] original refinement retained: "+e.Message);}
        return new DoorPanelRefinement(asset.bytes,boundary);
    }
    public DoorPanelRefinement(byte[] bank,IDoorBoundaryRefinement boundary=null){engine=new DoorPanelRefiner(bank);this.boundary=boundary;}
    public IEnumerator RefineAsync(byte[] rgba,int width,int height,Vector2[] corners,Action<DoorPanelRefiner.Result> complete,Func<bool> current)
    {
        if(disposed||IsRunning)throw new InvalidOperationException("panel worker busy/disposed");if(current==null||complete==null)throw new ArgumentNullException();
        IsRunning=true;LastFailure=null;var cancel=new CancellationTokenSource();cancellation=cancel;
        try
        {
            if(!current())yield break;
            var seed=(Vector2[])corners.Clone();var work=Task.Run(()=>engine.Refine(rgba,width,height,seed,()=>!cancel.IsCancellationRequested));
            while(!work.IsCompleted){if(disposed||!current())cancel.Cancel();yield return null;}
            if(disposed||cancel.IsCancellationRequested||!current())yield break;
            if(work.IsFaulted){LastFailure=work.Exception?.GetBaseException().Message??"panel refinement failed";Debug.LogWarning("[DoorPanel] base corners retained: "+LastFailure);complete(null);yield break;}
            if(work.IsCanceled)yield break;
            var result=work.Result;
            if(!result.accepted&&boundary!=null)
            {
                result.boundaryAttempted=true;DoorBoundaryRefinement.Result refined=null;
                bool BoundaryCurrent(){if(disposed||!current())cancel.Cancel();return !cancel.IsCancellationRequested;}
                var routine=boundary.RefineAsync(rgba,width,height,result.corners,r=>refined=r,BoundaryCurrent);
                try
                {
                    bool more=true;
                    while(more)
                    {
                        BoundaryCurrent();
                        try{more=routine.MoveNext();}
                        catch(Exception e){LastFailure=e.GetBaseException().Message;result.boundaryReason="boundary_failed_original_retained";Debug.LogWarning("[DoorBoundary] original corners retained: "+LastFailure);break;}
                        if(more)yield return routine.Current;
                    }
                }
                finally{(routine as IDisposable)?.Dispose();}
                if(disposed||cancel.IsCancellationRequested||!current())yield break;
                if(refined!=null)
                {
                    result.boundaryReason=refined.reason;result.boundaryMilliseconds=refined.milliseconds;result.boundaryMaximumSliceMilliseconds=refined.maximumSliceMilliseconds;
                    if(refined.applied&&DoorLeafCandidateMath.ValidQuad(refined.corners,width,height))
                    {result.corners=(Vector2[])refined.corners.Clone();result.boundaryApplied=true;}
                }
            }
            if(!disposed&&!cancel.IsCancellationRequested&&current())complete(result);
        }
        finally{cancel.Cancel();cancel.Dispose();if(cancellation==cancel)cancellation=null;IsRunning=false;}
    }
    public void Dispose(){if(disposed)return;disposed=true;cancellation?.Cancel();boundary?.Dispose();}
}
