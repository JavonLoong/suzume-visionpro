using UnityEditor;
using UnityEngine;

public sealed class HistoryAssetImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if(!assetPath.StartsWith("Assets/Resources/HistoryRemaster/")&&!assetPath.StartsWith("Assets/Resources/StoryRemaster/"))return;
        var t=(TextureImporter)assetImporter;t.textureType=TextureImporterType.Default;t.sRGBTexture=true;t.isReadable=false;t.mipmapEnabled=true;t.filterMode=FilterMode.Trilinear;t.anisoLevel=8;t.wrapMode=TextureWrapMode.Clamp;t.alphaIsTransparency=assetPath.Contains("foliage");t.maxTextureSize=assetPath.Contains("Gate_baked")?4096:2048;
        var android=t.GetPlatformTextureSettings("Android");android.overridden=true;android.maxTextureSize=t.maxTextureSize;android.format=TextureImporterFormat.ASTC_6x6;t.SetPlatformTextureSettings(android);
    }
    void OnPreprocessModel()
    {
        if(!assetPath.StartsWith("Assets/Resources/HistoryRemaster/")&&!assetPath.StartsWith("Assets/Resources/StoryRemaster/"))return;
        var m=(ModelImporter)assetImporter;m.globalScale=1;m.useFileScale=false;m.importAnimation=false;m.importCameras=false;m.importLights=false;m.isReadable=false;m.importNormals=ModelImporterNormals.Import;m.importTangents=ModelImporterTangents.CalculateMikk;m.materialImportMode=ModelImporterMaterialImportMode.None;m.meshCompression=ModelImporterMeshCompression.Off;
    }
}
