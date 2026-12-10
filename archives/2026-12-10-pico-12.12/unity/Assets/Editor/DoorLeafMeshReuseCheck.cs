using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;

// Same production geometry/material states, before/after CPU-side preparation.
// Does not measure headset rendering or activate any motor connection.
public static class DoorLeafMeshReuseCheck
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static Mesh legacyBoundsMesh;
    [Serializable] sealed class Report
    {
        public int geometryCases,cornerCopyCases,stableUploadCount,movingUploadCount,movingTopologyChanges;
        public float maximumVertexDifference;
        public long oldDoubleGeometryBytesPerCall,newDoubleGeometryBytesPerCall,oldComponentBytesPerCall,newComponentBytesPerCall;
        public double oldMovingMedianMs,newMovingMedianMs;
        public bool allocationMeasurementSupported;
        public bool passed,headsetTested=false,renderFpsMeasured=false,motorCommandsSent=false;
        public string scope="Unity desktop batchmode -nographics; CPU mesh preparation and managed allocations only";
        public List<string> checks=new List<string>();
    }
    static void Check(bool valid,string name,Report r){if(!valid)throw new Exception(name);r.checks.Add(name);}
    static Vector3[] Legacy(Vector3[] opening,float angle,bool left,bool toward,float thickness,float margin,float hinge,float depth,bool dual,float visual)
    {
        var first=PhysicalDoorLeafGeometry.Vertices(opening,angle,left,toward,thickness,margin,hinge,depth);
        if(first==null||!dual)return first;
        var second=PhysicalDoorLeafGeometry.Vertices(opening,visual,left,toward,thickness,margin,hinge,depth);
        var combined=new Vector3[16];Array.Copy(first,combined,8);Array.Copy(second,0,combined,8,8);return combined;
    }
    static void Compare(Mesh mesh,Vector3[] expected,Report r)
    {
        var actual=mesh.vertices;if(actual.Length!=expected.Length)throw new Exception("vertex count differs");
        for(int i=0;i<actual.Length;i++){float distance=Vector3.Distance(actual[i],expected[i]);r.maximumVertexDifference=Mathf.Max(r.maximumVertexDifference,distance);if(distance!=0)throw new Exception("vertex differs "+distance);}
        var indices=mesh.triangles;var wanted=expected.Length==8?PhysicalDoorLeafGeometry.Triangles:PhysicalDoorLeafMeshBuffer.DoubleTriangles;
        if(indices.Length!=wanted.Length)throw new Exception("triangle count differs");
        for(int i=0;i<indices.Length;i++)if(indices[i]!=wanted[i])throw new Exception("topology differs");
        // Float center/extents can round an endpoint by one ULP. Compare to the
        // old Mesh.RecalculateBounds path rather than demand infinite precision.
        legacyBoundsMesh.Clear();legacyBoundsMesh.vertices=expected;legacyBoundsMesh.triangles=wanted;legacyBoundsMesh.RecalculateBounds();
        if(!mesh.bounds.Equals(legacyBoundsMesh.bounds))throw new Exception("bounds differ from legacy geometry");
    }
    static Vector3[] ExpectedCorners(PortalManager p)
    {
        if(DoorQuadPlacement.HasFourFiniteCorners(p.adjustedOpening)){var result=new Vector3[4];for(int i=0;i<4;i++)result[i]=p.transform.TransformPoint(p.adjustedOpening[i]);return result;}
        float width=p.portalWidth>0?p.portalWidth:PortalConfig.BaseDoorWidth*p.portalHeight/PortalConfig.BaseDoorHeight;
        var side=p.transform.rotation*Vector3.right*width*.5f;var rise=p.transform.rotation*Vector3.up*p.portalHeight;var b=p.portalPosition;
        return new[]{b+side,b-side,b+side+rise,b-side+rise};
    }
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_MESH_REUSE_OUTPUT");if(string.IsNullOrEmpty(root))throw new Exception("Output required");Directory.CreateDirectory(root);
        var report=new Report();var mesh=new Mesh{name="Mesh reuse check"};legacyBoundsMesh=new Mesh();mesh.MarkDynamic();var buffer=new PhysicalDoorLeafMeshBuffer();
        var go=new GameObject("Inactive mesh test portal");go.SetActive(false);var portal=go.AddComponent<PortalManager>();portal.enabled=false;
        var oldGo=new GameObject("Inactive legacy leaf");oldGo.SetActive(false);var old=oldGo.AddComponent<PhysicalDoorOcclusionBaseline14>();
        var newGo=new GameObject("Inactive buffered leaf");newGo.SetActive(false);var current=newGo.AddComponent<PhysicalDoorOcclusion>();
        try
        {
            var opening=DoorQuadPlacement.Rectangle(new Vector3(.2f,.8f,-.4f),Quaternion.Euler(8,27,4),.04530267f,.10932416f);
            foreach(bool left in new[]{false,true})foreach(bool toward in new[]{false,true})foreach(bool dual in new[]{false,true})foreach(float thickness in new[]{0f,.0032f})foreach(float angle in new[]{0f,1f,30f,59f,90f,100f,120f,180f,270f,359f,720f,1000f})
            {
                float visual=Mathf.Clamp(angle-1.25f,0,120);var expected=Legacy(opening,angle,left,toward,thickness,.0005f,.001f,-.002f,dual,visual);
                Check(buffer.Update(mesh,opening,angle,left,toward,thickness,.0005f,.001f,-.002f,dual,visual),"valid geometry "+report.geometryCases,report);Compare(mesh,expected,report);report.geometryCases++;
            }
            int uploaded=buffer.UploadCount;for(int i=0;i<100;i++)buffer.Update(mesh,opening,1000,true,true,.0032f,.0005f,.001f,-.002f,true,120);
            report.stableUploadCount=buffer.UploadCount-uploaded;Check(report.stableUploadCount==0,"unchanged geometry not uploaded",report);
            int topology=buffer.TopologyCount;uploaded=buffer.UploadCount;
            for(int i=0;i<100;i++)buffer.Update(mesh,opening,i,true,true,.0032f,.0005f,.001f,-.002f,true,i+1);
            report.movingTopologyChanges=buffer.TopologyCount-topology;report.movingUploadCount=buffer.UploadCount-uploaded;
            Check(report.movingTopologyChanges==0&&report.movingUploadCount==100,"moving vertices reuse index buffer",report);
            Check(!buffer.Update(mesh,new Vector3[4],0,true,true,0,0,0,0,false,0),"invalid opening rejected",report);
            Check(buffer.Update(mesh,opening,99,true,true,.0032f,.0005f,.001f,-.002f,true,100),"valid opening recovers after invalid input",report);
            Compare(mesh,Legacy(opening,99,true,true,.0032f,.0005f,.001f,-.002f,true,100),report);
            buffer.Update(mesh,opening,20,false,false,0,0,0,0,false,0);Compare(mesh,Legacy(opening,20,false,false,0,0,0,0,false,0),report);
            Check(mesh.vertexCount==8,"dual mask returns to single topology",report);
            var snapshot=new Vector3[4];
            foreach(bool adjusted in new[]{false,true})foreach(float scale in new[]{.3f,1f,2.7f})foreach(float width in new[]{0f,.0453f})
            {
                portal.portalWidth=width;portal.portalHeight=.1093f;portal.portalPosition=new Vector3(.1f,.7f,-.2f);portal.transform.SetPositionAndRotation(new Vector3(.3f,-.1f,.4f),Quaternion.Euler(12,63,-7));portal.transform.localScale=new Vector3(scale,scale*.8f,1);
                portal.adjustedOpening=adjusted?(Vector3[])opening.Clone():null;var expected=ExpectedCorners(portal);portal.CopyWorldCorners(snapshot);
                for(int i=0;i<4;i++)Check(snapshot[i]==expected[i],"world corner exact "+report.cornerCopyCases+" "+i,report);
                var again=portal.GetWorldCorners();for(int i=0;i<4;i++)Check(again[i]==snapshot[i],"owned copy compatibility",report);
                snapshot[0]+=Vector3.one;var fresh=portal.GetWorldCorners();Check(fresh[0]==expected[0],"snapshot edits do not move anchor",report);report.cornerCopyCases++;
            }
            for(int i=0;i<20;i++){Legacy(opening,i,true,true,.0032f,.0005f,0,0,true,i+1);buffer.Update(mesh,opening,i,true,true,.0032f,.0005f,0,0,true,i+1);}
            const int n=1000;long before=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<n;i++)Legacy(opening,i%120,true,true,.0032f,.0005f,0,0,true,(i%120)+1);report.oldDoubleGeometryBytesPerCall=(GC.GetAllocatedBytesForCurrentThread()-before)/n;
            before=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<n;i++)buffer.Update(mesh,opening,i%120,true,true,.0032f,.0005f,0,0,true,(i%120)+1);report.newDoubleGeometryBytesPerCall=(GC.GetAllocatedBytesForCurrentThread()-before)/n;
            report.allocationMeasurementSupported=report.oldDoubleGeometryBytesPerCall>0;
            if(report.allocationMeasurementSupported)Check(report.newDoubleGeometryBytesPerCall==0,"moving mesh update zero managed allocation after warmup",report);
            else {report.oldDoubleGeometryBytesPerCall=report.newDoubleGeometryBytesPerCall=-1;report.checks.Add("UNMEASURED: this Unity GC allocation API returns zero for allocating baseline too");}
            var beforeTimes=new double[8];var afterTimes=new double[8];var oldMesh=new Mesh();oldMesh.MarkDynamic();
            try
            {
                for(int batch=0;batch<8;batch++)for(int half=0;half<2;half++)
                {
                    bool optimized=((batch+half)%2)==1;long start=System.Diagnostics.Stopwatch.GetTimestamp();
                    for(int i=0;i<1000;i++)
                    {
                        float angle=i%120;
                        if(optimized)buffer.Update(mesh,opening,angle,true,true,.0032f,.0005f,0,0,true,angle+1);
                        else {var v=Legacy(opening,angle,true,true,.0032f,.0005f,0,0,true,angle+1);oldMesh.Clear();oldMesh.vertices=v;oldMesh.triangles=PhysicalDoorLeafMeshBuffer.DoubleTriangles;oldMesh.RecalculateBounds();}
                    }
                    double ms=(System.Diagnostics.Stopwatch.GetTimestamp()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency/1000;
                    if(optimized)afterTimes[batch]=ms;else beforeTimes[batch]=ms;
                }
                File.WriteAllText(Path.Combine(root,"遮挡移动交替计时.txt"),"old_ms_per_update="+string.Join(",",beforeTimes)+"\nnew_ms_per_update="+string.Join(",",afterTimes)+"\n1000 changing angles per batch; 8 alternating batches per implementation; desktop CPU only\n");
                Array.Sort(beforeTimes);Array.Sort(afterTimes);report.oldMovingMedianMs=(beforeTimes[3]+beforeTimes[4])*.5;report.newMovingMedianMs=(afterTimes[3]+afterTimes[4])*.5;
            }
            finally {UnityEngine.Object.DestroyImmediate(oldMesh);}
            typeof(PhysicalDoorOcclusionBaseline14).GetMethod("Awake",Hidden).Invoke(old,null);typeof(PhysicalDoorOcclusion).GetMethod("Awake",Hidden).Invoke(current,null);old.Initialize(portal);current.Initialize(portal);
            portal.physicalOpeningOnly=true;portal.fullMeadowView=false;portal.calibrationHidden=false;old.RequireVisualVerification=current.RequireVisualVerification=true;
            for(int i=0;i<20;i++){old.Evaluate(i);current.Evaluate(i);}
            Compare(newGo.GetComponent<MeshFilter>().sharedMesh,oldGo.GetComponent<MeshFilter>().sharedMesh.vertices,report);
            foreach(string property in new[]{"_StencilPass","_DepthTest"})Check(newGo.GetComponent<MeshRenderer>().sharedMaterial.GetFloat(property)==oldGo.GetComponent<MeshRenderer>().sharedMaterial.GetFloat(property),"material state unchanged "+property,report);
            Check(old.State==current.State&&old.FailClosed==current.FailClosed,"component state unchanged without telemetry",report);
            before=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<n;i++)old.Evaluate(i);report.oldComponentBytesPerCall=(GC.GetAllocatedBytesForCurrentThread()-before)/n;
            before=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<n;i++)current.Evaluate(i);report.newComponentBytesPerCall=(GC.GetAllocatedBytesForCurrentThread()-before)/n;
            if(report.oldComponentBytesPerCall>0)Check(report.newComponentBytesPerCall==0,"closed/waiting component zero managed allocation after warmup",report);
            else report.oldComponentBytesPerCall=report.newComponentBytesPerCall=-1;
            report.passed=true;
        }
        finally
        {
            if(old!=null)typeof(PhysicalDoorOcclusionBaseline14).GetMethod("OnDestroy",Hidden).Invoke(old,null);
            if(current!=null)typeof(PhysicalDoorOcclusion).GetMethod("OnDestroy",Hidden).Invoke(current,null);
            UnityEngine.Object.DestroyImmediate(oldGo);UnityEngine.Object.DestroyImmediate(newGo);UnityEngine.Object.DestroyImmediate(go);UnityEngine.Object.DestroyImmediate(mesh);UnityEngine.Object.DestroyImmediate(legacyBoundsMesh);
            File.WriteAllText(Path.Combine(root,"遮挡缓冲复核.json"),JsonUtility.ToJson(report,true));
        }
        Debug.Log("[DoorLeafMeshReuse] PASS geometry="+report.geometryCases+" corners="+report.cornerCopyCases+" oldDoubleBytes="+report.oldDoubleGeometryBytesPerCall+" newDoubleBytes="+report.newDoubleGeometryBytesPerCall+" oldComponentBytes="+report.oldComponentBytesPerCall+" newComponentBytes="+report.newComponentBytesPerCall);
    }
}
