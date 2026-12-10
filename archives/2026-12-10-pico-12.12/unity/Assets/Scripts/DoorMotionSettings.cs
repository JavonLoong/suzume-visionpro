using UnityEngine;
public static class DoorMotionSettings
{
    const string DirectionKey="SuzumePortal.MainDoor.Clockwise.V1";
    public const float Angle=100;
    public const float DurationSeconds=10;
    public static bool Clockwise=>false;
    public static string Direction=>Clockwise?"顺时针":"逆时针";
    public static void SetDirection(bool clockwise){PlayerPrefs.SetInt(DirectionKey,0);PlayerPrefs.Save();PicoDoorBleLink.Instance?.ClearDoorFeedback();}
    public static void Set(float ignoredAngle,bool clockwise)=>SetDirection(clockwise);
}
