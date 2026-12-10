using System;
using System.IO;
using UnityEngine;

public static class DoorLeafRound15Check
{
    public static void Run()
    {
        string root=Environment.GetEnvironmentVariable("SUZUME_LEAF_RUNTIME_OUTPUT");
        DoorLeafRuntimeParityCheck.Run();
        DoorLeafCameraPipelineCheck.Run();
        File.Copy(Path.Combine(root,"Unity实际门板通道.json"),Path.Combine(root,"Unity实际门板通道_加速后第一次.json"),true);
        DoorLeafCameraPipelineCheck.Run();
        File.Copy(Path.Combine(root,"Unity实际门板通道.json"),Path.Combine(root,"Unity实际门板通道_加速后第二次.json"),true);
        DoorAngleEvidenceCheck.RunRegression();
        Debug.Log("[DoorLeafRound15] COMPLETE numerical + two production pipeline replays + existing regression; no headset installation");
    }
}
