using System;
using System.IO;
using UnityEngine;
using UnityEditor;
public static class DoorVideoTrialCheck
{
    public static void Build()
    {
        Run();
        string version=PlayerSettings.bundleVersion,id=PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android);int code=PlayerSettings.Android.bundleVersionCode;
        try
        {
            PlayerSettings.bundleVersion="1.17.4-video1";PlayerSettings.Android.bundleVersionCode=44;
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android,"com.suzume.portal.bletrial");
            var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/Scenes/SuzumePortal.unity"},target=BuildTarget.Android,targetGroup=BuildTargetGroup.Android,locationPathName="D:/pico-video-fix-20261203/SuzumePortal-PICO-video-test.apk",options=BuildOptions.CompressWithLz4});
            if(report.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded)throw new Exception("Video test APK build failed");
        }
        finally{PlayerSettings.bundleVersion=version;PlayerSettings.Android.bundleVersionCode=code;PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android,id);AssetDatabase.SaveAssets();}
    }
    public static void Run()
    {
        byte[] p={255,0,0,255,0,255,0,255,0,0,255,255,255,255,255,255};
        var same=PortalFrameVideo.Scale(p,2,2,2,2,false);
        for(int i=0;i<p.Length;i++)if(same[i]!=p[i])throw new Exception("RGBA resize changed identical source");
        var flipped=PortalFrameVideo.Scale(p,2,2,2,2,true);
        if(flipped[2]!=255||flipped[0]!=0||flipped[8]!=255||flipped[10]!=0)throw new Exception("bottom-up conversion failed");
        bool rejected=false;try{PortalFrameVideo.Scale(new byte[1],2,2,2,2,false);}catch(ArgumentException){rejected=true;}
        if(!rejected)throw new Exception("invalid source accepted");
        var go=new GameObject("RecorderDefaultsCheck");var r=go.AddComponent<DoorTestRecorder>();
        if(r.SaveDiagnosticPhotos||r.AttemptCompositorRecording)throw new Exception("photo or failed compositor recording unexpectedly enabled");
        var m=new DoorTestRecorder.Manifest();if(m.camera!="camera.mp4"||m.virtualView!="virtual.mp4"||m.schema!=2)throw new Exception("video manifest defaults wrong");
        UnityEngine.Object.DestroyImmediate(go);
        Directory.CreateDirectory("D:/pico-video-fix-20261203");
        File.WriteAllText("D:/pico-video-fix-20261203/unity-check.txt","PASS: default live MP4 channels, PNG opt-in, RGBA scaling, orientation, invalid input. Android codec/camera playback not tested on hardware.");
        Debug.Log("[DoorVideoTrialCheck] PASS");
    }
}
