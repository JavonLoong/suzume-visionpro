using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class PrintedLandscapeImport
{
    public static void Release()
    {
        ImportAndCheck();BuildPicoApk.BuildDecember12();
    }
    public static void ImportAndCheck()
    {
        Run();ModelPlacementPreviewCheck.Run();
    }
    public static void Run()
    {
        const string folder="Assets/Resources/PrintedLandscape";
        Directory.CreateDirectory(folder);AssetDatabase.Refresh();
        var root=new GameObject("PrintedLandscape");
        var shader=Shader.Find("Suzume/PrintedLandscape");
        if(shader==null)throw new System.Exception("Landscape shader missing");
        using(var reader=new BinaryReader(File.OpenRead("D:/suzume-release-1212/landscape.meshbin")))
        {
            if(reader.ReadInt32()!=1212)throw new System.Exception("Invalid landscape file");
            int count=reader.ReadInt32();
            for(int part=0;part<count;part++)
            {
                string name=Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32()));
                var color=new Color(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                int vertexCount=reader.ReadInt32(),indexCount=reader.ReadInt32();
                var vertices=new Vector3[vertexCount];var indices=new int[indexCount];
                for(int index=0;index<vertexCount;index++)vertices[index]=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                for(int index=0;index<indexCount;index++)indices[index]=reader.ReadInt32();
                var mesh=new Mesh{name=name,indexFormat=IndexFormat.UInt32};
                mesh.vertices=vertices;mesh.triangles=indices;mesh.RecalculateNormals();mesh.RecalculateBounds();
                string meshPath=folder+"/Part"+part+".asset";
                var savedMesh=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if(savedMesh==null)AssetDatabase.CreateAsset(mesh,meshPath);
                else{EditorUtility.CopySerialized(mesh,savedMesh);Object.DestroyImmediate(mesh);mesh=savedMesh;}
                var material=new Material(shader){name=name,color=color,enableInstancing=true};
                string materialPath=folder+"/Part"+part+".mat";
                var savedMaterial=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if(savedMaterial==null)AssetDatabase.CreateAsset(material,materialPath);
                else{EditorUtility.CopySerialized(material,savedMaterial);Object.DestroyImmediate(material);material=savedMaterial;}
                var child=new GameObject(name);child.transform.SetParent(root.transform,false);
                child.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=child.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
                renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            }
        }
        PrefabUtility.SaveAsPrefabAsset(root,folder+"/Assembly.prefab");
        Object.DestroyImmediate(root);AssetDatabase.SaveAssets();
        Debug.Log("[PrintedLandscapeImport] imported original ring, buildings, steel, trees and water");
    }
}
