using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;
using Unity.XR.PXR;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;

/// <summary>
/// 命令行入口：Unity.exe -executeMethod BuildPicoApk.Build
/// </summary>
public static class BuildPicoApk
{
    const string PackageId = "com.suzume.portal";
    const string ApkPath = "Builds/SuzumePortal-PICO.apk";

    public static void Build() { BuildVariant(false); }
    public static void BuildSeparateTrial() { RunWithRestoredIdentity(() => BuildVariant(true)); }
    public static void BuildDecember10() { RunWithRestoredIdentity(() => BuildVariant(true, true)); }
    public static void BuildDecember12() { RunWithRestoredIdentity(() => BuildVariant(true, false, true)); }
    public static void BuildFixed1212() { RunWithRestoredIdentity(() => BuildVariant(true, false, false, true)); }

    static void RunWithRestoredIdentity(Action action)
    {
        string id = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android);
        string name = PlayerSettings.productName;
        string version = PlayerSettings.bundleVersion;
        int versionCode = PlayerSettings.Android.bundleVersionCode;
        try
        {
            action();
        }
        finally
        {
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, id);
            PlayerSettings.productName = name;
            PlayerSettings.bundleVersion = version;
            PlayerSettings.Android.bundleVersionCode = versionCode;
            AssetDatabase.SaveAssets();
        }
    }

    static void ConfigureAndroidExternalTools()
    {
        string[] androidRoots =
        {
            Path.GetFullPath(Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines/AndroidPlayer")),
            Path.GetFullPath(Path.Combine(EditorApplication.applicationContentsPath, "../../PlaybackEngines/AndroidPlayer"))
        };

        string androidRoot = null;
        for (int i = 0; i < androidRoots.Length; i++)
        {
            if (Directory.Exists(androidRoots[i]))
            {
                androidRoot = androidRoots[i];
                break;
            }
        }

        if (!string.IsNullOrEmpty(androidRoot))
        {
            string sdk = Path.Combine(androidRoot, "SDK");
            if (Directory.Exists(sdk))
                UnityEditor.Android.AndroidExternalToolsSettings.sdkRootPath = sdk;

            string[] ndkCandidates =
            {
                Path.Combine(androidRoot, "NDK", "android-ndk-r23b"),
                Path.Combine(androidRoot, "NDK")
            };
            for (int i = 0; i < ndkCandidates.Length; i++)
            {
                if (Directory.Exists(ndkCandidates[i]))
                {
                    UnityEditor.Android.AndroidExternalToolsSettings.ndkRootPath = ndkCandidates[i];
                    break;
                }
            }
        }
        else
        {
            Debug.LogWarning("未找到 PlaybackEngines/AndroidPlayer，沿用 Unity 当前 SDK/NDK 路径。");
        }

        string jdk = ResolveJdkRoot(androidRoot);
        if (!string.IsNullOrEmpty(jdk) && Directory.Exists(jdk))
            UnityEditor.Android.AndroidExternalToolsSettings.jdkRootPath = jdk;

        Debug.Log(
            "Android External Tools: SDK=" + UnityEditor.Android.AndroidExternalToolsSettings.sdkRootPath +
            " NDK=" + UnityEditor.Android.AndroidExternalToolsSettings.ndkRootPath +
            " JDK=" + UnityEditor.Android.AndroidExternalToolsSettings.jdkRootPath);
    }

    static string ResolveJdkRoot(string androidRoot)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX) &&
            RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
        {
            string[] arm64Candidates =
            {
                "/opt/homebrew/opt/openjdk@11/libexec/openjdk.jdk/Contents/Home",
                "/opt/homebrew/opt/openjdk@17/libexec/openjdk.jdk/Contents/Home",
                Environment.GetEnvironmentVariable("JAVA_HOME")
            };
            for (int i = 0; i < arm64Candidates.Length; i++)
            {
                string candidate = arm64Candidates[i];
                if (!string.IsNullOrWhiteSpace(candidate) &&
                    Directory.Exists(candidate) &&
                    File.Exists(Path.Combine(candidate, "bin/javac")))
                {
                    return candidate;
                }
            }
        }

        if (!string.IsNullOrEmpty(androidRoot))
        {
            string bundledJdk = Path.Combine(androidRoot, "OpenJDK");
            if (Directory.Exists(bundledJdk))
                return bundledJdk;
        }

        return null;
    }

    static void BuildVariant(bool physicalTrial, bool december10 = false, bool december12 = false, bool fixed1212 = false)
    {
        Directory.CreateDirectory("Builds");

        ConfigureAndroidExternalTools();

        if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            Fail("无法切换到 Android 构建目标");

        PlayerSettings.companyName = "Suzume";
        PlayerSettings.productName = fixed1212 ? "12.12修复版" : december12 ? "12.12" : december10 ? "12.10" : physicalTrial ? "铃芽之旅·实体门联调" : "铃芽之旅·11.18版";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, fixed1212 ? "com.suzume.portal.fix1212" : december12 ? "com.suzume.portal.dec1212" : december10 ? "com.suzume.portal.dec1210" : physicalTrial ? "com.suzume.portal.bletrial" : PackageId);
        PlayerSettings.bundleVersion = fixed1212 ? "12.12.1" : december12 ? "12.12" : december10 ? "1.21.5" : "1.21.3";
        PlayerSettings.Android.bundleVersionCode = fixed1212 ? 1218 : december12 ? 1217 : december10 ? 78 : 76;
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel34;
        PlayerSettings.Android.optimizedFramePacing = false;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[]
        {
            GraphicsDeviceType.Vulkan
        });
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Minimal);
        PlayerSettings.stripEngineCode = true;
        PlayerSettings.preserveFramebufferAlpha = true;

        var compositionPlugin=AssetImporter.GetAtPath("Assets/Plugins/Android/arm64-v8a/libPortalPassthrough.so") as PluginImporter;
        if(compositionPlugin==null) Fail("Missing native composition plugin; run Native~/PortalPassthrough/build.ps1");
        compositionPlugin.SetCompatibleWithAnyPlatform(false);
        compositionPlugin.SetCompatibleWithPlatform(BuildTarget.Android,true);
        compositionPlugin.SetPlatformData(BuildTarget.Android,"CPU","ARM64");
        compositionPlugin.SaveAndReimport();

        EnableOpenXR();
        EnsurePicoSettings();
        EnsureMarkMaterial();
        PhysicalDoorOcclusionTrialCheck.EnsureMaterial();

        EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
        EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
        EditorUserBuildSettings.development = false;

        var options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/SuzumePortal.unity" },
            locationPathName = fixed1212 ? "Builds/SuzumePortal-12.12-Fixed.apk" : december12 ? "Builds/SuzumePortal-12.12.apk" : december10 ? "Builds/SuzumePortal-12.10.apk" : physicalTrial ? "Builds/SuzumePortal-PICO-PhysicalDoor-v1.21.3.apk" : ApkPath,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.CompressWithLz4 | (System.Environment.GetEnvironmentVariable("SUZUME_CLEAN_BUILD") == "1" ? BuildOptions.CleanBuildCache : BuildOptions.None)
        };

        var report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
            Fail("打包失败: " + report.summary.result + " 错误数 " + report.summary.totalErrors);

        Debug.Log("APK 已生成: " + Path.GetFullPath(options.locationPathName) + " 大小 " + report.summary.totalSize);
    }

    static void EnableOpenXR()
    {
        UnityEditor.XR.OpenXR.Features.FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
        var general = LoadOrCreateXrSettings();
        if (!general.HasSettingsForBuildTarget(BuildTargetGroup.Android))
            general.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
        if (!general.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
            general.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);

        var manager = general.SettingsForBuildTarget(BuildTargetGroup.Android).Manager;
        if (!XRPackageMetadataStore.AssignLoader(manager, "OpenXRLoader", BuildTargetGroup.Android))
            Debug.LogWarning("OpenXRLoader 可能已经启用，继续打包");

        var openXr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        if (openXr == null)
            Fail("找不到 Android 的 OpenXR 设置");

        openXr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
        openXr.depthSubmissionMode = OpenXRSettings.DepthSubmissionMode.Depth24Bit;
        // Depth24Bit submission (XR_KHR_composition_layer_depth) requires preserving the depth buffer.
        openXr.optimizeBufferDiscards = false;
        EnablePicoFeatures(openXr);
        if(openXr.GetFeature<PortalCompositionFeature>()==null || !openXr.GetFeature<PortalCompositionFeature>().enabled)
            Fail("Final composition diagnostics feature was not enabled");

        EditorUtility.SetDirty(openXr);
        EditorUtility.SetDirty(manager);
        AssetDatabase.SaveAssets();
    }

    static void EnsurePicoSettings()
    {
        if (!EditorBuildSettings.TryGetConfigObject("Unity.XR.PXR.Settings", out PXR_Settings settings) || settings == null)
        {
            settings = AssetDatabase.LoadAssetAtPath<PXR_Settings>("Assets/XR/PXR_Settings.asset");
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PXR_Settings>();
                AssetDatabase.CreateAsset(settings, "Assets/XR/PXR_Settings.asset");
            }
            EditorBuildSettings.AddConfigObject("Unity.XR.PXR.Settings", settings, true);
        }

        if (settings.stereoRenderingModeAndroid != PXR_Settings.StereoRenderingModeAndroid.Multiview)
        {
            settings.stereoRenderingModeAndroid = PXR_Settings.StereoRenderingModeAndroid.Multiview;
            EditorUtility.SetDirty(settings);
        }
        // Depth24Bit submission requires preserving the depth buffer on Vulkan tile GPUs.
        if (settings.optimizeBufferDiscards)
        {
            settings.optimizeBufferDiscards = false;
            EditorUtility.SetDirty(settings);
        }

