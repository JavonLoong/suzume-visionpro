using System;
using UnityEngine;

// Confirming the observed leaf defines a fixed reference rectangle. It is not a
// claim that a physical frame exists or that the servo is at a closed/zero position.
public static class DoorLeafReference
{
    // 3有轴.stl rectangular face (mm -> metres), excluding the round hinge and handle.
    // Source SHA256 a6770395ac88827b4f724372770eade109484df0029a22b93113ecb21b4c87bf.
    public const float Width=.045302672718618325f,Height=.10932416304147047f;
    public const string Name="3倍门板",Role="door_leaf_reference";
    public const float MinimumConfidence=.35f;
    // Explicit boundary between the moving-leaf image contract and the pose solver's
    // BL/BR/TL/TR convention. Only an explicit placement request may call this path.
    public static bool TryMap(DoorLeafCandidateMath.Candidate candidate,int imageWidth,int imageHeight,Vector2[] destination,float[] scores)
    {
        if(candidate==null||!candidate.available||!candidate.geometryAvailable||candidate.role!="moving_leaf"||candidate.cornerOrder!="TL_TR_BR_BL"||
            destination==null||destination.Length!=4||scores==null||scores.Length!=4||candidate.confidence==null||candidate.confidence.Length!=4||
            !DoorLeafCandidateMath.ValidQuad(candidate.corners,imageWidth,imageHeight))return false;
        for(int i=0;i<4;i++)if(float.IsNaN(candidate.confidence[i])||float.IsInfinity(candidate.confidence[i])||candidate.confidence[i]<MinimumConfidence)return false;
        // Read into locals before writing, so a caller cannot corrupt an aliased source.
        var tl=candidate.corners[0];var tr=candidate.corners[1];var br=candidate.corners[2];var bl=candidate.corners[3];
        float a=candidate.confidence[0],b=candidate.confidence[1],c=candidate.confidence[2],d=candidate.confidence[3];
        destination[0]=bl;destination[1]=br;destination[2]=tl;destination[3]=tr;scores[0]=d;scores[1]=c;scores[2]=a;scores[3]=b;
        return true;
    }
}
