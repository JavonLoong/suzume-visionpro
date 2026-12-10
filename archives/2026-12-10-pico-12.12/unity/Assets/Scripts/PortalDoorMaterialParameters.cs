using UnityEngine;

public sealed class PortalDoorMaterialParameters : MonoBehaviour
{
    bool initialized,night,clip,stencil;
    PortalConfig.FrameMode frameMode;
    Vector4 plane;
    public int UpdateCount {get;private set;}
    public void Invalidate(){initialized=false;}
    void OnTransformChildrenChanged(){Invalidate();}
    public bool ShouldApply(PortalConfig.FrameMode mode,bool nightHalf,Vector4 clipPlane,bool useClip,bool useStencil)
    {
        if(initialized&&frameMode==mode&&night==nightHalf&&plane==clipPlane&&clip==useClip&&stencil==useStencil)return false;
        initialized=true;frameMode=mode;night=nightHalf;plane=clipPlane;clip=useClip;stencil=useStencil;UpdateCount++;
        return true;
    }
}
