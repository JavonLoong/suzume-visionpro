Shader "Suzume/ScannedSurface"
{
 Properties
 {
  _StoryVeil("Scene transition",Float)=0
  _StoryVeilColor("Transition mist",Color)=(.05,.08,.12,1)
  _MainTex("Source albedo",2D)="white"{}
  _NormalTex("Source RGB normal",2D)="bump"{}
  _ArmTex("Occlusion roughness metal",2D)="white"{}
  _AlphaTex("Foliage cutout",2D)="white"{}
  _Color("Tint",Color)=(1,1,1,1)
  _HasArm("Has occlusion map",Float)=0
  _Foliage("Foliage",Float)=0
  _VertexColor("Batched blade colors",Float)=0
  _GroundKind("Ground: campus / memory",Float)=0
  _GroundOrigin("Ground scene offset",Vector)=(0,0,0,0)
  _Cutout("Alpha cutoff",Float)=0
  _WorldUV("Ground mapping",Float)=0
  _Tiling("Ground scale",Float)=1
  _Night("Night",Float)=0
  _Distant("Distant landscape haze",Float)=0
  _Season("Autumn",Float)=0
  _StoryTime("Visible seconds",Float)=0
  _UseClipPlane("Door clip",Float)=1
  _ClipPlane("Door plane",Vector)=(0,0,-1,0)
  [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp("Stencil",Float)=3
 }
 SubShader
 {
  Tags{"Queue"="Geometry+11" "RenderType"="Opaque"}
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
   sampler2D _MainTex,_NormalTex,_ArmTex,_AlphaTex;
   float4 _Color,_ClipPlane,_GroundOrigin;float _HasArm,_Foliage,_Cutout,_WorldUV,_Tiling,_Night,_Season,_StoryTime,_UseClipPlane,_Distant,_VertexColor,_GroundKind;
   struct appdata{float4 vertex:POSITION;float3 normal:NORMAL;float4 tangent:TANGENT;float2 uv:TEXCOORD0;float4 color:COLOR;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct v2f{float4 pos:SV_POSITION;float3 world:TEXCOORD0;float2 uv:TEXCOORD1;float3 n:TEXCOORD2;float3 t:TEXCOORD3;float3 b:TEXCOORD4;float3 local:TEXCOORD5;float4 color:COLOR;UNITY_VERTEX_OUTPUT_STEREO};
   v2f vert(appdata v)
   {
    v2f o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(v2f,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    float windWeight=_VertexColor>.5?v.uv.y*v.uv.y:saturate(v.vertex.y*.3);
    v.vertex.x+=sin(_StoryTime*.7+v.vertex.y*1.4+v.vertex.z)*.022*_Foliage*windWeight;
    o.pos=UnityObjectToClipPos(v.vertex);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.local=v.vertex.xyz;
    o.uv=_WorldUV>.5?v.vertex.xz*_Tiling:v.uv;o.color=v.color;
    o.n=UnityObjectToWorldNormal(v.normal);o.t=UnityObjectToWorldDir(v.tangent.xyz);o.b=cross(o.n,o.t)*v.tangent.w*unity_WorldTransformParams.w;return o;
   }
   fixed4 frag(v2f i,fixed face:VFACE):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    if(_UseClipPlane>.5)clip(dot(i.world,_ClipPlane.xyz)+_ClipPlane.w);
    if(_Cutout>.01)clip(tex2D(_AlphaTex,i.uv).r-_Cutout);
    float3 albedo=tex2D(_MainTex,i.uv).rgb*_Color.rgb*lerp(float3(1,1,1),i.color.rgb,_VertexColor);
    float3 map=tex2D(_NormalTex,i.uv).xyz*2-1;
    float3 n=normalize(i.t*map.x+i.b*map.y+i.n*map.z)*(face>=0?1:-1);
    if(_WorldUV>.5)n=normalize(float3(map.x*.5,max(.4,map.z),map.y*.5));
    float ao=lerp(1,tex2D(_ArmTex,i.uv).r,_HasArm);
    float diffuse=saturate(dot(n,normalize(float3(-.45,.8,-.3))));
    float fill=.53+.24*_Foliage;float3 c=albedo*(fill+diffuse*.55)*lerp(.65,1,ao);
    if(_GroundKind>.5)
    {
     float2 p=i.local.xz+_GroundOrigin.xz;
     float patches=tex2D(_MainTex,p*.071+float2(.27,.61)).g;
     c*=lerp(.74,1.23,saturate(patches*1.6));
     if(_GroundKind<1.5)
     {
      // Soft contact and canopy shade only on the lawn; never painted onto the gate.
      float shade=0;
      float2 trunks[6]={float2(-4.5,-2.4),float2(4.8,-3.7),float2(-5,-10.5),float2(5.2,-13.2),float2(-4.4,-23),float2(5,-27)};
      for(int k=0;k<6;k++)
      {
       float2 d=p-trunks[k];shade+=exp(-dot(d,d)*2.4)*.58;
       float2 canopy=(d-float2(1.1,1.3))/float2(2.2,2.8);
       shade+=exp(-dot(canopy,canopy)*1.5)*(.14+.14*patches);
      }
      c*=1-min(.62,shade);
     }
     else c*=lerp(float3(.72,.82,.66),float3(.92,1,.83),saturate((abs(p.x)-2.5)*.3));
    }
    if(_Foliage>.5)c*=lerp(float3(.87,.98,.87),float3(1.34,.88,.42),_Season);
    c*=lerp(float3(1,.98,.94),float3(.43,.58,.80),_Night);
    float distanceToEye=distance(i.world,_WorldSpaceCameraPos);
    float haze=saturate((distanceToEye-18)/95)*.48;
    float3 hazeColor=_Night<.01?float3(.54,.64,.65):lerp(float3(.23,.33,.37),float3(.065,.12,.22),_Night);
    c=lerp(c,hazeColor,max(haze,_Distant*.58));
    return float4(StoryVeil(c),1);
   }
   ENDCG
  }
 }
}
