using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;

public static class StoryRound95Audit
{
    [Serializable] public class Item { public string path,mesh,shader,material;public int vertices,triangles,submeshes;public bool propertyBlock,instancing,active;public float cutout,vertexColor,groundKind,worldUV,foliage; }
    [Serializable] public class Tex { public string path,name,format,androidFormat;public int width,height,mips;public long editorMemoryBytes;public bool readable,androidOverride; }
    [Serializable] public class State { public string line;public int chapter,renderers,triangles,uniqueMaterials,uniqueMeshes;public bool transition; }
    [Serializable] public class Report { public bool structuralOnly=true,headsetTested=false,gpuFramesRendered=false,drawCallsMeasured=false;public List<Item> items=new List<Item>();public List<Tex> textures=new List<Tex>();public List<State> states=new List<State>(); }
    static string PathOf(Transform t,Transform root){string p=t.name;while(t.parent!=null&&t!=root){t=t.parent;p=t.name+"/"+p;}return p;}
    static bool Active(Transform t,Transform root){while(t!=null){if(!t.gameObject.activeSelf)return false;if(t==root)return true;t=t.parent;}return false;}
    static float Get(Material m,string n)=>m!=null&&m.HasProperty(n)?m.GetFloat(n):0;
    public static void Run()
    {
        string output=Environment.GetEnvironmentVariable("SUZUME_ROUND95_OUTPUT");Directory.CreateDirectory(output);
        var report=new Report();var host=new GameObject("Round95InactiveRoot");host.SetActive(false);
        try
        {
            var portal=host.AddComponent<PortalManager>();portal.portalHeight=.12f;portal.portalWidth=.05f;
            portal.adjustedOpening=new[]{new Vector3(-.025f,.12f,.001f),new Vector3(.025f,.12f,.002f),new Vector3(.025f,0,.003f),new Vector3(-.025f,0,.001f)};
            var story=PortalStoryScenery.Create(host.transform);story.ApplyPortal(portal);
            var renderers=story.GetComponentsInChildren<Renderer>(true);var textures=new HashSet<Texture>();
            foreach(var r in renderers)
            {
                var filter=r.GetComponent<MeshFilter>();var mesh=filter==null?null:filter.sharedMesh;int indices=0;
                if(mesh!=null)for(int j=0;j<mesh.subMeshCount;j++)if(mesh.GetTopology(j)==MeshTopology.Triangles)indices+=(int)mesh.GetIndexCount(j);
                var m=r.sharedMaterial;
                report.items.Add(new Item{path=PathOf(r.transform,story.transform),mesh=mesh==null?"":mesh.name,vertices=mesh==null?0:mesh.vertexCount,triangles=indices/3,submeshes=mesh==null?0:mesh.subMeshCount,shader=m==null?"":m.shader.name,material=m==null?"":m.name,propertyBlock=r.HasPropertyBlock(),instancing=m!=null&&m.enableInstancing,active=Active(r.transform,story.transform),cutout=Get(m,"_Cutout"),vertexColor=Get(m,"_VertexColor"),groundKind=Get(m,"_GroundKind"),worldUV=Get(m,"_WorldUV"),foliage=Get(m,"_Foliage")});
                foreach(var mat in r.sharedMaterials)if(mat!=null)foreach(var n in mat.GetTexturePropertyNames()){var tex=mat.GetTexture(n);if(tex!=null)textures.Add(tex);}
            }
            for(int line=0;line<2;line++)for(int chapter=1;chapter<=4;chapter++)for(int tr=0;tr<2;tr++)
            {
                story.SetChapter((PortalStoryLine)line,chapter,5);story.SetTransition((PortalStoryLine)line,chapter,5,.5f,tr==1);
                var s=new State{line=((PortalStoryLine)line).ToString(),chapter=chapter,transition=tr==1};var mats=new HashSet<Material>();var meshes=new HashSet<Mesh>();
                for(int i=0;i<renderers.Length;i++)if(renderers[i].enabled&&Active(renderers[i].transform,story.transform)){s.renderers++;s.triangles+=report.items[i].triangles;foreach(var m in renderers[i].sharedMaterials)if(m!=null){mats.Add(m);foreach(var n in m.GetTexturePropertyNames()){var t=m.GetTexture(n);if(t!=null)textures.Add(t);}}var f=renderers[i].GetComponent<MeshFilter>();if(f!=null)meshes.Add(f.sharedMesh);}
                s.uniqueMaterials=mats.Count;s.uniqueMeshes=meshes.Count;report.states.Add(s);
            }
            foreach(var t in textures)
            {
                string path=AssetDatabase.GetAssetPath(t);var importer=AssetImporter.GetAtPath(path) as TextureImporter;var setting=importer==null?null:importer.GetPlatformTextureSettings("Android");var tex=t as Texture2D;
                report.textures.Add(new Tex{path=path,name=t.name,width=t.width,height=t.height,mips=t.mipmapCount,editorMemoryBytes=Profiler.GetRuntimeMemorySizeLong(t),format=tex==null?t.GetType().Name:tex.format.ToString(),readable=tex!=null&&tex.isReadable,androidOverride=setting!=null&&setting.overridden,androidFormat=setting==null?"":setting.format.ToString()});
            }
            File.WriteAllText(System.IO.Path.Combine(output,"场景结构开销.json"),JsonUtility.ToJson(report,true));Debug.Log("[Round95] INVENTORY renderers="+report.items.Count+" textures="+report.textures.Count);
        }
        finally{UnityEngine.Object.DestroyImmediate(host);}
    }
}
