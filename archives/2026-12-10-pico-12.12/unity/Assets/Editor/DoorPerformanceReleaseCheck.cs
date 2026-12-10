using System.IO;
public static class DoorPerformanceReleaseCheck
{
    public static void Run()
    {
        string original=Directory.GetCurrentDirectory();
        try
        {
            Directory.SetCurrentDirectory("D:/Codex输出/铃芽之旅/项目工程/suzume-scene-prep/picounity");
            DoorAdjustmentTrialCheck.Run();
        }
        finally { Directory.SetCurrentDirectory(original); }
        BuildPicoApk.Build();
    }
}
