#if UNITY_EDITOR
using UnityEngine;

public sealed class PortalStorySceneryRound87Original : MonoBehaviour
{
    Transform cinema,history;
    HistoricalCampusSceneryRound87Original historical;
    SuzumeMemorySceneryRound87Original memory;
    PortalManager lastPortal;
    Renderer bridgeCaption;Material bridgeMaterial;string bridgeKey="";
    public int MeshCount=>historical.MeshCount+memory.MeshCount+1;
    public static PortalStorySceneryRound87Original Create(Transform parent)
    {
        var go=new GameObject("StoryWorld");go.transform.SetParent(parent,false);
        var s=go.AddComponent<PortalStorySceneryRound87Original>();s.Build();return s;
    }
    Transform Group(string name){var t=new GameObject(name).transform;t.SetParent(transform,false);return t;}
    void Build()
    {
        cinema=Group("MovieMemory");history=Group("TsinghuaHistory");
        historical=HistoricalCampusSceneryRound87Original.Create(history);memory=SuzumeMemorySceneryRound87Original.Create(cinema);
        var caption=GameObject.CreatePrimitive(PrimitiveType.Quad);caption.name="StoryBridgeCaption";caption.transform.SetParent(transform,false);
        caption.transform.localPosition=new Vector3(0,1.12f,-1.8f);caption.transform.localScale=new Vector3(-1.95f,.343f,1);
        if(Application.isPlaying)Destroy(caption.GetComponent<Collider>());else DestroyImmediate(caption.GetComponent<Collider>());
        bridgeMaterial=new Material(Shader.Find("Suzume/StoryBridgeCaption"));bridgeCaption=caption.GetComponent<Renderer>();bridgeCaption.sharedMaterial=bridgeMaterial;caption.SetActive(false);
        SetChapter(PortalStoryLine.Suzume,1,0);
    }
    public void SetChapter(PortalStoryLine line,int chapter,float elapsed)
    {
        bool isHistory=line==PortalStoryLine.TsinghuaHistory;
        cinema.gameObject.SetActive(!isHistory);history.gameObject.SetActive(isHistory);
        if(isHistory)historical.SetChapter(chapter,elapsed);else memory.SetChapter(chapter,elapsed);
    }
    public void SetTransition(PortalStoryLine line,int from,float fromTime,float progress,bool active)
    {
        Color color=line==PortalStoryLine.TsinghuaHistory?new Color(.095f,.14f,.17f):new Color(.035f,.055f,.105f);
        float veil=active?PortalStoryTransition.VeilAt(progress):0;
        historical.SetVeil(veil,color);memory.SetVeil(veil,color);
        bridgeCaption.gameObject.SetActive(active);
        if(!active)return;
        if(line==PortalStoryLine.Suzume)memory.BlendPose(from,fromTime,from+1,progress);
        string key=(line==PortalStoryLine.Suzume?"suzume":"history")+"_bridge"+from;
        if(bridgeKey!=key){bridgeKey=key;bridgeMaterial.mainTexture=Resources.Load<Texture2D>("Story/"+key);}
        bridgeMaterial.SetFloat("_Opacity",PortalStoryTransition.CaptionAt(progress));
    }
    public void ApplyPortal(PortalManager portal)
    {
        float u=Mathf.Max(.005f,portal.portalHeight/PortalConfig.BaseDoorHeight);
        float w=portal.portalWidth>0?portal.portalWidth/PortalConfig.BaseDoorWidth:u;
        transform.localScale=new Vector3(u/w,1,1);lastPortal=portal;
        historical.ApplyPortal(portal);memory.ApplyPortal(portal);
        bridgeMaterial.SetFloat("_StencilComp",3);bridgeMaterial.SetFloat("_UseClipPlane",1);bridgeMaterial.SetVector("_ClipPlane",portal.ComputeWorldClipPlane());
    }
    void OnDestroy(){if(bridgeMaterial!=null){if(Application.isPlaying)Destroy(bridgeMaterial);else DestroyImmediate(bridgeMaterial);}}
#if UNITY_EDITOR
    public void PreviewFull(){historical.ApplyPortal(lastPortal,true);memory.ApplyPortal(lastPortal,true);bridgeMaterial.SetFloat("_StencilComp",8);bridgeMaterial.SetFloat("_UseClipPlane",0);}
#endif
}

#endif
