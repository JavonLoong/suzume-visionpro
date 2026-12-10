using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class StoryRound87Check
{
    [Serializable] public class Timing { public string name;public double[] originalMs=new double[6],candidateMs=new double[6];public long originalAllocated,candidateAllocated; }
    [Serializable] public class Report { public int scenePairs,states,transforms,renderers,materials,meshes,meshValues,propertyComparisons,cacheChecks;public bool headsetTested=false,gpuFramesRendered=false;public List<Timing> timings=new List<Timing>(); }
    static Report report;
    static void Need(bool ok,string why){if(!ok)throw new Exception(why);}
    static void Same<T>(T a,T b,string why){if(!EqualityComparer<T>.Default.Equals(a,b))throw new Exception(why+" : "+a+" / "+b);}
    static void ArraySame<T>(T[] a,T[] b,string why){Same(a.Length,b.Length,why+" count");for(int i=0;i<a.Length;i++){Same(a[i],b[i],why+" "+i);report.meshValues++;}}
    sealed class MatPair { public Material a,b;public string[] names;public ShaderUtil.ShaderPropertyType[] types; }
    sealed class World : IDisposable
    {
        public GameObject host;public PortalManager portal;public PortalStorySceneryRound87Original a;public PortalStorySceneryRound87Candidate b;
        Transform[] ta,tb;Renderer[] ra,rb;readonly List<MatPair> pairs=new List<MatPair>();
        public World()
        {
            host=new GameObject("Round87InactiveRoot");host.SetActive(false);portal=host.AddComponent<PortalManager>();
            portal.portalHeight=.12f;portal.portalWidth=.05f;portal.adjustedOpening=new[]{new Vector3(-.025f,.12f,.001f),new Vector3(.025f,.12f,.002f),new Vector3(.025f,0,.003f),new Vector3(-.025f,0,.001f)};
            a=PortalStorySceneryRound87Original.Create(host.transform);b=PortalStorySceneryRound87Candidate.Create(host.transform);
            ta=a.GetComponentsInChildren<Transform>(true);tb=b.GetComponentsInChildren<Transform>(true);Same(ta.Length,tb.Length,"transform count");
            ra=a.GetComponentsInChildren<Renderer>(true);rb=b.GetComponentsInChildren<Renderer>(true);Same(ra.Length,rb.Length,"renderer count");
            var ma=a.GetComponentsInChildren<MeshFilter>(true);var mb=b.GetComponentsInChildren<MeshFilter>(true);Same(ma.Length,mb.Length,"mesh count");
            for(int i=0;i<ma.Length;i++)
            {
                var x=ma[i].sharedMesh;var y=mb[i].sharedMesh;Same(x.name,y.name,"mesh name");Same(x.vertexCount,y.vertexCount,"vertices");Same(x.bounds,y.bounds,"mesh bounds");
                // Imported meshes are shared verbatim; compare generated mesh data fully.
                if(x!=y){ArraySame(x.vertices,y.vertices,"mesh vertices");ArraySame(x.normals,y.normals,"mesh normals");ArraySame(x.tangents,y.tangents,"mesh tangents");ArraySame(x.uv,y.uv,"mesh UV");ArraySame(x.colors,y.colors,"mesh colors");Same(x.subMeshCount,y.subMeshCount,"submeshes");for(int j=0;j<x.subMeshCount;j++){Same(x.GetTopology(j),y.GetTopology(j),"topology");ArraySame(x.GetIndices(j),y.GetIndices(j),"indices");}}report.meshes++;
            }
            var unique=new Dictionary<Material,Material>();
            for(int i=0;i<ra.Length;i++)
            {
                var xa=ra[i].sharedMaterials;var xb=rb[i].sharedMaterials;Same(xa.Length,xb.Length,"material slots");
                for(int j=0;j<xa.Length;j++){if(unique.TryGetValue(xa[j],out var value))Same(value,xb[j],"material sharing");else unique.Add(xa[j],xb[j]);}
                var ba=new MaterialPropertyBlock();var bb=new MaterialPropertyBlock();ra[i].GetPropertyBlock(ba);rb[i].GetPropertyBlock(bb);Same(ba.isEmpty,bb.isEmpty,"property block");Same(ba.GetFloat("_Distant"),bb.GetFloat("_Distant"),"distant override");
            }
            foreach(var m in unique)
            {
                Same(m.Key.shader,m.Value.shader,"shader");Same(m.Key.name,m.Value.name,"material name");int count=ShaderUtil.GetPropertyCount(m.Key.shader);var pair=new MatPair{a=m.Key,b=m.Value,names=new string[count],types=new ShaderUtil.ShaderPropertyType[count]};
                for(int i=0;i<count;i++){pair.names[i]=ShaderUtil.GetPropertyName(m.Key.shader,i);pair.types[i]=ShaderUtil.GetPropertyType(m.Key.shader,i);}pairs.Add(pair);
            }
            report.scenePairs++;report.transforms+=ta.Length;report.renderers+=ra.Length;report.materials+=pairs.Count;
        }
        public void Check(string label)
        {
            for(int i=0;i<ta.Length;i++){Same(ta[i].name,tb[i].name,label+" name");Same(ta[i].localPosition,tb[i].localPosition,label+" position");Same(ta[i].localRotation,tb[i].localRotation,label+" rotation");Same(ta[i].localScale,tb[i].localScale,label+" scale");Same(ta[i].gameObject.activeSelf,tb[i].gameObject.activeSelf,label+" active");if(i>0)Same(ta[i].GetSiblingIndex(),tb[i].GetSiblingIndex(),label+" sibling");}
            for(int i=0;i<ra.Length;i++){Same(ra[i].enabled,rb[i].enabled,label+" enabled");Same(ra[i].shadowCastingMode,rb[i].shadowCastingMode,label+" shadow");Same(ra[i].receiveShadows,rb[i].receiveShadows,label+" receive");}
            foreach(var p in pairs)
            {
                Same(p.a.renderQueue,p.b.renderQueue,label+" queue");Same(p.a.enableInstancing,p.b.enableInstancing,label+" instancing");ArraySame(p.a.shaderKeywords,p.b.shaderKeywords,label+" keywords");
                for(int i=0;i<p.names.Length;i++)
                {
                    string n=p.names[i],why=label+" "+p.a.name+" "+n;
                    switch(p.types[i])
                    {
                        case ShaderUtil.ShaderPropertyType.Color:Same(p.a.GetColor(n),p.b.GetColor(n),why);break;
                        case ShaderUtil.ShaderPropertyType.Vector:Same(p.a.GetVector(n),p.b.GetVector(n),why);break;
                        case ShaderUtil.ShaderPropertyType.TexEnv:Same(p.a.GetTexture(n),p.b.GetTexture(n),why);Same(p.a.GetTextureOffset(n),p.b.GetTextureOffset(n),why);Same(p.a.GetTextureScale(n),p.b.GetTextureScale(n),why);break;
                        default:Same(p.a.GetFloat(n),p.b.GetFloat(n),why);break;
                    }report.propertyComparisons++;
                }
                // Runtime uniforms may be declared outside the shader Properties block.
                foreach(string n in new[]{"_Night","_Season","_StoryTime","_StencilComp","_UseClipPlane","_StoryVeil","_Opacity"}){if(!p.a.HasProperty(n))continue;Same(p.a.GetFloat(n),p.b.GetFloat(n),label+" uniform "+n);report.propertyComparisons++;}
                Same(p.a.GetVector("_ClipPlane"),p.b.GetVector("_ClipPlane"),label+" clip");if(p.a.HasProperty("_StoryVeilColor"))Same(p.a.GetColor("_StoryVeilColor"),p.b.GetColor("_StoryVeilColor"),label+" veil color");
            }report.states++;
        }
        public void Both(PortalStoryLine line,int chapter,float time,int from,float progress,bool active)
        {a.SetChapter(line,chapter,time);b.SetChapter(line,chapter,time);a.SetTransition(line,from,time,progress,active);b.SetTransition(line,from,time,progress,active);a.ApplyPortal(portal);b.ApplyPortal(portal);}
        public void Dispose(){UnityEngine.Object.DestroyImmediate(host);}
    }
    static void CacheChecks()
    {
        var s=new StoryMaterialStateRound87Candidate();void C(bool ok,string label){Need(ok,label);report.cacheChecks++;}
        C(s.Mood(0,0,0,3)==7,"initial mood");C(s.Mood(0,0,0,3)==0,"repeat mood");C(s.Mood(0,0,1,3)==4,"running time");C(s.Mood(.5f,0,1,3)==1,"night");C(s.Mood(.5f,1,1,3)==2,"season");C(s.Mood(.5f,1,1,4)==7,"new material count");
        var v=new Vector4(0,0,1,0);C(s.Portal(v,false,3),"initial plane");C(!s.Portal(v,false,3),"repeat plane");v.w=1e-8f;C(s.Portal(v,false,3),"tiny exact plane change");C(s.Portal(v,true,3),"full preview");C(s.Portal(v,false,3),"restore clipping");C(s.Portal(v,false,4),"new plane materials");
        C(s.Veil(0,Color.white,3),"initial veil");C(!s.Veil(0,Color.white,3),"repeat veil");var c=Color.white;c.a=.9f;C(s.Veil(0,c,3),"veil color");C(s.Veil(.2f,c,3),"veil amount");C(s.Veil(.2f,c,4),"new veil materials");C(s.Mood(float.NaN,1,1,4)!=0,"NaN first");C(s.Mood(float.NaN,1,1,4)!=0,"NaN is never suppressed");
    }
    static void Parity(World w)
    {
        w.Check("initial");
        for(int line=0;line<2;line++)for(int ch=1;ch<=4;ch++)for(int i=0;i<28;i++)
        {
            w.Both((PortalStoryLine)line,ch,i*.731f,ch,0,false);w.Check("running "+line+"/"+ch+"/"+i);
            if(i%7==0){w.Both((PortalStoryLine)line,ch,i*.731f,ch,0,false);w.Check("paused");}
        }
        for(int line=0;line<2;line++)for(int ch=1;ch<4;ch++)for(int i=0;i<=24;i++)
        {w.Both((PortalStoryLine)line,i<12?ch:ch+1,12.25f,ch,i/24f,true);w.Check("transition "+line+"/"+ch+"/"+i);}
        for(int i=0;i<48;i++)
        {
            w.portal.transform.localPosition=new Vector3(i*.001f,Mathf.Sin(i)*.013f,i%2==0?1e-8f:0);
            w.portal.transform.localRotation=Quaternion.Euler(i*.23f,i*2.1f,i*.31f);w.portal.transform.localScale=new Vector3(1+i*.005f,1,1+i*.007f);
            w.portal.portalHeight=.12f+i*.001f;w.portal.portalWidth=.05f+i*.0001f;w.portal.physicalOpeningOnly=i%2==0;
            w.portal.adjustedOpening=i%3==0?null:new[]{new Vector3(-.02f,.12f,0),new Vector3(.02f,.12f,i*1e-5f),new Vector3(.02f,0,0),new Vector3(-.02f,0,0)};
            w.Both((PortalStoryLine)(i%2),1+i%4,7,1,0,false);w.Check("moved opening "+i);
            w.a.PreviewFull();w.b.PreviewFull();w.Check("full preview");w.a.ApplyPortal(w.portal);w.b.ApplyPortal(w.portal);w.Check("restore portal");
        }
    }
    static void Step(World w,bool candidate,int i,int mode)
    {
        // Each timed block is one running/paused story, transition, or moving aperture.
        var line=(PortalStoryLine)(mode%2);int chapter=mode==2?2:mode==1?4:2;float elapsed=mode==1?3f:i*.013f;bool active=mode==2;float progress=(i%100)/99f;
        if(mode==3){w.portal.transform.localPosition=new Vector3(i*.00001f,0,0);w.portal.transform.localRotation=Quaternion.Euler(0,i*.0001f,0);}
        if(candidate){w.b.SetChapter(line,chapter,elapsed);w.b.SetTransition(line,1,elapsed,progress,active);w.b.ApplyPortal(w.portal);}
        else {w.a.SetChapter(line,chapter,elapsed);w.a.SetTransition(line,1,elapsed,progress,active);w.a.ApplyPortal(w.portal);}
    }
    static double Timed(World w,bool candidate,int mode,int count,out long allocated)
    {
        Step(w,candidate,0,mode);var watch=new System.Diagnostics.Stopwatch();long before=GC.GetAllocatedBytesForCurrentThread();watch.Start();for(int i=0;i<count;i++)Step(w,candidate,i,mode);watch.Stop();allocated=GC.GetAllocatedBytesForCurrentThread()-before;return watch.Elapsed.TotalMilliseconds/count;
    }
    public static void Run()
    {
        report=new Report();CacheChecks();UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,UnityEditor.SceneManagement.NewSceneMode.Single);
        using(var w=new World()){Parity(w);}
        using(var w=new World())
        {
            w.Both(PortalStoryLine.TsinghuaHistory,4,2,3,.5f,true);w.Check("recreated history");w.Both(PortalStoryLine.Suzume,2,3,1,.3f,true);w.Check("recreated memory");
            for(int mode=0;mode<4;mode++){var t=new Timing{name=new[]{"running memory","paused history","memory transition","moving aperture history"}[mode]};report.timings.Add(t);Timed(w,false,mode,1000,out _);Timed(w,true,mode,1000,out _);}
            for(int round=0;round<6;round++)for(int mode=0;mode<4;mode++)
            {
                var t=report.timings[mode];for(int order=0;order<2;order++){bool candidate=((round+order)%2)==1;double ms=Timed(w,candidate,mode,5000,out long bytes);if(candidate){t.candidateMs[round]=ms;t.candidateAllocated=Math.Max(t.candidateAllocated,bytes);}else{t.originalMs[round]=ms;t.originalAllocated=Math.Max(t.originalAllocated,bytes);}}
            }
        }
        string root=Environment.GetEnvironmentVariable("SUZUME_ROUND87_OUTPUT");File.WriteAllText(Path.Combine(root,"故事材质一致性与交替计时.json"),JsonUtility.ToJson(report,true));Debug.Log("[Round87] PASS states="+report.states+" properties="+report.propertyComparisons);
    }
}
