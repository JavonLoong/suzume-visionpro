using UnityEngine;

// World coordinates: hinges stay rigid even if the portal uses unequal X/Y scales.
public static class PhysicalDoorLeafGeometry
{
    public static readonly int[] Triangles={0,2,1,1,2,3,4,5,6,5,7,6,0,1,4,1,5,4,2,6,3,3,6,7,0,4,2,2,4,6,1,3,5,3,7,5};
    public static Vector3[] Vertices(Vector3[] opening,float angle,bool left,bool toward,float thickness,float margin,float hingeOffset=0,float depthOffset=0)
    {
        var result=new Vector3[8];
        return Fill(opening,angle,left,toward,thickness,margin,hingeOffset,depthOffset,result)?result:null;
    }
    public static bool Fill(Vector3[] opening,float angle,bool left,bool toward,float thickness,float margin,float hingeOffset,float depthOffset,Vector3[] result)
    {
        if(!DoorQuadPlacement.HasFourFiniteCorners(opening)||result==null||result.Length<8)return false;
        int bottom=left?0:1,top=left?2:3;
        Vector3 axis=(opening[top]-opening[bottom]).normalized;
        Vector3 across=((opening[0]-opening[1])+(opening[2]-opening[3])).normalized;
        Vector3 normal=Vector3.Cross(across,axis).normalized;
        if(normal.sqrMagnitude<.5f)return false;
        Quaternion rotation=Quaternion.AngleAxis(angle*(left?1:-1)*(toward?1:-1),axis);
        Vector3 pivot=opening[bottom]+across*(left?hingeOffset:-hingeOffset)+normal*depthOffset;
        for(int i=0;i<4;i++)
        {
            Vector3 p=opening[i]+normal*depthOffset+across*((i==0||i==2)?margin:-margin)+axis*(i<2?-margin:margin);
            result[i]=pivot+rotation*(p-pivot+normal*thickness*.5f);
            result[i+4]=pivot+rotation*(p-pivot-normal*thickness*.5f);
        }
        return true;
    }
}