#if PICO_OPENXR_SDK
        var picoProject = Unity.XR.OpenXR.Features.PICOSupport.PXR_OpenXRProjectSetting.GetProjectConfig();
        if (picoProject != null)
        {
            picoProject.displayFrequency = Unity.XR.OpenXR.Features.PICOSupport.SystemDisplayFrequency.RefreshRate90;
            picoProject.foveationEnable = true;
            picoProject.foveatedRenderingMode = FoveationFeature.FoveatedRenderingMode.FixedFoveatedRendering;
            picoProject.foveatedRenderingLevel = FoveationFeature.FoveatedRenderingLevel.Medium;
            EditorUtility.SetDirty(picoProject);
        }
#endif

        AssetDatabase.SaveAssets();
    }

    static void EnsureMarkMaterial()
    {
        var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/MarkLabel.shader");
        if (shader == null)
            Fail("找不到标点着色器");
        const string path = "Assets/Resources/DoorMark/MarkLabel.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader) { name = "MarkLabel" };
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader != shader)
        {
            mat.shader = shader;
            EditorUtility.SetDirty(mat);
        }
        AssetDatabase.SaveAssets();
    }

    static XRGeneralSettingsPerBuildTarget LoadOrCreateXrSettings()
    {
        var guids = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget");
        XRGeneralSettingsPerBuildTarget general = null;
        if (guids.Length > 0)
            general = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(AssetDatabase.GUIDToAssetPath(guids[0]));
        if (general == null)
        {
            general = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(general, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
        }
        EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, general, true);
        return general;
    }

    static void EnablePicoFeatures(OpenXRSettings openXr)
    {
        string[] ids =
        {
            PortalCompositionFeature.featureId,
            DoorExposurePoseFeature.featureId,
            "com.unity.openxr.feature.pico",
            "com.pico.openxr.feature.spatialanchor",
            "com.pico.openxr.feature.passthrough",
            "com.unity.openxr.pico.features",
            "com.pico.openxr.feature.refreshrate",
            "com.pico.openxr.feature.foveation",
            "com.unity.openxr.feature.input.PICO4Ultratouch",
            "com.unity.openxr.feature.input.PICO4touch"
        };
        foreach (var feature in openXr.GetFeatures())
        {
            var id = feature.GetType().GetField("featureId", BindingFlags.Public | BindingFlags.Static);
            var value = id?.GetValue(null) as string;
            if (value == null) continue;
            for (int i = 0; i < ids.Length; i++)
            {
                if (value == ids[i])
                    feature.enabled = true;
            }
#if PICO_OPENXR_SDK
            if(feature is Unity.XR.OpenXR.Features.PICOSupport.PICOSpatialMesh)
                feature.enabled=false;
#endif
        }
    }

    static void Fail(string message)
    {
        Debug.LogError(message);
        // Let batchmode report the exception after caller finally blocks restore
        // the formal app identity. Exiting here left the project in trial mode.
        throw new System.Exception(message);
    }
}
