using System;
using System.IO;

// Exercises the actual production implementation. No alternate solver is timed.
public static class DoorPanelSolverRound23Check
{
    public static void RunAll()
    {
        DoorPanelKernelRound19Check.Run();
        string input=Environment.GetEnvironmentVariable("SUZUME_ROUND18_OUTPUT");
        string output=Environment.GetEnvironmentVariable("SUZUME_ROUND19_OUTPUT");
        if(string.IsNullOrEmpty(input)||string.IsNullOrEmpty(output))throw new Exception("fixture/output paths required");
        string data=Path.Combine(output,"运行参考");Directory.CreateDirectory(data);
        foreach(string name in new[]{"全量精修回放.json","panel_reference.bytes"})
            File.Copy(Path.Combine(input,"运行参考",name),Path.Combine(data,name),true);
        try{Environment.SetEnvironmentVariable("SUZUME_ROUND18_OUTPUT",output);DoorPanelRuntimeCheck.Full();}
        finally{Environment.SetEnvironmentVariable("SUZUME_ROUND18_OUTPUT",input);}
    }
}
