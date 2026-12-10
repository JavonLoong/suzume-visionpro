using System;
using UnityEngine;
public static class DoorBoundaryTopRound49Math
{
    static bool Valid(DoorBoundaryMath.Edge e,float radius)=>e.valid&&e.confidence>=.35&&e.support>=.85&&e.rms<=1.2&&Math.Max(Math.Abs(e.offsets[0]),Math.Abs(e.offsets[1]))<.9*radius;
    public static float[] Choose(float[] original,float[] top,Vector2[] quad,bool accepted,out bool applied)
    {
        applied=false;if(accepted)return original;
        if(original==null||original.Length!=4*64*96*2||top==null||top.Length!=64*96)throw new ArgumentException("top correction tensor shape");
        var g=DoorBoundaryMath.MakeGeometry(quad,0);var old=DoorBoundaryMath.Fit(original,0,g);if(!Valid(old,g.radius))return original;
        var patch=new float[64*96*2];for(int i=0;i<top.Length;i++){patch[i*2]=top[i];patch[i*2+1]=original[i*2+1];}
        var candidate=DoorBoundaryMath.Fit(patch,0,g);
        if(!Valid(candidate,g.radius)||candidate.rms>old.rms||candidate.support<old.support)return original;
        var chosen=(float[])original.Clone();for(int i=0;i<top.Length;i++)chosen[i*2]=top[i];applied=true;return chosen;
    }
}
