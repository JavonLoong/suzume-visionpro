#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

// Modeled against archival gate photographs. Campus surrounds and the classroom are interpretive.
// Static light is baked off-device; runtime geometry retains stereo depth and door masking.
public sealed class HistoricalCampusSceneryRound87Candidate : MonoBehaviour
{
    readonly StoryMaterialStateRound87Candidate shaderState=new StoryMaterialStateRound87Candidate();

    Transform campus,university,classroom,notebook;
    Material notebookMaterial;Mesh notebookMesh;int shownChapter=-1;
    ScannedSceneDetailsRound87Candidate details,studyDetails;
    readonly List<Material> materials=new List<Material>();
    public int MeshCount {get;private set;}
    public static HistoricalCampusSceneryRound87Candidate Create(Transform parent)
    {var go=new GameObject("HistoricalEnvironment");go.transform.SetParent(parent,false);var s=go.AddComponent<HistoricalCampusSceneryRound87Candidate>();s.Build();return s;}
    Transform Group(string name,Transform parent){var t=new GameObject(name).transform;t.SetParent(parent,false);return t;}
    Material MaterialFor(string mesh)
    {
        var shader=Shader.Find("Suzume/HistoryBaked");if(shader==null)throw new System.InvalidOperationException("Missing historical scene shader");
        var m=new Material(shader){name="History_"+mesh};materials.Add(m);
        m.SetFloat("_StencilComp",3);m.SetFloat("_UseClipPlane",1);
        if(mesh=="Grass")m.color=new Color(.18f,.28f,.095f);
        else
        {
            string texture=mesh=="Leaves"?"elm_foliage":mesh=="GatePlaque"||mesh=="ClassroomChalk"?mesh:mesh+"_baked";
            m.mainTexture=Resources.Load<Texture2D>("HistoryRemaster/"+texture);
            if(m.mainTexture==null)throw new System.InvalidOperationException("Missing baked texture "+texture);
        }
        if(mesh=="Leaves"){m.SetFloat("_Cutout",.5f);m.SetFloat("_Wind",.012f);m.color=new Color(.74f,.83f,.65f);}
        if(mesh=="Path"){m.SetFloat("_Paving",1);m.SetTexture("_DetailAtlas",Resources.Load<Texture2D>("HistoryRemaster/material_atlas"));}
        if(mesh=="GatePlaque")m.color=new Color(.8f,.8f,.8f);
        if(mesh=="ClassroomChalk")m.color=new Color(.88f,.88f,.84f);
        if(mesh=="Classroom"||mesh=="ClassroomProps")m.color=new Color(1.25f,1.23f,1.18f);
        return m;
    }
    void Model(string name,Transform parent)
    {
        var prefab=Resources.Load<GameObject>("HistoryRemaster/"+name);
        if(prefab==null)throw new System.InvalidOperationException("Missing history mesh "+name);
        var root=Instantiate(prefab,parent,false);root.name=name;var mat=MaterialFor(name);
        foreach(var r in root.GetComponentsInChildren<Renderer>(true)){r.sharedMaterial=mat;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;MeshCount++;}
    }
    void Build()
    {
        campus=Group("HistoricalCampusSchematic",transform);university=Group("University1928AndReturn1946",campus);classroom=Group("WartimeClassroom1938Schematic",transform);
        foreach(string n in new[]{"Ground","Path","Gate","GatePlaque","CampusProps"})Model(n,campus);
        details=ScannedSceneDetailsRound87Candidate.Create(campus,true);MeshCount+=details.MeshCount;
        Model("Hall",university);Model("Classroom",classroom);Model("ClassroomProps",classroom);Model("ClassroomChalk",classroom);
        studyDetails=ScannedSceneDetailsRound87Candidate.CreateClassroom(classroom);MeshCount+=studyDetails.MeshCount;
        var sky=GameObject.CreatePrimitive(PrimitiveType.Sphere);sky.name="DaylightSky";sky.transform.SetParent(transform,false);sky.transform.localPosition=new Vector3(0,1,0);sky.transform.localScale=Vector3.one*150;
        if(Application.isPlaying)Destroy(sky.GetComponent<Collider>());else DestroyImmediate(sky.GetComponent<Collider>());
        var skyMaterial=new Material(Shader.Find("Suzume/HistoryBaked")){name="HistoryDaylight"};skyMaterial.SetFloat("_IsSky",1);materials.Add(skyMaterial);sky.GetComponent<Renderer>().sharedMaterial=skyMaterial;MeshCount++;
        BuildNotebook();SetChapter(1);
    }
    void BuildNotebook()
    {
        notebook=Group("TravellingNotebook",transform);
        notebookMesh=new Mesh{name="OpenNotebookPages"};
        var vertices=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();
        const int divisions=32;
        for(int i=0;i<=divisions;i++)
        {
            float u=i/(float)divisions,x=(u-.5f)*.46f,t=Mathf.Abs(x)/.23f;
            // A central gutter, gently arched leaves and a lifted outer edge.
            float y=.009f+.017f*Mathf.Sin(t*Mathf.PI*.85f)+.0025f*t;
            vertices.Add(new Vector3(x,y,.15f));vertices.Add(new Vector3(x,y,-.15f));
            uv.Add(new Vector2(1-u,0));uv.Add(new Vector2(1-u,1));
            if(i<divisions){int n=i*2;triangles.AddRange(new[]{n,n+2,n+3,n,n+3,n+1});}
        }
        // A paper block makes the open notebook read as an object at close range.
        for(int side=-1;side<=1;side+=2)
        {
            int n=vertices.Count;float x=side*.23f,y=.009f+.017f*Mathf.Sin(Mathf.PI*.85f)+.0025f;
            vertices.AddRange(new[]{new Vector3(x,.003f,.15f),new Vector3(x,y,.15f),new Vector3(x,y,-.15f),new Vector3(x,.003f,-.15f)});
            float u=side<0?.02f:.98f;uv.AddRange(new[]{new Vector2(u,.1f),new Vector2(u,.11f),new Vector2(u,.12f),new Vector2(u,.13f)});
            triangles.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
        }
        notebookMesh.SetVertices(vertices);notebookMesh.SetUVs(0,uv);notebookMesh.SetTriangles(triangles,0);notebookMesh.RecalculateNormals();notebookMesh.RecalculateBounds();
        notebook.gameObject.AddComponent<MeshFilter>().sharedMesh=notebookMesh;
        notebookMaterial=new Material(Shader.Find("Suzume/HistoryBaked")){name="JourneyNotebook"};materials.Add(notebookMaterial);
        notebook.gameObject.AddComponent<MeshRenderer>().sharedMaterial=notebookMaterial;MeshCount++;
        var cover=GameObject.CreatePrimitive(PrimitiveType.Cube);cover.name="NotebookClothCover";cover.transform.SetParent(notebook,false);
        cover.transform.localPosition=new Vector3(0,0,0);cover.transform.localScale=new Vector3(.478f,.006f,.314f);
        if(Application.isPlaying)Destroy(cover.GetComponent<Collider>());else DestroyImmediate(cover.GetComponent<Collider>());
        var coverMaterial=new Material(Shader.Find("Suzume/HistoryBaked")){name="NotebookCloth",color=new Color(.075f,.13f,.12f)};materials.Add(coverMaterial);
        cover.GetComponent<MeshRenderer>().sharedMaterial=coverMaterial;MeshCount++;
    }
    public void SetChapter(int chapter,float elapsed=0)
    {
        campus.gameObject.SetActive(chapter!=3);university.gameObject.SetActive(chapter>=2);classroom.gameObject.SetActive(chapter==3);
        int changes=shaderState.Mood(0,chapter>=4?1:0,elapsed,materials.Count);if(changes!=0)foreach(var m in materials){if((changes&StoryMaterialStateRound87Candidate.SeasonFlag)!=0)m.SetFloat("_Season",chapter>=4?1:0);if((changes&StoryMaterialStateRound87Candidate.TimeFlag)!=0)m.SetFloat("_StoryTime",elapsed);}
        details.SetMood(0,chapter>=4?.70f:0,elapsed);
        studyDetails.SetMood(0,0,elapsed);
        if(shownChapter==chapter)return;shownChapter=chapter;
        notebookMaterial.mainTexture=Resources.Load<Texture2D>("HistoryRemaster/Journey"+Mathf.Clamp(chapter,1,4));
        notebook.localPosition=chapter==3?new Vector3(1.47f,.91f,-1.47f):new Vector3(-1.1f,.746f,-1.01f);
    }
    public void ApplyPortal(PortalManager portal,bool full=false)
    {
        var plane=portal.ComputeWorldClipPlane();
        if(shaderState.Portal(plane,full,materials.Count))foreach(var m in materials){m.SetFloat("_StencilComp",full?8:3);m.SetFloat("_UseClipPlane",full?0:1);m.SetVector("_ClipPlane",plane);}
        details.ApplyPortal(portal,full);
        studyDetails.ApplyPortal(portal,full);
    }
    public void SetVeil(float amount,Color color)
    {if(shaderState.Veil(amount,color,materials.Count))foreach(var m in materials){m.SetFloat("_StoryVeil",amount);m.SetColor("_StoryVeilColor",color);}details.SetVeil(amount,color);studyDetails.SetVeil(amount,color);}
    void OnDestroy(){foreach(var m in materials){if(Application.isPlaying)Destroy(m);else DestroyImmediate(m);}if(notebookMesh!=null){if(Application.isPlaying)Destroy(notebookMesh);else DestroyImmediate(notebookMesh);}}
}

#endif
