using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor.SceneManagement;
using UnityEngine;

// Verifies physical door leaf occlusion across both swing directions, both hinge sides,
// four opening angles, and three viewpoints using the actual production PortalMask,
// PhysicalDoorLeafMask, and PortalTarget shaders. The real leaf belongs to passthrough,
// so scene alpha must be zero wherever the physical leaf covers the opening, and >98%
// opaque in the unoccluded open doorway.
public static class PhysicalLeafCoverageAudit
{
    static string Root
    {
        get
        {
            string env=Environment.GetEnvironmentVariable("SUZUME_LEAF_AUDIT_OUTPUT");
            return string.IsNullOrEmpty(env)?"Builds/leaf-occlusion-audit/":env;
        }
    }

    const float LeafThicknessMeters=.002f;
    const float LeafMarginMeters=.0005f;

    [Serializable]
    class Case
    {
        public bool leftHinge;
        public bool opensToward;
        public float angle;
        public float eye;
        public int openingPixels;
        public int virtualOpeningPixels;
        public int requiredClearPixels;
        public int incorrectlyCoveredPixels;
        public int openGapPixels;
        public int virtualOpenGapPixels;
        public float incorrectFraction;
        public float openGapOpaqueFraction;
    }

    [Serializable]
    class Report
    {
        public string scope;
        public bool physicalLeafOcclusionImplemented;
        public bool allOpenGapPixelsOpaque;
        public List<Case> cases=new List<Case>();
    }

    static bool Inside(Vector2 q,Vector2[] polygon,out float edgeDistance)
    {
        edgeDistance=10000f;
        if(polygon==null||polygon.Length<3)return false;
        bool positive=false,negative=false;
        for(int i=0;i<polygon.Length;i++)
        {
            var a=polygon[i];var b=polygon[(i+1)%polygon.Length];var d=b-a;
            if(d.sqrMagnitude<1e-10f)continue;
            float cross=d.x*(q.y-a.y)-d.y*(q.x-a.x);
            positive|=cross>0f;
            negative|=cross<0f;
            edgeDistance=Mathf.Min(edgeDistance,Vector2.Distance(q,a+d*Mathf.Clamp01(Vector2.Dot(q-a,d)/d.sqrMagnitude)));
        }
        return !(positive&&negative);
    }

    static Vector2[] ProjectQuad(Camera camera,Vector3[] corners)
    {
        var p=new Vector2[4];
        int[] ring={0,1,3,2};
        for(int i=0;i<4;i++)p[i]=camera.WorldToScreenPoint(corners[ring[i]]);
        return p;
    }

    static Vector2[] ProjectConvexHull(Camera camera,Vector3[] vertices)
    {
        var pts=new List<Vector2>(vertices.Length);
        for(int i=0;i<vertices.Length;i++)
        {
            var sp=camera.WorldToScreenPoint(vertices[i]);
            pts.Add(new Vector2(sp.x,sp.y));
        }
        pts.Sort((a,b)=>{int cx=a.x.CompareTo(b.x);return cx!=0?cx:a.y.CompareTo(b.y);});
        var unique=new List<Vector2>(pts.Count);
        for(int i=0;i<pts.Count;i++)
            if(unique.Count==0||(pts[i]-unique[unique.Count-1]).sqrMagnitude>1e-6f)unique.Add(pts[i]);
        if(unique.Count<3)return unique.ToArray();
        var hull=new List<Vector2>(unique.Count*2);
        for(int i=0;i<unique.Count;i++)
        {
            while(hull.Count>=2&&Cross2D(hull[hull.Count-2],hull[hull.Count-1],unique[i])<=0f)hull.RemoveAt(hull.Count-1);
            hull.Add(unique[i]);
        }
        int lowerCount=hull.Count;
        for(int i=unique.Count-2;i>=0;i--)
        {
            while(hull.Count>lowerCount&&Cross2D(hull[hull.Count-2],hull[hull.Count-1],unique[i])<=0f)hull.RemoveAt(hull.Count-1);
            hull.Add(unique[i]);
        }
        if(hull.Count>1)hull.RemoveAt(hull.Count-1);
        return hull.ToArray();
    }

    static float Cross2D(Vector2 o,Vector2 a,Vector2 b)=>(a.x-o.x)*(b.y-o.y)-(a.y-o.y)*(b.x-o.x);

