Shader "Suzume/MemorySurface"
{
 Properties
 {
  _StoryVeil("Scene transition",Float)=0
  _StoryVeilColor("Transition mist",Color)=(.05,.08,.12,1)
  _MainTex("Baked surface",2D)="white"{}
  _Color("Tint",Color)=(1,1,1,1)
  _Surface("Surface: baked / water / sky",Float)=0
  _Weathering("Ruined tile patina",Float)=0
  _PoolFloor("Shallow pool floor",2D)="white"{}
  _Night("Night amount",Range(0,1))=0
  _StoryTime("Visible story time",Float)=0
  _UseClipPlane("Door clipping",Float)=1
  _ClipPlane("Door plane",Vector)=(0,0,-1,0)
  [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp("Stencil",Float)=3
 }
 SubShader
 {
  Tags{"RenderType"="Opaque" "Queue"="Geometry+10"}
  Cull Off ZWrite On
  Stencil{Ref 1 Comp [_StencilComp]}
  Pass
  {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #include "UnityCG.cginc"
   float _StoryVeil;float4 _StoryVeilColor;
   float3 StoryVeil(float3 c){return lerp(c,_StoryVeilColor.rgb,saturate(_StoryVeil));}
   sampler2D _MainTex,_PoolFloor;float4 _Color,_ClipPlane;float _Surface,_Night,_StoryTime,_UseClipPlane,_Weathering;
   struct appdata{float4 vertex:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct v2f{float4 pos:SV_POSITION;float3 local:TEXCOORD0;float3 world:TEXCOORD1;float2 uv:TEXCOORD2;UNITY_VERTEX_OUTPUT_STEREO};
   v2f vert(appdata v){v2f o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(v2f,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.pos=UnityObjectToClipPos(v.vertex);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.local=v.vertex.xyz;o.uv=v.uv;return o;}
   float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
   float noise(float2 p){float2 a=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(hash(a),hash(a+float2(1,0)),f.x),lerp(hash(a+float2(0,1)),hash(a+1),f.x),f.y);}
   float fbm(float2 p){float n=0,a=.5;for(int k=0;k<4;k++){n+=a*noise(p);p=p*2.03+7.3;a*=.5;}return n;}
   float3 skyColor(float3 d)
   {
    float h=saturate(d.y);float east=smoothstep(-.6,.55,d.x);
    float3 horizon=lerp(float3(.78,.36,.31),float3(.20,.47,.56),east);
    float3 mid=lerp(float3(.27,.10,.31),float3(.07,.20,.35),east);
    float3 c=lerp(horizon,mid,smoothstep(0,.09,h));
    c=lerp(c,float3(.018,.035,.10),smoothstep(.12,.65,h));
    c*=lerp(1.18,.72,_Night);
    float2 q=float2(atan2(d.x,-d.z),h);
    float band=exp(-pow((h-.19-q.x*.24)/.10,2))*smoothstep(.025,.065,h);
    float cloud=fbm(q*float2(14,28)+float2(_StoryTime*.0015,0));
    float detail=fbm(q*float2(38,60)+5.6);
    float3 galaxy=lerp(float3(.14,.38,.65),float3(.64,.27,.57),cloud);
    c+=galaxy*band*(.26+.74*detail)*(.30+_Night*.55);
    float mist=smoothstep(.47,.78,cloud)*smoothstep(.01,.06,h)*(1-smoothstep(.15,.4,h));
    c=lerp(c,lerp(float3(.62,.35,.40),float3(.13,.22,.38),east),mist*.5);
    float2 starUV=q*float2(230,285);
    float2 cell=floor(starUV),f=frac(starUV)-.5;
    float star=exp(-dot(f,f)*100)*step(.92,hash(cell));
    float aa=1-smoothstep(.9,2.8,max(length(ddx(starUV)),length(ddy(starUV))));
    c+=star*aa*smoothstep(.03,.08,d.y)*(.25+_Night*.75)*float3(.68,.80,1);
    float sun=pow(saturate(dot(d,normalize(float3(-.35,.15,-1)))),650);
    c+=sun*float3(1,.75,.43)*(1-_Night)*.75;
    return c;
   }
   fixed4 frag(v2f i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    if(_UseClipPlane>.5)clip(dot(i.world,_ClipPlane.xyz)+_ClipPlane.w);
    if(_Surface>1.5)return float4(StoryVeil(skyColor(normalize(i.local))),1);
    if(_Surface>.5)
    {
     float2 p=i.local.xz;float t=_StoryTime;
     float w1=sin(p.x*6+p.y*4+t*.9),w2=sin(p.x*3-p.y*7-t*.65);
     float2 flow=float2(w1,w2)*.012+float2(sin(p.y*13+t),cos(p.x*11-t))*.003;
     float3 normal=normalize(float3(flow.x,1,flow.y));
     float3 eye=mul(unity_WorldToObject,float4(_WorldSpaceCameraPos,1)).xyz;
     float3 view=normalize(eye-i.local);float3 reflection=reflect(-view,normal);
     float fresnel=.18+.77*pow(1-saturate(dot(view,normal)),3);
     float shore=smoothstep(1.8,2.60,abs(p.x));
     float3 bed=tex2D(_PoolFloor,p*.63+flow*.5).rgb;
     float3 shallow=bed*float3(.19,.33,.30)*lerp(1,.48,_Night);
     float3 baseWater=lerp(float3(.028,.09,.105),shallow,shore*.78+.12);
     float3 c=lerp(baseWater,skyColor(reflection),fresnel*(1-shore*.17));
     float dist=length(p-float2(.17,-3.4));float ripple=pow(saturate(sin(dist*19-t*1.7)),24)*exp(-dist*1.2);
     float edge=pow(shore,8)*(.4+.6*noise(p*8+t*.1));
     c+=float3(.13,.23,.21)*(ripple*.12+edge*.09);
     // Contact attenuation below the fixed stepping route keeps stones seated in the water.
     float route=exp(-pow(p.x/.58,4))*.14;
     c*=1-route;
     return float4(StoryVeil(c),1);
    }
    float3 c=tex2D(_MainTex,i.uv).rgb*_Color.rgb;
    if(_Weathering>.5)
    {
     float stain=fbm(i.local.xz*3.7+i.local.y*.4);
     float damp=(1-smoothstep(.06,.75,i.local.y))*(.3+.7*stain);
     c=lerp(c,c*float3(.48,.64,.43),damp*.65);
     c*=.91+.09*stain;
    }
    c*=lerp(float3(.92,.90,.86),float3(.45,.57,.74),_Night);
    float fog=saturate((length(i.local.xz)-18)/90)*.60;
    c=lerp(c,lerp(float3(.40,.46,.43),float3(.16,.22,.31),_Night),fog);
    return float4(StoryVeil(c),1);
   }
   ENDCG
  }
 }
}
