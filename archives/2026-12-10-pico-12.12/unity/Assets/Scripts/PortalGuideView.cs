using System.Collections.Generic;
using UnityEngine;

/// Readable world-space guide cards, shared by headset runtime and the offline preview.
public class PortalGuideView : MonoBehaviour
{
    public enum Context { Browse, Ready, Placement, Guided }
    readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>();
    Renderer _card, _footer;
    PortalGapReadout _gap;
    bool _visible = true;
    float _opacity = 1f;
    public void Initialize(Camera camera)
    {
        if(camera==null||_card!=null)return;
        transform.SetParent(camera.transform, false);
        _card = CreateCard("InstructionCard", new Vector3(0,-.40f,1.45f), new Vector3(1.12f,.392f,1));
        _footer = CreateCard("ControllerLegend", new Vector3(0,-.665f,1.45f), new Vector3(1.12f,.101f,1));
        _footer.enabled=false;
        _gap=new GameObject("RayGapReadout").AddComponent<PortalGapReadout>();_gap.Initialize(transform);
    }
    public void ShowRayGap(float gap,bool visible) { if(_gap!=null)_gap.Show(gap,visible); }
    public void Show(string page, bool visible, bool mountain, Context context=Context.Browse)
    {
        if(PortalSettingsPanel.OwnsInput) { _visible=false;_opacity=0;if(_card!=null)_card.enabled=false;if(_footer!=null)_footer.enabled=false;if(_gap!=null)_gap.Show(0,false);return; }
        if(_card==null) { Initialize(Camera.main);if(_card==null)return; }
        _visible = visible;
        _card.transform.localPosition=new Vector3(0,-.43f,1.8f);
        _card.transform.localScale=new Vector3(.94f,page.StartsWith("tune_")&&page!="tune_invalid"?.188f:.141f,1);
        if(context==Context.Browse && PicoDoorBleLink.Active) { page=PicoDoorBleLink.Instance.GuidePage;_visible=true;visible=true; }
        SetTexture(_card,"slim_"+page);
        _footer.enabled=false;
        if (!Application.isPlaying) { _card.enabled = visible; _card.sharedMaterial.color = Color.white; }
    }
    void Update()
    {
        if (_card == null) return;
        _opacity = Mathf.MoveTowards(_opacity,_visible ? 1f : 0f,Time.unscaledDeltaTime*7f);
        _card.enabled = _opacity > .005f;
        _card.sharedMaterial.color = new Color(1,1,1,_opacity);
    }
    Renderer CreateCard(string name,Vector3 position,Vector3 scale)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Quad);go.name=name;
        if(Application.isPlaying)Destroy(go.GetComponent<Collider>());else DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(transform,false);go.transform.localPosition=position;go.transform.localScale=scale;
        var renderer=go.GetComponent<Renderer>();renderer.sharedMaterial=new Material(Resources.Load<Material>("DoorMark/MarkLabel"));
        return renderer;
    }
    void SetTexture(Renderer renderer,string name)
    {
        if(renderer==null)return;
        if(!_textures.TryGetValue(name,out var texture)){texture=Resources.Load<Texture2D>("ControllerGuide/"+name);_textures[name]=texture;}
        if(texture!=null&&renderer.sharedMaterial.mainTexture!=texture)renderer.sharedMaterial.mainTexture=texture;
    }
    void OnDestroy()
    {
        foreach(var renderer in new[]{_card,_footer})
            if(renderer!=null&&Application.isPlaying)Destroy(renderer.sharedMaterial);
    }
}
