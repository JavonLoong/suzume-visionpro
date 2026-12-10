using UnityEngine;

public static class DoorFrameAdjustment
{
    public static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
    public static bool TryCreate(Ray gaze,float width,float height,out Vector3[] corners)
    {
        corners=null;
        if(!Finite(width)||!Finite(height)||width<.008f||width>3||height<.015f||height>3.5f)return false;
        if(!Finite(gaze.origin.x)||!Finite(gaze.origin.y)||!Finite(gaze.origin.z)||
            !Finite(gaze.direction.x)||!Finite(gaze.direction.y)||!Finite(gaze.direction.z))return false;
        var forward=Vector3.ProjectOnPlane(gaze.direction,Vector3.up);
        if(forward.sqrMagnitude<.01f)return false;
        var bottom=gaze.origin+gaze.direction.normalized*.65f-Vector3.up*(height*.5f);
        var result=DoorQuadPlacement.Rectangle(bottom,Quaternion.LookRotation(-forward.normalized,Vector3.up),width,height);
        if(!DoorQuadPlacement.TryFit(result,out _))return false;
        corners=result;return true;
    }
    public static bool TryTransform(Vector3[] corners,float yawDegrees,float widthDelta,float heightDelta,out Vector3[] result)
    {
        result=null;
        if(!Finite(yawDegrees)||!Finite(widthDelta)||!Finite(heightDelta)||Mathf.Abs(yawDegrees)>15||
            Mathf.Abs(widthDelta)>.02f||Mathf.Abs(heightDelta)>.02f||!DoorQuadPlacement.TryFit(corners,out var fit))return false;
        float width=fit.width+widthDelta,height=fit.height+heightDelta;
        if(width<.008f||width>3||height<.015f||height>3.5f)return false;
        var local=DoorQuadPlacement.ToLocal(corners,fit.center,fit.rotation);
        for(int index=0;index<local.Length;index++)
        {local[index].x*=width/fit.width;local[index].y*=height/fit.height;}
        var rotation=Quaternion.AngleAxis(yawDegrees,Vector3.up)*fit.rotation;
        var next=DoorQuadPlacement.ToWorld(local,fit.center,rotation);
        if(!DoorQuadPlacement.TryFit(next,out _))return false;
        result=next;return true;
    }
}
