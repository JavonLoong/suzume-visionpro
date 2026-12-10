using UnityEditor;
using UnityEngine;

public sealed class ScannedAssetImport : AssetPostprocessor
{
    void OnPreprocessModel()
    {
        if(!assetPath.StartsWith("Assets/Resources/ScannedAssets/"))return;
        var m=(ModelImporter)assetImporter;m.globalScale=1;m.useFileScale=false;m.importAnimation=false;m.importCameras=false;m.importLights=false;m.isReadable=false;
        m.importNormals=ModelImporterNormals.Import;m.importTangents=ModelImporterTangents.CalculateMikk;m.materialImportMode=ModelImporterMaterialImportMode.None;m.indexFormat=ModelImporterIndexFormat.UInt32;
    }
    void OnPreprocessTexture()
    {
        if(!assetPath.StartsWith("Assets/Resources/ScannedAssets/"))return;
        var t=(TextureImporter)assetImporter;t.textureType=TextureImporterType.Default;t.sRGBTexture=!assetPath.Contains("nor_gl")&&!assetPath.Contains("_arm_")&&!assetPath.Contains("_alpha_");
        t.mipmapEnabled=true;t.filterMode=FilterMode.Trilinear;t.anisoLevel=8;t.wrapMode=TextureWrapMode.Repeat;t.maxTextureSize=2048;t.isReadable=false;
        var a=t.GetPlatformTextureSettings("Android");a.overridden=true;a.format=TextureImporterFormat.ASTC_6x6;a.maxTextureSize=2048;t.SetPlatformTextureSettings(a);
    }
}
