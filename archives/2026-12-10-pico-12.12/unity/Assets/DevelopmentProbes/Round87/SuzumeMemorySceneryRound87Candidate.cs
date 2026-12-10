#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

// Original 3D interpretation. Meshes keep real depth, binocular parallax and physical-door masking.
public sealed class SuzumeMemorySceneryRound87Candidate : MonoBehaviour
{
    readonly StoryMaterialStateRound87Candidate shaderState=new StoryMaterialStateRound87Candidate();

    readonly List<Material> materials=new List<Material>();
    Transform chair,leaf,bathhouse;Material sky,water;
    Mesh waterMesh,doorReverseMesh;
    ScannedSceneDetailsRound87Candidate details;
    public int MeshCount{get;private set;}
    public static SuzumeMemorySceneryRound87Candidate Create(Transform parent)
    {var go=new GameObject("SuzumeMemoryEnvironment");go.transform.SetParent(parent,false);var s=go.AddComponent<SuzumeMemorySceneryRound87Candidate>();s.Build();return s;}
    Material Mat(string name)
    {
        var shader=Shader.Find("Suzume/MemorySurface");
        if(shader==null)throw new System.InvalidOperationException("Missing memory shader");
        var m=new Material(shader){name="Memory_"+name};materials.Add(m);return m;
    }
    Transform Model(string name)
    {
        var prefab=Resources.Load<GameObject>("StoryRemaster/"+name);
        if(prefab==null)throw new System.InvalidOperationException("Missing story mesh "+name);
        var go=Instantiate(prefab,transform,false);go.name=name;
        var mat=Mat(name);
        if(name=="BathhouseShell")
        {
            mat.shader=Shader.Find("Suzume/ScannedSurface");mat.mainTexture=Resources.Load<Texture2D>("ScannedAssets/damaged_plaster_diff_2k");
            mat.SetTexture("_NormalTex",Resources.Load<Texture2D>("ScannedAssets/damaged_plaster_nor_gl_2k"));mat.SetTexture("_ArmTex",Resources.Load<Texture2D>("ScannedAssets/damaged_plaster_arm_2k"));mat.SetFloat("_HasArm",1);
        }
        else mat.mainTexture=Resources.Load<Texture2D>("StoryRemaster/"+name+"_baked");
        if(name=="Bathhouse"||name=="Rubble")mat.SetFloat("_Weathering",1);
        if(mat.mainTexture==null)throw new System.InvalidOperationException("Missing story texture "+name);
        foreach(var r in go.GetComponentsInChildren<Renderer>(true)){r.sharedMaterial=mat;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;MeshCount++;}
        return go.transform;
    }
    void Build()
    {
        bathhouse=Model("Bathhouse");Model("BathhouseShell").SetParent(bathhouse,false);Model("Rubble");Model("DoorFrame");
        chair=Model("Chair");leaf=Model("DoorLeaf");
        var reverse=new GameObject("DoorReverseMouldings");reverse.transform.SetParent(leaf,false);
        // OBJ import changes handedness on X; generated trim must use the same space.
        reverse.transform.localScale=new Vector3(-1,1,1);
        doorReverseMesh=StoryGroundDetail.DoorReverse();reverse.AddComponent<MeshFilter>().sharedMesh=doorReverseMesh;
        var trim=Mat("DoorReverse");trim.shader=Shader.Find("Suzume/ScannedSurface");trim.SetFloat("_VertexColor",1);
        reverse.AddComponent<MeshRenderer>().sharedMaterial=trim;MeshCount++;
        details=ScannedSceneDetailsRound87Candidate.Create(transform,false);MeshCount+=details.MeshCount;
        var dome=GameObject.CreatePrimitive(PrimitiveType.Sphere);dome.name="MemorySky";dome.transform.SetParent(transform,false);
        dome.transform.localScale=Vector3.one*360;Release(dome.GetComponent<Collider>());
        sky=Mat("Sky");sky.SetFloat("_Surface",2);dome.GetComponent<Renderer>().sharedMaterial=sky;MeshCount++;
        var pool=new GameObject("ReflectingWater");pool.transform.SetParent(transform,false);
        waterMesh=new Mesh{name="MemoryWaterSurface"};
        waterMesh.vertices=new[]{new Vector3(-2.60f,.025f,-.31f),new Vector3(2.60f,.025f,-.31f),new Vector3(2.60f,.025f,-8.0f),new Vector3(-2.60f,.025f,-8.0f)};
        waterMesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};waterMesh.triangles=new[]{0,1,2,0,2,3};waterMesh.RecalculateNormals();waterMesh.RecalculateBounds();
        pool.AddComponent<MeshFilter>().sharedMesh=waterMesh;water=Mat("Water");water.SetFloat("_Surface",1);pool.AddComponent<MeshRenderer>().sharedMaterial=water;MeshCount++;
        water.SetTexture("_PoolFloor",Resources.Load<Texture2D>("ScannedAssets/rock_moss_set_01_diff_1k"));
        SetChapter(1,0);
    }
    public void SetChapter(int chapter,float elapsed)
    {
        float night=chapter==1?.20f:chapter==2?.55f:chapter==3?1:.12f;
        int changes=shaderState.Mood(night,0,elapsed,materials.Count);if(changes!=0)foreach(var m in materials){if((changes&StoryMaterialStateRound87Candidate.NightFlag)!=0)m.SetFloat("_Night",night);if((changes&StoryMaterialStateRound87Candidate.TimeFlag)!=0)m.SetFloat("_StoryTime",elapsed);}
        details.SetMood(night,0,elapsed);
        // The ruins remain in the first two chapters; the open landscape holds the memory and return.
        bathhouse.gameObject.SetActive(chapter<=2);
        float travel=chapter==2?Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/12)):chapter>=3?1:0;
        chair.localPosition=new Vector3(.17f,.15f,-1.70f-travel*1.7f);
        chair.localRotation=Quaternion.Euler(0,chapter==2?12+Mathf.Sin(elapsed*.8f)*5:12,chapter==2?Mathf.Sin(elapsed*1.6f)*3:0);
        chair.localScale=Vector3.one*.94f;
        leaf.localPosition=new Vector3(-.57f,0,-6.9f);
        float angle=chapter>=4?Mathf.Lerp(100,12,Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/28))):chapter==3?112:chapter==2?85:66;
        leaf.localRotation=Quaternion.Euler(0,-angle,0);
    }
    static float Night(int chapter)=>chapter==1?.20f:chapter==2?.55f:chapter==3?1:.12f;
    static float Angle(int chapter,float elapsed)=>chapter>=4?Mathf.Lerp(100,12,Mathf.SmoothStep(0,1,Mathf.Clamp01(elapsed/28))):chapter==3?112:chapter==2?85:66;
    public void BlendPose(int from,float fromTime,int to,float progress)
    {
        float t=Mathf.SmoothStep(0,1,progress),night=Mathf.Lerp(Night(from),Night(to),t);
        if(shaderState.Night(night,materials.Count))foreach(var m in materials)m.SetFloat("_Night",night);
        details.SetMood(night,0,fromTime);
        leaf.localRotation=Quaternion.Euler(0,-Mathf.Lerp(Angle(from,fromTime),Angle(to,0),t),0);
        // The walking chair settles before the next scene instead of snapping at the swap.
        float oldYaw=from==2?12+Mathf.Sin(fromTime*.8f)*5:12,oldRoll=from==2?Mathf.Sin(fromTime*1.6f)*3:0;
        chair.localRotation=Quaternion.Euler(0,Mathf.Lerp(oldYaw,12,t),Mathf.Lerp(oldRoll,0,t));
    }
    public void SetVeil(float amount,Color color)
    {if(shaderState.Veil(amount,color,materials.Count))foreach(var m in materials){m.SetFloat("_StoryVeil",amount);m.SetColor("_StoryVeilColor",color);}details.SetVeil(amount,color);}
    public void ApplyPortal(PortalManager portal,bool full=false)
    {
        var plane=portal.ComputeWorldClipPlane();
        if(shaderState.Portal(plane,full,materials.Count))foreach(var m in materials){m.SetFloat("_StencilComp",full?8:3);m.SetFloat("_UseClipPlane",full?0:1);m.SetVector("_ClipPlane",plane);}
        details.ApplyPortal(portal,full);
    }
    void OnDestroy(){foreach(var m in materials)Release(m);Release(waterMesh);Release(doorReverseMesh);}
    static void Release(Object value){if(value==null)return;if(Application.isPlaying)Destroy(value);else DestroyImmediate(value);}
}

#endif
