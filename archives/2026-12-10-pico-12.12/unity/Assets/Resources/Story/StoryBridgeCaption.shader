Shader "Suzume/StoryBridgeCaption"
{
 Properties
 {
  _MainTex("Narrative bridge",2D)="white"{}
  _Opacity("Opacity",Float)=0
  _UseClipPlane("Door clipping",Float)=1
  _ClipPlane("Door plane",Vector)=(0,0,-1,0)
  [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp("Stencil",Float)=3
 }
 SubShader
 {
  Tags{"Queue"="Geometry+30" "RenderType"="Transparent"}
  Cull Off ZWrite Off ZTest LEqual Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
  Stencil{Ref 1 Comp [_StencilComp]}
  Pass
  {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #include "UnityCG.cginc"
   sampler2D _MainTex;float _Opacity,_UseClipPlane;float4 _ClipPlane;
   struct appdata{float4 vertex:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct v2f{float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 world:TEXCOORD1;UNITY_VERTEX_OUTPUT_STEREO};
   v2f vert(appdata v){v2f o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(v2f,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.pos=UnityObjectToClipPos(v.vertex);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.uv=v.uv;return o;}
   fixed4 frag(v2f i):SV_Target{UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);if(_UseClipPlane>.5)clip(dot(i.world,_ClipPlane.xyz)+_ClipPlane.w);float4 c=tex2D(_MainTex,i.uv);c.a*=_Opacity;return c;}
   ENDCG
  }
 }
}
