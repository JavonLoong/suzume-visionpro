using System.Collections.Generic;
using UnityEngine;

// Cached per-world materials. Wind/time remains in the shader; unchanged settings need no CPU writes.
public sealed class PortalMaterialParameters : MonoBehaviour
{
    readonly List<Material> materials=new List<Material>();
    bool dirty=true,haveValues;bool stencil,clip;Vector4 plane;float light,atmosphere,wind;
    public int UpdateCount {get;private set;}
    public void Invalidate(){dirty=true;haveValues=false;}
    void OnTransformChildrenChanged(){Invalidate();}
    public void Apply(bool useStencil,Vector4 clipPlane,bool useClip,float brightness,float strength,float breeze)
    {
        if(dirty)
        {
            materials.Clear();var unique=new HashSet<Material>();
            foreach(var r in GetComponentsInChildren<Renderer>(true))
                if(r is MeshRenderer||r is SkinnedMeshRenderer)foreach(var m in r.sharedMaterials)if(m!=null&&unique.Add(m))materials.Add(m);
            dirty=false;
        }
        if(haveValues&&stencil==useStencil&&clip==useClip&&plane==clipPlane&&light==brightness&&atmosphere==strength&&wind==breeze)return;
        stencil=useStencil;clip=useClip;plane=clipPlane;light=brightness;atmosphere=strength;wind=breeze;haveValues=true;UpdateCount++;
        foreach(var m in materials)
        {
            if(m==null)continue;
            if(m.HasProperty("_StencilComp"))m.SetInt("_StencilComp",stencil?3:8);
            if(m.HasProperty("_ClipPlane"))m.SetVector("_ClipPlane",plane);
            if(m.HasProperty("_UseClipPlane"))m.SetFloat("_UseClipPlane",clip?1:0);
            if(m.HasProperty("_LightMultiplier"))m.SetFloat("_LightMultiplier",light);
            if(m.HasProperty("_AtmosphereIntensity"))m.SetFloat("_AtmosphereIntensity",atmosphere);
            if(m.HasProperty("_WindStrength"))m.SetFloat("_WindStrength",wind);
        }
    }
}