    public static void Run()
    {
        string outDir=Root;
        Directory.CreateDirectory(outDir);
        EditorSceneManager.OpenScene("Assets/Scenes/SuzumePortal.unity");
        var portal=UnityEngine.Object.FindObjectOfType<PortalManager>();
        portal.BuildPortal();
        portal.physicalOpeningOnly=true;
        portal.calibrationHidden=false;
        portal.useFullRotation=true;
        portal.portalRotation=Quaternion.identity;
        portal.portalPosition=Vector3.zero;
        portal.portalWidth=.025f;
        portal.portalHeight=.06f;
        portal.UpdatePortalState(); // Apply size/pose before converting world corners into local mesh coordinates.

        var opening=DoorQuadPlacement.Rectangle(Vector3.zero,Quaternion.identity,.025f,.06f);
        portal.SetWorldCorners(opening);
        portal.UpdatePortalState();

        foreach(var renderer in UnityEngine.Object.FindObjectsOfType<Renderer>())renderer.enabled=false;
        portal.transform.Find("DreamWorld").gameObject.SetActive(false);
        portal.enabled=false;
        portal.transform.Find("PortalMask").GetComponent<Renderer>().enabled=true;

        var backdrop=GameObject.CreatePrimitive(PrimitiveType.Quad);
        backdrop.transform.position=new Vector3(0,.03f,-.04f);
        backdrop.transform.localScale=Vector3.one;
        var material=new Material(Shader.Find("Suzume/PortalTarget"));
        material.SetColor("_Color",Color.white);
        material.SetFloat("_Unlit",1f);
        material.SetFloat("_WindStrength",0f);
        material.SetFloat("_AtmosphereIntensity",0f);
        material.SetInt("_StencilComp",3);
        material.SetVector("_ClipPlane",portal.ComputeWorldClipPlane());
        material.SetFloat("_UseClipPlane",1f);
        backdrop.GetComponent<Renderer>().sharedMaterial=material;

        var occlusionGo=new GameObject("PhysicalLeafCoverageAuditOcclusion");
        var occlusion=occlusionGo.AddComponent<PhysicalDoorOcclusion>();
        occlusion.enabled=false; // Driven explicitly via ApplyManualAngleForTest.

        var camera=Camera.main;
        camera.nearClipPlane=.001f;
        camera.farClipPlane=3f;
        camera.fieldOfView=42f;
        camera.aspect=1f;
        camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=Color.clear;
        camera.allowMSAA=false;

        var rt=new RenderTexture(512,512,24,RenderTextureFormat.ARGB32);
        rt.antiAliasing=1;
        camera.targetTexture=rt;

        var report=new Report
        {
            scope="Analytical 25 x 60 mm leaf/opening fixture with production PortalMask, PhysicalDoorLeafMask, and PortalTarget shaders. Both swing directions (opensToward true/false), both hinge sides, four opening angles (0/30/60/90 deg), three viewpoints (+/-32 mm). Not a physical headset observation."
        };

        var thinVerts=new Vector3[8];
        var prismVerts=new Vector3[8];
        var leafCorners=new Vector3[4];

        try
        {
            foreach(bool opensToward in new[]{true,false})
            foreach(bool left in new[]{true,false})
            foreach(float angle in new[]{0f,30f,60f,90f})
            foreach(float eye in new[]{-.032f,0f,.032f})
            {
                occlusion.ApplyManualAngleForTest(opening,angle,left,opensToward,LeafThicknessMeters,LeafMarginMeters,0f,0f);
                var occRenderer=occlusion.GetComponent<Renderer>();
                if(occRenderer==null||occRenderer.sharedMaterial==null)
                    throw new Exception("Missing Suzume/PhysicalDoorLeafMask material/shader during audit.");

                if(!PhysicalDoorLeafGeometry.Fill(opening,angle,left,opensToward,0f,0f,0f,0f,thinVerts))
                    throw new Exception("Failed to compute analytical physical leaf corners.");
                for(int i=0;i<4;i++)leafCorners[i]=thinVerts[i];

                float effectiveAngle=angle<=2f?0f:angle;
                float effectiveThickness=angle<=2f?0f:LeafThicknessMeters;
                if(!PhysicalDoorLeafGeometry.Fill(opening,effectiveAngle,left,opensToward,effectiveThickness,LeafMarginMeters,0f,0f,prismVerts))
                    throw new Exception("Failed to compute physical leaf occlusion prism vertices.");

                camera.transform.position=new Vector3(eye,.032f,.18f);
                camera.transform.LookAt(new Vector3(0,.03f,0));
                camera.Render();

                RenderTexture.active=rt;
                var image=new Texture2D(512,512,TextureFormat.RGBA32,false);
                image.ReadPixels(new Rect(0,0,512,512),0,0);
                image.Apply();
                var pixels=image.GetPixels32();

                var aperturePixels=ProjectQuad(camera,opening);
                var leafPixels=ProjectQuad(camera,leafCorners);
                var prismHullPixels=ProjectConvexHull(camera,prismVerts);

                var row=new Case{leftHinge=left,opensToward=opensToward,angle=angle,eye=eye};
                for(int py=0;py<512;py++)
                for(int px=0;px<512;px++)
                {
                    var q=new Vector2(px+.5f,py+.5f);
                    if(!Inside(q,aperturePixels,out float da)||da<2f)continue;

                    bool opaque=pixels[py*512+px].a>240;
                    row.openingPixels++;
                    if(opaque)row.virtualOpeningPixels++;

                    if(Inside(q,leafPixels,out float dl)&&dl>=2f)
                    {
                        row.requiredClearPixels++;
                        if(opaque)row.incorrectlyCoveredPixels++;
                    }

                    if(!Inside(q,prismHullPixels,out float dp)&&dp>=2f)
                    {
                        row.openGapPixels++;
                        if(opaque)row.virtualOpenGapPixels++;
                    }
                }

                row.incorrectFraction=row.requiredClearPixels==0?0f:row.incorrectlyCoveredPixels/(float)row.requiredClearPixels;
                row.openGapOpaqueFraction=row.openGapPixels==0?1f:row.virtualOpenGapPixels/(float)row.openGapPixels;
                report.cases.Add(row);

                if(row.openingPixels<1000)
                    throw new Exception("Invalid audit setup: aperture projection too small.");
                if(row.incorrectlyCoveredPixels!=0)
                    throw new Exception($"Physical leaf occlusion leak: {row.incorrectlyCoveredPixels}/{row.requiredClearPixels} pixels covered (left={left}, opensToward={opensToward}, angle={angle}, eye={eye}).");
                if(angle<=.1f&&row.virtualOpeningPixels!=0)
                    throw new Exception($"Closed physical leaf must clear 100% of opening, got {row.virtualOpeningPixels}/{row.openingPixels} opaque (left={left}, opensToward={opensToward}, eye={eye}).");
                if(row.openGapPixels>=100&&row.openGapOpaqueFraction<.98f)
                    throw new Exception($"Open-gap virtual coverage too low: {row.virtualOpenGapPixels}/{row.openGapPixels} ({row.openGapOpaqueFraction:P2} < 98%) (left={left}, opensToward={opensToward}, angle={angle}, eye={eye}).");
                if(angle>=89.9f&&(row.openGapPixels<row.openingPixels*.50f||row.openGapOpaqueFraction<.98f))
                    throw new Exception($"Wide-open 90 deg gap over-occluded: openGap={row.openGapPixels}/{row.openingPixels}, opaque={row.openGapOpaqueFraction:P2} (left={left}, opensToward={opensToward}, eye={eye}).");

                if(opensToward&&left&&angle==60f&&eye==-.032f)
                {
                    File.WriteAllBytes(Path.Combine(outDir,"actual-alpha.png"),image.EncodeToPNG());
                    var reference=new Color32[512*512];
                    for(int py=0;py<512;py++)
                    for(int px=0;px<512;px++)
                    {
                        var q=new Vector2(px+.5f,py+.5f);
                        bool aperture=Inside(q,aperturePixels,out _);
                        bool leafHit=Inside(q,leafPixels,out _);
                        reference[py*512+px]=aperture&&!leafHit?new Color32(255,255,255,255):new Color32(0,0,0,0);
                    }
                    image.SetPixels32(reference);
                    image.Apply();
                    File.WriteAllBytes(Path.Combine(outDir,"required-alpha.png"),image.EncodeToPNG());
                }

                UnityEngine.Object.DestroyImmediate(image);
            }
        }
        finally
        {
            camera.targetTexture=null;
            RenderTexture.active=null;
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(occlusionGo);
            UnityEngine.Object.DestroyImmediate(backdrop);
            UnityEngine.Object.DestroyImmediate(material);
        }

        report.physicalLeafOcclusionImplemented=report.cases.TrueForAll(c=>c.incorrectlyCoveredPixels==0);
        report.allOpenGapPixelsOpaque=report.cases.TrueForAll(c=>c.openGapPixels<100||c.openGapOpaqueFraction>=.98f);
        File.WriteAllText(Path.Combine(outDir,"coverage-audit.json"),JsonUtility.ToJson(report,true));

        int covered=0,required=0,gapTotal=0,gapOpaque=0;
        foreach(var c in report.cases)
        {
            covered+=c.incorrectlyCoveredPixels;
            required+=c.requiredClearPixels;
            gapTotal+=c.openGapPixels;
            gapOpaque+=c.virtualOpenGapPixels;
        }
        float gapPct=gapTotal==0?100f:100f*gapOpaque/gapTotal;
        string summary=$"PASS_LEAF_OCCLUSION: {covered}/{required} foreground-leaf leak pixels (0%), {gapOpaque}/{gapTotal} ({gapPct:F2}%) unoccluded open-gap pixels opaque across {report.cases.Count} analytical views (both opensToward true/false, both hinge sides, 0/30/60/90 deg, +/-32 mm). No field measurement.";
        File.WriteAllText(Path.Combine(outDir,"coverage-audit.txt"),summary+"\n");
        Debug.Log("[PhysicalLeafCoverageAudit] "+summary);
    }
}
