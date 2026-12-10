#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

// Licensed source assets are recorded in ScannedAssets/catalog.json. Shared materials and meshes
// are reused between instances; only this component's material clones and generated ground are owned.
public sealed class ScannedSceneDetailsRound87Candidate : MonoBehaviour
{
    readonly StoryMaterialStateRound87Candidate shaderState=new StoryMaterialStateRound87Candidate();

    [Serializable] public class Catalog { public Asset[] assets; }
    [Serializable] public class Asset { public string name;public Part[] parts; }
    [Serializable] public class Part { public string mesh,diffuse,normal,arm;public bool alpha; }
    Catalog catalog;readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
    readonly List<Mesh> generated=new List<Mesh>();
    Transform fallenLeaves;
    bool terrain;
    public int MeshCount{get;private set;}
    public static ScannedSceneDetailsRound87Candidate Create(Transform parent,bool campus)
    {
        var go=new GameObject(campus?"ScannedCampusPlanting":"ScannedMemoryPlanting");go.transform.SetParent(parent,false);
        var s=go.AddComponent<ScannedSceneDetailsRound87Candidate>();s.catalog=JsonUtility.FromJson<Catalog>(Resources.Load<TextAsset>("ScannedAssets/catalog").text);
        if(campus)s.BuildCampus();else s.BuildMemory();return s;
    }
    Material Mat(Part p)
    {
        string key=p.diffuse??p.mesh;if(materials.TryGetValue(key,out var found))return found;
        var m=new Material(Shader.Find("Suzume/ScannedSurface")){name=key,enableInstancing=true};
        m.mainTexture=Resources.Load<Texture2D>("ScannedAssets/"+p.diffuse);
        if(m.mainTexture==null)throw new InvalidOperationException("Missing source texture "+p.diffuse);
        if(!string.IsNullOrEmpty(p.normal))m.SetTexture("_NormalTex",Resources.Load<Texture2D>("ScannedAssets/"+p.normal));
        if(!string.IsNullOrEmpty(p.arm)){m.SetTexture("_ArmTex",Resources.Load<Texture2D>("ScannedAssets/"+p.arm));m.SetFloat("_HasArm",1);}
        if(p.alpha)
        {
            string alpha=p.mesh.StartsWith("fern")?"fern_02_alpha_1k":p.mesh.StartsWith("tree_small")?"tree_small_02_leaves_alpha_1k":"island_tree_02_leaves_alpha_1k";
            var texture=Resources.Load<Texture2D>("ScannedAssets/"+alpha);
            if(texture!=null){m.SetTexture("_AlphaTex",texture);m.SetFloat("_Cutout",.45f);}
            m.SetFloat("_Foliage",1);
        }
        materials.Add(key,m);return m;
    }
    public static ScannedSceneDetailsRound87Candidate CreateClassroom(Transform parent)
    {
        var go=new GameObject("ScannedClassroomProps");go.transform.SetParent(parent,false);
        var s=go.AddComponent<ScannedSceneDetailsRound87Candidate>();s.catalog=JsonUtility.FromJson<Catalog>(Resources.Load<TextAsset>("ScannedAssets/catalog").text);
        s.Add("painted_wooden_chair_02",new Vector3(-2.6f,0,-6.9f),.96f,28);
        s.Add("book_encyclopedia_set_01",new Vector3(-1.5f,.9f,-3.1f),.22f,12,0,2);
        s.Add("book_encyclopedia_set_01",new Vector3(1.3f,.9f,-4.4f),.21f,-25,4,2);
        return s;
    }
    void Add(string name,Vector3 position,float height,float yaw=0,int partIndex=-1,int partCount=1,Vector3 targetSize=default(Vector3))
    {
        var asset=Array.Find(catalog.assets,a=>a.name==name);if(asset==null)throw new InvalidOperationException("Missing catalog asset "+name);
        var group=new GameObject(name).transform;group.SetParent(transform,false);
        Bounds bounds=new Bounds();bool first=true;
        for(int i=0;i<asset.parts.Length;i++)
        {
            if(partIndex>=0&&(i<partIndex||i>=partIndex+partCount))continue;var p=asset.parts[i];
            var prefab=Resources.Load<GameObject>("ScannedAssets/"+p.mesh);if(prefab==null)throw new InvalidOperationException("Missing imported scan "+p.mesh);
            var go=Instantiate(prefab,group,false);
            foreach(var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                r.sharedMaterial=Mat(p);r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;MeshCount++;
                if(targetSize.x>20){var block=new MaterialPropertyBlock();block.SetFloat("_Distant",1);r.SetPropertyBlock(block);}
                var b=r.GetComponent<MeshFilter>().sharedMesh.bounds;
                for(int k=0;k<8;k++){var v=b.center+Vector3.Scale(b.extents,new Vector3((k&1)==0?-1:1,(k&2)==0?-1:1,(k&4)==0?-1:1));v=group.InverseTransformPoint(r.transform.TransformPoint(v));if(first){bounds=new Bounds(v,Vector3.zero);first=false;}else bounds.Encapsulate(v);}
            }
        }
        var offset=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
        foreach(Transform child in group)child.localPosition-=offset;
        group.localScale=targetSize==Vector3.zero?Vector3.one*(height/Mathf.Max(.01f,bounds.size.y)):new Vector3(targetSize.x/bounds.size.x,targetSize.y/bounds.size.y,targetSize.z/bounds.size.z);group.localRotation=Quaternion.Euler(0,yaw,0);
        if(terrain&&targetSize.x<20)position.y+=StoryGroundDetail.GroundHeight(position.x,position.z);
        group.localPosition=position;
    }
    void Ground(string texture,float width,float depth,Vector3 center)
    {
        var mesh=new Mesh{name="ScannedGround"};mesh.vertices=new[]{new Vector3(-width/2,0,depth/2),new Vector3(width/2,0,depth/2),new Vector3(width/2,0,-depth/2),new Vector3(-width/2,0,-depth/2)};
        mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};mesh.triangles=new[]{0,1,2,0,2,3};
        if(terrain)
        {
            const int steps=64;var vertices=new Vector3[(steps+1)*(steps+1)];var uv=new Vector2[vertices.Length];var tris=new int[steps*steps*6];int q=0;
            for(int z=0;z<=steps;z++)for(int x=0;x<=steps;x++)
            {
                int i=z*(steps+1)+x;float px=(x/(float)steps-.5f)*width,pz=(z/(float)steps-.5f)*depth;
                vertices[i]=new Vector3(px,StoryGroundDetail.GroundHeight(px+center.x,pz+center.z),pz);uv[i]=new Vector2(x/(float)steps,z/(float)steps);
                if(x<steps&&z<steps){tris[q++]=i;tris[q++]=i+steps+1;tris[q++]=i+1;tris[q++]=i+1;tris[q++]=i+steps+1;tris[q++]=i+steps+2;}
            }
            mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=tris;
        }
        mesh.RecalculateNormals();mesh.RecalculateBounds();mesh.RecalculateTangents();generated.Add(mesh);
        var go=new GameObject("TexturedGround");go.transform.SetParent(transform,false);go.transform.localPosition=center;go.AddComponent<MeshFilter>().sharedMesh=mesh;
        var m=Mat(new Part{mesh=texture,diffuse=texture+"_diff_2k",normal=texture+"_nor_gl_2k",arm=texture+"_arm_2k"});m.SetFloat("_WorldUV",1);m.SetFloat("_Tiling",.45f);
        m.SetFloat("_GroundKind",texture=="grass_ground"?1:2);m.SetVector("_GroundOrigin",center);
        if(texture=="grass_ground")m.color=new Color(.72f,1.0f,.70f);
        else m.color=new Color(.66f,.79f,.59f);
        go.AddComponent<MeshRenderer>().sharedMaterial=m;MeshCount++;
    }
    void BuildCampus()
    {
        Ground("grass_ground",50,55,new Vector3(0,-.011f,-15));
        Detail(StoryGroundDetail.Grass(true),"CampusUnderstory",true);
        fallenLeaves=Detail(StoryGroundDetail.Leaves(),"AutumnLeafLitter",false);
        Add("tree_small_02",new Vector3(-4.5f,0,-2.4f),6.2f,32);
        Add("tree_small_02",new Vector3(4.8f,0,-3.7f),6.6f,168);
        Add("tree_small_02",new Vector3(-5.0f,0,-10.5f),7.1f,250);
        Add("tree_small_02",new Vector3(5.2f,0,-13.2f),7.4f,80);
        Add("tree_small_02",new Vector3(-4.4f,0,-23),7,190);
        Add("tree_small_02",new Vector3(5.0f,0,-27),7.8f,330);
        Add("painted_wooden_bench",new Vector3(-3.05f,0,-3.4f),.88f,180);
        Add("painted_wooden_bench",new Vector3(3.05f,0,-4.8f),.88f,180);
        for(int i=0;i<8;i++)Add("fern_02",new Vector3((i%2==0?-1:1)*(3.1f+(i%3)*.31f),0,-1.7f-i*1.7f),.20f+(i%3)*.04f,i*51,i%4);
    }
    void BuildMemory()
    {
        terrain=true;
        Ground("forest_ground_04",70,80,new Vector3(0,-.02f,-28));
        Detail(StoryGroundDetail.Grass(false),"WaterBankUnderstory",true);
        Add("island_tree_02",new Vector3(-5.9f,-.03f,-8.5f),5.3f,90);
        Add("tree_small_02",new Vector3(6.2f,-.02f,-11),6.8f,210);
        for(int i=0;i<12;i++)Add("fern_02",new Vector3((i%2==0?-1:1)*(2.92f+(i%3)*.2f),.02f,-.7f-i*.72f),.28f+(i%3)*.08f,i*73,i%4);
        for(int i=0;i<8;i++)Add("rock_moss_set_01",new Vector3((i%2==0?-1:1)*(3.0f+(i%3)*.25f),-.01f,-1.4f-i*1.05f),.20f+(i%3)*.12f,i*47,i%6);
        for(int i=0;i<9;i++)Add("rock_moss_set_01",new Vector3(Mathf.Sin(i*1.7f)*.17f,-.012f,-.7f-i*.81f),.15f,i*21,i%6,1,new Vector3(.86f+.10f*Mathf.Sin(i*2.6f),.145f,.69f));
        Add("rock_moss_set_01",new Vector3(-21,-1,-47),8,40,2,1,new Vector3(42,9,22));
        Add("rock_moss_set_01",new Vector3(20,-1,-54),7,155,4,1,new Vector3(48,11,26));
        Add("rock_moss_set_01",new Vector3(0,-1,-78),7,12,0,1,new Vector3(70,9,25));
    }
    Transform Detail(Mesh mesh,string name,bool wind)
    {
        generated.Add(mesh);var go=new GameObject(name);go.transform.SetParent(transform,false);
        go.AddComponent<MeshFilter>().sharedMesh=mesh;
        var m=new Material(Shader.Find("Suzume/ScannedSurface")){name=name};
        m.SetFloat("_VertexColor",1);m.SetFloat("_Foliage",wind?1:0);materials.Add(name,m);
        var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=m;
        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
        MeshCount++;return go.transform;
    }
    public void SetMood(float night,float season,float elapsed)
    {if(fallenLeaves!=null)fallenLeaves.gameObject.SetActive(season>.1f);int changes=shaderState.Mood(night,season,elapsed,materials.Count);if(changes!=0)foreach(var m in materials.Values){if((changes&StoryMaterialStateRound87Candidate.NightFlag)!=0)m.SetFloat("_Night",night);if((changes&StoryMaterialStateRound87Candidate.SeasonFlag)!=0)m.SetFloat("_Season",season);if((changes&StoryMaterialStateRound87Candidate.TimeFlag)!=0)m.SetFloat("_StoryTime",elapsed);}}
    public void ApplyPortal(PortalManager portal,bool full=false)
    {var plane=portal.ComputeWorldClipPlane();if(shaderState.Portal(plane,full,materials.Count))foreach(var m in materials.Values){m.SetFloat("_StencilComp",full?8:3);m.SetFloat("_UseClipPlane",full?0:1);m.SetVector("_ClipPlane",plane);}}
    public void SetVeil(float amount,Color color)
    {if(shaderState.Veil(amount,color,materials.Count))foreach(var m in materials.Values){m.SetFloat("_StoryVeil",amount);m.SetColor("_StoryVeilColor",color);}}
    void OnDestroy(){foreach(var m in materials.Values)Release(m);foreach(var m in generated)Release(m);}
    static void Release(UnityEngine.Object o){if(Application.isPlaying)Destroy(o);else DestroyImmediate(o);}
}

#endif
