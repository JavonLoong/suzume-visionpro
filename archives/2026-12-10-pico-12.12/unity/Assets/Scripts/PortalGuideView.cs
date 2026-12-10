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
    string _lastPage;
    bool _hasPage;
    bool _layoutApplied;
    bool _lastTall;
    float _appliedAlpha = -1f;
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
        if(PortalSettingsPanel.OwnsInput)
        {
            _visible=false;_opacity=0f;
            if(_card!=null&&_card.enabled)_card.enabled=false;
            if(_footer!=null&&_footer.enabled)_footer.enabled=false;
            if(_gap!=null)_gap.Show(0,false);
            return;
        }
        if(_card==null) { Initialize(Camera.main);if(_card==null)return; }
        bool tall=!string.IsNullOrEmpty(page)&&page.StartsWith("tune_")&&page!="tune_invalid";
        if(context==Context.Browse && PicoDoorBleLink.Active) { page=PicoDoorBleLink.Instance.GuidePage;visible=true; }
        _visible = visible;
        if(!_layoutApplied)
        {
            _card.transform.localPosition=new Vector3(0,-.43f,1.8f);
            _card.transform.localScale=new Vector3(.94f,tall?.188f:.141f,1);
            _lastTall=tall;_layoutApplied=true;
        }
        else if(_lastTall!=tall)
        {
            _card.transform.localScale=new Vector3(.94f,tall?.188f:.141f,1);
            _lastTall=tall;
        }
        if(!_hasPage||!string.Equals(page,_lastPage,System.StringComparison.Ordinal))
        {
            _lastPage=page;_hasPage=true;
            SetTexture(_card,"slim_"+page);
        }
        if(_footer.enabled)_footer.enabled=false;
        if (!Application.isPlaying)
        {
            if(_card.enabled!=visible)_card.enabled=visible;
            if(_appliedAlpha!=1f&&_card.sharedMaterial!=null)
            {
                _card.sharedMaterial.color=Color.white;
                _appliedAlpha=1f;
            }
        }
    }
    void Update()
    {
        if (_card == null) return;
        float target=_visible ? 1f : 0f;
        if(_opacity!=target)
        {
            _opacity=Mathf.MoveTowards(_opacity,target,Time.unscaledDeltaTime*7f);
        }
        bool shouldEnable=_opacity>.005f;
        if(_card.enabled!=shouldEnable)_card.enabled=shouldEnable;
        if(_appliedAlpha!=_opacity&&_card.sharedMaterial!=null)
        {
            _appliedAlpha=_opacity;
            _card.sharedMaterial.color=new Color(1f,1f,1f,_opacity);
        }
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
        DestroyCardMaterial(_card);
        DestroyCardMaterial(_footer);
    }
    static void DestroyCardMaterial(Renderer renderer)
    {
        if(renderer==null||renderer.sharedMaterial==null)return;
        if(Application.isPlaying)Destroy(renderer.sharedMaterial);
        else DestroyImmediate(renderer.sharedMaterial);
    }
}
