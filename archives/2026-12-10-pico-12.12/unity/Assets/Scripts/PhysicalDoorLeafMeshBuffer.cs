using System;
using UnityEngine;

// Rendering-only storage. Reuses arrays and topology; never changes the opening/anchor.
// One instance belongs to one mesh. No angle estimation or motor control lives here.
public sealed class PhysicalDoorLeafMeshBuffer
{
    readonly Vector3[] first=new Vector3[8],second=new Vector3[8],combined=new Vector3[16],previous=new Vector3[16];
    int uploadedCount;
    public int VertexCount {get;private set;}
    public int UploadCount {get;private set;}
    public int TopologyCount {get;private set;}
    public static readonly int[] DoubleTriangles=MakeDoubleTriangles();
    static int[] MakeDoubleTriangles()
    {
        var t=PhysicalDoorLeafGeometry.Triangles;var result=new int[t.Length*2];
        for(int i=0;i<t.Length;i++){result[i]=t[i];result[i+t.Length]=t[i]+8;}return result;
    }
    public bool Update(Mesh mesh,Vector3[] opening,float angle,bool left,bool toward,float thickness,float margin,float hinge,float depth,bool includeVisual,float visualAngle)
    {
        VertexCount=0;
        if(!PhysicalDoorLeafGeometry.Fill(opening,angle,left,toward,thickness,margin,hinge,depth,first))return false;
        var vertices=first;
        if(includeVisual)
        {
            if(!PhysicalDoorLeafGeometry.Fill(opening,visualAngle,left,toward,thickness,margin,hinge,depth,second))return false;
            Array.Copy(first,combined,8);Array.Copy(second,0,combined,8,8);vertices=combined;
        }
        VertexCount=vertices.Length;bool topology=uploadedCount!=VertexCount,changed=topology;
        if(!changed)for(int i=0;i<VertexCount;i++)if((vertices[i]-previous[i]).sqrMagnitude>1e-12f){changed=true;break;}
        if(!changed)return true;
        // Clear only when switching 8/16 vertices. Otherwise preserve the index buffer.
        if(topology){mesh.Clear();TopologyCount++;}
        mesh.vertices=vertices;
        if(topology)mesh.triangles=includeVisual?DoubleTriangles:PhysicalDoorLeafGeometry.Triangles;
        mesh.RecalculateBounds();Array.Copy(vertices,previous,VertexCount);uploadedCount=VertexCount;UploadCount++;return true;
    }
}
