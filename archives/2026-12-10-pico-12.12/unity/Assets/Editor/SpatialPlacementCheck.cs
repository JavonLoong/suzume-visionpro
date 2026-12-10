using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;

public static class SpatialPlacementCheck
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    static readonly List<string> checks=new List<string>();
    static void Check(bool value,string text){if(!value)throw new Exception(text);checks.Add("PASS "+text);}
    static void Same(Vector3[] before,Vector3[] after,string text)
    {Check(before.Length==after.Length&&before.Select((point,index)=>Vector3.Distance(point,after[index])<.00001f).All(value=>value),text);}
    public static void Run(PortalSettingsPanel panel,DoorCornerMarker marker,PortalManager portal,Camera camera)
    {
        checks.Clear();
        foreach(float eyeHeight in new[]{.55f,1.6f})
        foreach(float pitch in new[]{-25f,0f,35f})
        {
            var gaze=new Ray(new Vector3(.2f,eyeHeight,.4f),Quaternion.Euler(pitch,127,0)*Vector3.forward);
            Check(DoorFrameAdjustment.TryCreate(gaze,DoorLeafReference.Width,DoorLeafReference.Height,out var corners),"placement accepts tracked eye height "+eyeHeight+" pitch "+pitch);
            var centre=(corners[0]+corners[1]+corners[2]+corners[3])*.25f;
            Check(Vector3.Distance(centre,gaze.origin+gaze.direction*.65f)<.00001f,"new placement is centred in current gaze, not at saved height");
        }
        var cameraPosition=camera.transform.position;var cameraRotation=camera.transform.rotation;
        var ray=new Ray(cameraPosition,camera.transform.forward);
        Check(marker.IsBrowsing,"starts from a locked landscape");
        Check(panel.Dispatch("adjustFrame",ray),"locked model can enter adjustment");
        var original=portal.GetWorldCorners();
        Check(panel.Dispatch("toolFollow",ray)&&marker.FollowsView&&!panel.IsOpen,"explicit follow mode hides panel");
        camera.transform.position+=new Vector3(.15f,.08f,-.09f);
        Check(marker.UpdateViewFollowing(camera.transform),"follow responds to head translation");
        Same(original.Select(point=>point+new Vector3(.15f,.08f,-.09f)).ToArray(),portal.GetWorldCorners(),"whole model translates with head only in follow mode");
        camera.transform.rotation=Quaternion.AngleAxis(60,Vector3.up)*cameraRotation;
        Check(marker.UpdateViewFollowing(camera.transform),"follow responds to turning head");
        DoorQuadPlacement.TryFit(portal.GetWorldCorners(),out var fit);
        Check(Vector3.Dot(fit.rotation*Vector3.up,Vector3.up)>.999f,"landscape stays upright while following gaze");
        Check(panel.Dispatch("freezeView",ray)&&!marker.FollowsView&&panel.AdjustmentTool==0,"freeze keeps placement for fine adjustment");
        var frozen=portal.GetWorldCorners();camera.transform.position+=Vector3.one*.2f;
        camera.transform.rotation=Quaternion.Euler(10,190,0);
        Check(!marker.UpdateViewFollowing(camera.transform),"frozen placement ignores head movement");
        portal.UpdatePortalState();Same(frozen,portal.GetWorldCorners(),"frozen world corners remain unchanged");
        Check(panel.Dispatch("toolFollow",ray),"follow can be reentered");
        Check(panel.Dispatch("undoFrame",ray)&&!marker.FollowsView,"undo exits follow instead of being overwritten next frame");
        Same(frozen,portal.GetWorldCorners(),"undo restores follow start");
        var pending=new TaskCompletionSource<bool>();
        typeof(DoorCornerMarker).GetField("_prepareTask",Hidden).SetValue(marker,pending.Task);
        Check(panel.Dispatch("confirm",ray)&&marker.IsBrowsing&&!marker.IsBusy,"lock completes immediately even when anchor startup never returns");
        var locked=portal.GetWorldCorners();
        for(int sample=0;sample<30;sample++)
        {
            var position=portal.portalPosition+new Vector3(Mathf.Sin(sample)*.035f,.012f,-.02f);
            var rotation=Quaternion.Euler(0,sample%4,0)*portal.portalRotation;
            typeof(DoorCornerMarker).GetMethod("ObserveAnchor",Hidden).Invoke(marker,new object[]{position,rotation});
            portal.UpdatePortalState();
        }
        Same(locked,portal.GetWorldCorners(),"late anchor corrections never move the locked model");
        Check(marker.AnchorPositionDifferenceMm>10,"anchor disagreement is recorded independently of fixed geometry");
        var allParts=portal.transform.GetComponentsInChildren<Transform>(true);
        var positions=allParts.Select(part=>part.position).ToArray();
        foreach(float angle in new[]{90f,180f,270f})
        {
            camera.transform.SetPositionAndRotation(cameraPosition+new Vector3(angle/300,.1f,-.2f),Quaternion.Euler(12,angle,0));
            marker.UpdateViewFollowing(camera.transform);portal.UpdatePortalState();
            Same(locked,portal.GetWorldCorners(),"locked door corners independent of head at "+angle);
            Same(positions,allParts.Select(part=>part.position).ToArray(),"entire locked landscape stays in world at "+angle);
        }
        Check(panel.Back()&&panel.IsOpen,"settings remain reachable while provider is pending");
        Check(panel.Back()&&!panel.IsOpen,"B returns from settings without waiting for anchor");
        Check(panel.Dispatch("adjustFrame",ray),"back-side adjustment still works");
        var beforeMove=portal.portalPosition;Check(panel.Dispatch("moveRight",ray),"right movement works from back side");
        Check(Vector3.Dot((portal.portalPosition-beforeMove).normalized,camera.transform.right)>.99f,"right means current viewer right, including behind the model");
        Check(panel.Dispatch("moveUp",ray)&&panel.Dispatch("moveLeft",ray)&&panel.Dispatch("moveDown",ray),"all four explicit movement buttons work");
        Check(panel.Dispatch("cancelFrame",ray),"cancel exits adjustment");
        Same(locked,portal.GetWorldCorners(),"cancel restores last locked world pose");
        pending.SetResult(true);
        camera.transform.SetPositionAndRotation(cameraPosition,cameraRotation);
        string outDir=Environment.GetEnvironmentVariable("SUZUME_CHECK_OUTPUT");
        if(string.IsNullOrEmpty(outDir))outDir="Builds/spatial-placement-check";
        Directory.CreateDirectory(outDir);
        File.WriteAllLines(Path.Combine(outDir,"空间固定与视线跟随检查.txt"),checks);
        Debug.Log("[SpatialPlacementCheck] PASS "+checks.Count);
    }
}
