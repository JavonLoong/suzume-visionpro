Shader "Suzume/HistoryBaked"
{
 Properties
 {
  _StoryVeil("Scene transition",Float)=0
  _StoryVeilColor("Transition mist",Color)=(.05,.08,.12,1)
  _Color("Tint",Color)=(1,1,1,1)
  _MainTex("Baked daylight",2D)="white"{}
  _DetailAtlas("Surface detail",2D)="white"{}
  _Paving("Stone path detail",Float)=0
  _Cutout("Leaf cutout",Float)=0
  _Wind("Leaf motion",Float)=0
  _IsSky("Daylight sky",Float)=0
  _Season("Return chapter warmth",Float)=0
  _StoryTime("Visible story time",Float)=0
  _UseClipPlane("Door plane clipping",Float)=1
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
   sampler2D _MainTex,_DetailAtlas;float4 _Color,_ClipPlane;float _Cutout,_Wind,_IsSky,_UseClipPlane,_Paving,_Season,_StoryTime;
   struct appdata{float4 vertex:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct v2f{float4 pos:SV_POSITION;float3 world:TEXCOORD0;float3 local:TEXCOORD1;float2 uv:TEXCOORD2;UNITY_VERTEX_OUTPUT_STEREO};
   v2f vert(appdata v){v2f o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(v2f,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);v.vertex.x+=sin(v.vertex.z*1.5+_StoryTime*.8+v.vertex.y)*_Wind*saturate(v.vertex.y*.35);o.pos=UnityObjectToClipPos(v.vertex);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.local=v.vertex.xyz;o.uv=v.uv;return o;}
   float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
   float noise(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);}
   float fbm(float2 p){float n=0,a=.5;for(int j=0;j<4;j++){n+=a*noise(p);p=p*2.03+8.1;a*=.5;}return n;}
   fixed4 frag(v2f i):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    if(_UseClipPlane>.5)clip(dot(i.world,_ClipPlane.xyz)+_ClipPlane.w);
    if(_IsSky>.5)
    {
     float3 d=normalize(i.local);float elevation=saturate(d.y);float3 sky=lerp(float3(.73,.78,.77),float3(.24,.48,.66),sqrt(elevation));
     float2 q=d.xz/(.22+max(.03,d.y));float cloud=smoothstep(.48,.75,fbm(q*1.2+float2(_StoryTime*.0015,0)))*smoothstep(.01,.12,d.y);
     sky=lerp(sky,float3(.95,.93,.86),cloud*.86);sky=lerp(sky,sky*float3(1.08,.94,.83),_Season*.65);return float4(StoryVeil(sky),1);
    }
    float4 c=tex2D(_MainTex,i.uv)*_Color;clip(c.a-max(.01,_Cutout));
    if(_Paving>.5)c.rgb*=tex2D(_DetailAtlas,frac(i.local.xz*.65)*.486+.007).rgb;
    if(_Cutout>.1)
    {
     float variation=.76+.24*noise(i.local.xz*1.3+i.local.y);
     c.rgb*=variation*lerp(float3(.66,.81,.68),float3(1.08,.77,.38),_Season);
    }
    else c.rgb*=lerp(float3(.97,.99,1),float3(1.05,.96,.85),_Season*.50);
    float haze=saturate((length(i.local.xz)-22)/85)*.34;
    c.rgb=lerp(c.rgb,float3(.64,.70,.71),haze);
    return float4(StoryVeil(c.rgb),1);
   }
   ENDCG
  }
 }
}
