using UnityEngine;

// No Update or camera parent: a placed window cannot chase head motion.
public sealed class PortalPanelPlacement : MonoBehaviour
{
    public bool IsDragging {get;private set;}
    Vector3 grabLocal;
    float distance;
    Transform viewer;
    // Readable pitch/yaw at placement time, with a stable up direction even near the poles.
    public static Quaternion Facing(Vector3 position,Transform head)
    {
        var direction=(position-head.position).normalized;
        if(direction.sqrMagnitude<.01f)direction=head.forward;
        var up=Mathf.Abs(Vector3.Dot(direction,Vector3.up))>.97f?head.up:Vector3.up;
        return Quaternion.LookRotation(direction,up);
    }
    public void Recenter(Transform head)
    {
        CancelDrag();
        viewer=head;
        var position=head.position+head.forward*1.25f;
        transform.SetPositionAndRotation(position,Facing(position,head));
    }
    public bool BeginDrag(Ray ray,Vector3 hit)
    {
        if(viewer==null)return false;
        distance=Vector3.Distance(transform.position,viewer.position);
        if(distance<.3f||distance>4f)return false;
        // Preserve which point on the title was grabbed, before changing its facing direction.
        grabLocal=transform.InverseTransformPoint(hit);IsDragging=true;return true;
    }
    public void Drag(Ray ray,float stickY,float dt)
    {
        if(!IsDragging)return;
        if(Mathf.Abs(stickY)>.2f)distance=Mathf.Clamp(distance+stickY*Mathf.Min(dt,.05f)*.55f,.65f,2.5f);
        // The title follows a sphere around the wearer; the flat reading surface is tangent to it.
        // Only a held drag updates this pose. Releasing pins BOTH position and rotation in the room.
        var eye=viewer.position;
        float grabRadius=Mathf.Sqrt(grabLocal.x*grabLocal.x+grabLocal.y*grabLocal.y+(distance+grabLocal.z)*(distance+grabLocal.z));
        if(!SphereHit(ray,eye,grabRadius,out var hit))return;
        var position=transform.position;var rotation=transform.rotation;
        for(int i=0;i<10;i++)
        {
            position=eye+(hit-rotation*grabLocal-eye).normalized*distance;
            rotation=Facing(position,viewer);
        }
        transform.SetPositionAndRotation(position,rotation);
    }
    public static bool SphereHit(Ray ray,Vector3 center,float radius,out Vector3 hit)
    {
        var offset=ray.origin-center;float b=Vector3.Dot(offset,ray.direction),c=offset.sqrMagnitude-radius*radius;
        float d=b*b-c;hit=Vector3.zero;if(d<0)return false;
        float near=-b-Mathf.Sqrt(d),far=-b+Mathf.Sqrt(d),t=near>=0?near:far;
        if(t<0||t>5)return false;hit=ray.GetPoint(t);return true;
    }
    public void CancelDrag(){IsDragging=false;}
}
