using System;
using System.IO;
using UnityEngine;
public static class AnchoredDoorCornerOrderCheck
{
    [Serializable] public class Sample{public float[] flatPoints,hinge_top,hinge_bottom;public double pixel_bound;public bool anchor_current,available;public string reason;public int[] indices;}
    [Serializable] public class Fixture{public Sample[] cases;}
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_LEAF_CHECK_OUTPUT");
        var fixture=JsonUtility.FromJson<Fixture>(File.ReadAllText(Path.Combine(root,"Unity对应输入.json")));
        if(fixture.cases.Length!=2000)throw new Exception("Expected 2000 cases");
        int accepted=0;var points=new Vector2[4];var output=new Vector2[4];
        foreach(var c in fixture.cases)
        {
            for(int i=0;i<4;i++)points[i]=new Vector2(c.flatPoints[2*i],c.flatPoints[2*i+1]);
            var r=AnchoredDoorCornerOrder.Resolve(points,new Vector2(c.hinge_top[0],c.hinge_top[1]),new Vector2(c.hinge_bottom[0],c.hinge_bottom[1]),c.pixel_bound,c.anchor_current,output);
            if(r.Available!=c.available||r.Reason!=c.reason)throw new Exception("Python/Unity decision mismatch");
            if(r.Available)
            {
                accepted++;
                for(int i=0;i<4;i++)if((r.FirstIndex+i*r.Step+8)%4!=c.indices[i]||output[i]!=points[c.indices[i]])throw new Exception("Corner order mismatch");
                // In-place use must preserve exactly the same points.
                var same=(Vector2[])points.Clone();AnchoredDoorCornerOrder.Resolve(same,new Vector2(c.hinge_top[0],c.hinge_top[1]),new Vector2(c.hinge_bottom[0],c.hinge_bottom[1]),c.pixel_bound,true,same);
                for(int i=0;i<4;i++)if(same[i]!=output[i])throw new Exception("In-place corner order mismatch");
            }
        }
        if(AnchoredDoorCornerOrder.Resolve(points,Vector2.zero,Vector2.one,1,false,output).Available)throw new Exception("Stale anchor accepted");
        if(AnchoredDoorCornerOrder.Resolve(points,Vector2.zero,Vector2.one,double.NaN,true,output).Available)throw new Exception("NaN bound accepted");
        string summary="PASS: 2000 Python/Unity correspondence cases; accepted="+accepted+"; identical indices and coordinates; stale/invalid rejection and in-place use checked. Candidate not activated; no physical accuracy claim.";
        File.WriteAllText(Path.Combine(root,"Unity固定门轴对应核对.txt"),summary);Debug.Log(summary);
    }
}
