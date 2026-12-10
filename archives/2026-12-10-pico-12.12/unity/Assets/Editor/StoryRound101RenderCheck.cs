using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Editor-only offscreen diagnostics. No scene/asset save, no runtime control paths.
public static class StoryRound101RenderCheck
{
    [Serializable] public class Row { public string line;public int chapter,leafRenderers,leafTriangles;public double[] fullMs=new double[6],withoutLeavesMs=new double[6];public string fullImage,withoutLeavesImage; }
    [Serializable] public class Report { public string device,api,colorSpace;public int width=1024,height=1024,repeat=20;public bool headsetTested=false,productionChanged=false,portalStencilEnabled=false;public string timingScope="Desktop Camera.Render plus synchronous1pixel readback; full-scene diagnostic, not PICO frame time or isolated GPU time";public List<Row> rows=new List<Row>(); }
    static void Need(bool b,string why){if(!b)throw new Exception(why);}
    static void Draw(Camera camera,Texture2D pixel){camera.Render();RenderTexture.active=camera.targetTexture;pixel.ReadPixels(new Rect(0,0,1,1),0,0,false);RenderTexture.active=null;}
    static double Time(Camera camera,Texture2D pixel){var w=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<20;i++)Draw(camera,pixel);return w.Elapsed.TotalMilliseconds/20;}
    static void Capture(Camera camera,string path)
    {
        camera.Render();RenderTexture.active=camera.targetTexture;var t=new Texture2D(1024,1024,TextureFormat.RGB24,false);
        try{t.ReadPixels(new Rect(0,0,1024,1024),0,0,false);File.WriteAllBytes(path,t.EncodeToPNG());}finally{RenderTexture.active=null;UnityEngine.Object.DestroyImmediate(t);}
    }
    public static void Run()
    {
        Need(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null,"Real desktop graphics device required for offscreen rendering");string output=Environment.GetEnvironmentVariable("SUZUME_ROUND101_OUTPUT");Directory.CreateDirectory(output);
        // Empty unsaved scene isolates this probe from application cameras and devices.
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var inactive=new GameObject("Round101InactiveConfig");inactive.SetActive(false);var portal=inactive.AddComponent<PortalManager>();portal.portalHeight=PortalConfig.BaseDoorHeight;portal.portalWidth=PortalConfig.BaseDoorWidth;
        var story=PortalStoryScenery.Create(inactive.transform);story.ApplyPortal(portal);story.PreviewFull();story.transform.SetParent(null,false);
        var cameraObject=new GameObject("Round101OffscreenCamera");var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=65;camera.aspect=1;camera.nearClipPlane=.03f;camera.farClipPlane=500;camera.allowHDR=false;camera.allowMSAA=false;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.10f,.14f,.18f);camera.transform.position=new Vector3(0,1.6f,3.2f);camera.transform.LookAt(new Vector3(0,1.2f,-5));
        var rt=new RenderTexture(1024,1024,24,RenderTextureFormat.ARGB32){antiAliasing=1};Need(rt.Create(),"offscreen render target");camera.targetTexture=rt;var pixel=new Texture2D(1,1,TextureFormat.RGB24,false);var report=new Report{device=SystemInfo.graphicsDeviceName,api=SystemInfo.graphicsDeviceVersion,colorSpace=QualitySettings.activeColorSpace.ToString()};
        try
        {
            foreach(var spec in new[]{new[]{1,1},new[]{1,2},new[]{1,4},new[]{0,1},new[]{0,4}})
            {
                var line=(PortalStoryLine)spec[0];int chapter=spec[1];story.SetChapter(line,chapter,5);story.SetTransition(line,chapter,5,0,false);story.PreviewFull();var leaves=new List<Renderer>();var row=new Row{line=line.ToString(),chapter=chapter};
                foreach(var r in story.GetComponentsInChildren<MeshRenderer>())
                {
                    var mf=r.GetComponent<MeshFilter>();if(!r.enabled||mf==null||mf.sharedMesh==null)continue;string name=Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(mf.sharedMesh));
                    if(name=="tree_small_02_1"||name=="island_tree_02_1"){leaves.Add(r);row.leafRenderers++;row.leafTriangles+=mf.sharedMesh.triangles.Length/3;}
                }
                Need(leaves.Count>0,"diagnostic leaf group "+line+"/"+chapter);string prefix=line+"_"+chapter;row.fullImage=prefix+"_原场景.png";row.withoutLeavesImage=prefix+"_仅诊断暂时隐藏叶片.png";Capture(camera,Path.Combine(output,row.fullImage));foreach(var leaf in leaves)leaf.enabled=false;Capture(camera,Path.Combine(output,row.withoutLeavesImage));foreach(var leaf in leaves)leaf.enabled=true;
                // Warm both states; only the measured renderer enable set changes.
                for(int k=0;k<10;k++)Draw(camera,pixel);foreach(var leaf in leaves)leaf.enabled=false;for(int k=0;k<10;k++)Draw(camera,pixel);
                for(int round=0;round<6;round++)
                {
                    for(int order=0;order<2;order++)
                    {
                        bool full=(round+order)%2==0;foreach(var leaf in leaves)leaf.enabled=full;for(int k=0;k<3;k++)Draw(camera,pixel);double ms=Time(camera,pixel);if(full)row.fullMs[round]=ms;else row.withoutLeavesMs[round]=ms;
                    }
                }
                foreach(var leaf in leaves)leaf.enabled=true;report.rows.Add(row);File.WriteAllText(Path.Combine(output,"离屏渲染与叶片负担.json"),JsonUtility.ToJson(report,true));Debug.Log("[Round101] RENDERED "+prefix+" leaf triangles="+row.leafTriangles);
            }
        }
        finally{camera.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(pixel);UnityEngine.Object.DestroyImmediate(cameraObject);UnityEngine.Object.DestroyImmediate(story.gameObject);UnityEngine.Object.DestroyImmediate(inactive);}
        Debug.Log("[Round101] OFFSCREEN AUDIT COMPLETE");
    }
}
