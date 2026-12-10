using UnityEngine;
// Compatibility placeholder: old installer extras never restore a motor baseline.
public sealed class ConfirmedDoorBaselineImport : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        using(var u=new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using(var a=u.GetStatic<AndroidJavaObject>("currentActivity"))
        using(var i=a.Call<AndroidJavaObject>("getIntent"))
            foreach(var key in new[]{"com.suzume.IMPORT_CONFIRMED_BASELINE","com.suzume.CONFIRMED_CLOSED","com.suzume.CONFIRMED_MODE","com.suzume.CONFIRMED_BOARD"})i.Call("removeExtra",key);
#endif
    }
}
