Shader "Suzume/StoryProp"
{
 Properties
 {
  _Color ("Color",Color)=(1,1,1,1)
  _MainTex ("Surface",2D)="white"{}
  _Unlit ("Unlit labels",Float)=0
  _EmissionColor ("Emission",Color)=(0,0,0,1)
  _EmissionStrength ("Emission strength",Float)=0
  _LightMultiplier ("Brightness",Float)=1
  _WindStrength ("Unused compatibility",Float)=0
  _UseClipPlane ("Clip",Float)=1
  _ClipPlane ("Door plane",Vector)=(0,0,-1,0)
  [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil",Float)=3
 }
 SubShader
 {
  Tags {"RenderType"="Opaque" "Queue"="Geometry+10"}
  Cull Off ZWrite On
  Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
  Stencil {Ref 1 Comp [_StencilComp]}
  Pass
  {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #include "UnityCG.cginc"
   sampler2D _MainTex;float4 _Color,_EmissionColor,_ClipPlane;float _Unlit,_EmissionStrength,_LightMultiplier,_UseClipPlane;
   struct appdata{float4 vertex:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct v2f{float4 vertex:SV_POSITION;float3 world:TEXCOORD0;float3 normal:TEXCOORD1;float2 uv:TEXCOORD2;UNITY_VERTEX_OUTPUT_STEREO};
   v2f vert(appdata v){v2f o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(v2f,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.vertex=UnityObjectToClipPos(v.vertex);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.normal=UnityObjectToWorldNormal(v.normal);o.uv=v.uv;return o;}
   fixed4 frag(v2f i,fixed facing:VFACE):SV_Target
   {
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    if(_UseClipPlane>.5)clip(dot(i.world,_ClipPlane.xyz)+_ClipPlane.w);
    float4 surface=tex2D(_MainTex,i.uv)*_Color;clip(surface.a-.5);
    float3 n=normalize(i.normal)*(facing>=0?1:-1);
    float diffuse=.52+.48*saturate(dot(n,normalize(float3(-.4,.8,.5))));
    float3 color=surface.rgb*(_Unlit>.5?1:diffuse);
    color=color*max(.25,_LightMultiplier)+_EmissionColor.rgb*_EmissionStrength;
    return float4(color,1);
   }
   ENDCG
  }
 }
}
