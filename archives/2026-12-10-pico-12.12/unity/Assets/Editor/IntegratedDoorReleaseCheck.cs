using System;
using System.IO;
using UnityEngine;
public static class IntegratedDoorReleaseCheck
{
    public static void Run()
    {
        string previous=Directory.GetCurrentDirectory();
        try
        {
            Directory.SetCurrentDirectory("D:/Codex输出/铃芽之旅/项目工程/suzume-scene-prep/picounity");
            DoorVisionTrialCheck.Run();
            PhysicalApertureTrialCheck.Run();
        }
        finally{Directory.SetCurrentDirectory(previous);}
        Debug.Log("[IntegratedDoorReleaseCheck] geometry and portal regression passed; building trial, hardware unverified.");
        BuildPicoApk.BuildSeparateTrial();
    }
}
