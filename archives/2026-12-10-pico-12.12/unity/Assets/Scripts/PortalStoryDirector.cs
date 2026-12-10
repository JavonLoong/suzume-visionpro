using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(2500)]
public sealed class PortalStoryDirector : MonoBehaviour
{
    public static PortalStoryDirector Instance {get;private set;}
    public readonly PortalStoryState Story=new PortalStoryState();
    public readonly PortalStoryTransition Transition=new PortalStoryTransition();
    public bool Transitioning=>Transition.Active;
    public bool Active=>Story.Active;
    public bool CanStart=>portal!=null&&DoorCornerMarker.Instance!=null&&DoorCornerMarker.Instance.IsBrowsing&&!portal.calibrationHidden;
    public bool ViewAvailable=>CanStart&&PhysicalDoorOcclusion.Instance!=null&&!PhysicalDoorOcclusion.Instance.FailClosed&&PhysicalDoorOcclusion.Instance.DoorAngle>12;
    public string Status=>!Active?(CanStart?"story_ready":"story_locate"):Story.Complete?"story_complete":Story.Paused?"story_paused":!ViewAvailable?"story_waitdoor":Transitioning?"story_transition":Story.CanAdvance?"story_action":"story_listen";
    PortalManager portal;PortalStoryScenery scenery;AudioSource narration,bridge;int shownChapter=-1;bool focused=true,paused,muted,narrationPending,bridgePending;
    float completedSeconds;
    float savedLight,savedAtmosphere;bool savedCharacter;bool hasSnapshot;
    readonly Dictionary<Transform,bool> originalWorldVisibility=new Dictionary<Transform,bool>();
    Transform seenWorld;
    public void Initialize(PortalManager manager)
    {
        portal=manager;Instance=this;
        if(narration==null){narration=gameObject.AddComponent<AudioSource>();narration.playOnAwake=false;narration.spatialBlend=0; narration.volume=.72f;}
        if(bridge==null){bridge=gameObject.AddComponent<AudioSource>();bridge.playOnAwake=false;bridge.spatialBlend=0;bridge.volume=.72f;}
    }
    public bool Can(string id)
    {
        if(id=="storyPage"||id=="storySuzume"||id=="storyHistory"||id=="storyChoose")return true;
        if(id=="storyStart")return CanStart;
        if(id=="storyNext")return Active&&!Transitioning&&Story.CanAdvance&&!Story.Paused&&ViewAvailable;
        return (id=="storyPause"||id=="storyStop"||id=="storyMute")&&Active;
    }
    public bool Dispatch(string id)
    {
        if(!Can(id))return false;
        if(id=="storySuzume"||id=="storyHistory")Select(id=="storySuzume"?PortalStoryLine.Suzume:PortalStoryLine.TsinghuaHistory);
        else if(id=="storyStart"){End();Begin();}
        else if(id=="storyNext"){if(!AdvanceChapter(ViewAvailable))return false;}
        else if(id=="storyPause")Story.TogglePause();
        else if(id=="storyMute"){muted=!muted;narration.mute=muted;bridge.mute=muted;}
        else if(id=="storyStop")End();
        return true;
    }
    public bool IsSelected(string id)=>id=="storyPause"&&Story.Paused||id=="storyMute"&&muted;
    public void Select(PortalStoryLine line)
    {if(Story.Line!=line){End();Story.Select(line);}}
    void Begin()
    {
        savedLight=portal.lightMultiplier;savedAtmosphere=portal.atmosphereIntensity;savedCharacter=portal.showCharacter;hasSnapshot=true;
        if(scenery==null)scenery=PortalStoryScenery.Create(portal.transform);
        Story.Begin();completedSeconds=0;Transition.Clear();shownChapter=-1;ApplyChapter();
    }
    bool AdvanceChapter(bool visible)
    {
        if(Transitioning||!visible||Story.Paused||!Story.CanAdvance)return false;
        if(Story.Chapter==4)
        {
            completedSeconds=Story.VisibleSeconds;
            if(!Story.Advance(true))return false;
            ApplyChapter();return true;
        }
        var clip=Resources.Load<AudioClip>("Story/"+Story.AssetKey+"_bridge_voice"+Story.Chapter);
        if(!Transition.Begin(Story.Chapter,Story.VisibleSeconds,clip==null?0:clip.length))return false;
        narration.Stop();narrationPending=false;bridge.Stop();bridge.clip=clip;bridgePending=clip!=null;
        UpdateAudio(visible&&focused&&!paused&&!Story.Paused);ApplyChapter();return true;
    }
    void ApplyChapter()
    {
        if(scenery==null)return;
        if(shownChapter!=Story.Chapter)
        {
            shownChapter=Story.Chapter;
            narration.Stop();
            narration.clip=Story.Complete?null:Resources.Load<AudioClip>("Story/"+Story.AssetKey+"_voice"+Story.Chapter);
            Story.SetNarrationDuration(narration.clip==null?0:narration.clip.length);
            narrationPending=narration.clip!=null;
            Debug.Log("[PortalStory] line="+Story.AssetKey+" chapter="+Story.Chapter);
        }
        portal.showCharacter=false; // The chair remains the consistent foreground focus in the miniature aperture.
        float chapterBlend=Transitioning?Mathf.Lerp(Transition.From,Transition.To,Mathf.SmoothStep(0,1,Transition.Progress)):Mathf.Min(4,Story.Chapter);
        portal.lightMultiplier=Mathf.Lerp(.82f,1.25f,Mathf.Clamp01((chapterBlend-1)/3f));
        portal.atmosphereIntensity=Mathf.Lerp(1.25f,1.6f,Mathf.Clamp01((chapterBlend-1)/3f));
        SetWorldVisibility(true); // Each story owns its sky and terrain; restore the original world on exit.
        scenery.SetChapter(Story.Line,Mathf.Min(4,Story.Chapter),Story.Complete?completedSeconds:Story.VisibleSeconds);
        scenery.SetTransition(Story.Line,Transition.From,Transition.FromSeconds,Transition.Progress,Transitioning);
        scenery.ApplyPortal(portal);
    }
    void SetWorldVisibility(bool history)
    {
        var world=portal.transform.Find("DreamWorld");
        if(seenWorld!=world)
        {
            RestoreWorld();seenWorld=world;
            if(world!=null)foreach(Transform child in world)originalWorldVisibility[child]=child.gameObject.activeSelf;
        }
        foreach(var pair in originalWorldVisibility)
            if(pair.Key!=null)pair.Key.gameObject.SetActive(pair.Value&&!history);
    }
    void RestoreWorld(){foreach(var p in originalWorldVisibility)if(p.Key!=null)p.Key.gameObject.SetActive(p.Value);originalWorldVisibility.Clear();seenWorld=null;}
    public void End()
    {
        Story.Stop();Transition.Clear();shownChapter=-1;narrationPending=bridgePending=false;if(narration!=null)narration.Stop();if(bridge!=null)bridge.Stop();RestoreWorld();
        if(scenery!=null)scenery.gameObject.SetActive(false);
        if(hasSnapshot&&portal!=null){portal.lightMultiplier=savedLight;portal.atmosphereIntensity=savedAtmosphere;portal.showCharacter=savedCharacter;portal.UpdatePortalState();}
        hasSnapshot=false;
    }
    void LateUpdate()
    {
        if(!Active||portal==null)return;
        // A placement rebuild can replace all generated children. Recreate only scene props.
        if(scenery==null)scenery=PortalStoryScenery.Create(portal.transform);
        bool visible=ViewAvailable&&focused&&!paused;
        TickFrame(Time.unscaledDeltaTime,visible);scenery.gameObject.SetActive(!portal.calibrationHidden);
    }
    void TickFrame(float delta,bool visible)
    {
        bool running=visible&&!Story.Paused;
        if(Transitioning)
        {
            Transition.Tick(delta,running);
            if(Transition.SwapDue&&running&&Story.Advance(true))Transition.MarkSwapped();
            if(Transition.Finished&&Transition.Swapped){Transition.Clear();bridge.Stop();bridgePending=false;}
        }
        else Story.Tick(delta,visible,visible);
        ApplyChapter();UpdateAudio(running);
    }
    void UpdateAudio(bool running)
    {
        if(!Application.isPlaying)return;
        if(Transitioning)
        {
            narration.Pause();
            if(!running)bridge.Pause();
            else if(bridgePending){bridge.Play();bridgePending=false;}else bridge.UnPause();
        }
        else
        {
            bridge.Pause();
            if(!running)narration.Pause();
            else if(narrationPending){narration.Play();narrationPending=false;}else narration.UnPause();
        }
    }
    void OnApplicationFocus(bool value){focused=value;if(!value){narration?.Pause();bridge?.Pause();}}
    void OnApplicationPause(bool value){paused=value;if(value){narration?.Pause();bridge?.Pause();}}
    void OnDestroy(){End();if(scenery!=null){if(Application.isPlaying)Destroy(scenery.gameObject);else DestroyImmediate(scenery.gameObject);}if(Instance==this)Instance=null;}
#if UNITY_EDITOR
    public PortalStoryScenery Preview(PortalManager manager,PortalStoryLine line,int chapter)
    {Initialize(manager);Select(line);if(!Active)Begin();while(Story.Chapter<chapter){for(int i=0;i<1800;i++)Story.Tick(.1f,true,true);if(!Story.Advance(true))throw new System.InvalidOperationException("Preview did not advance");ApplyChapter();}ApplyChapter();scenery.gameObject.SetActive(true);portal.UpdatePortalState();return scenery;}
#endif
}
