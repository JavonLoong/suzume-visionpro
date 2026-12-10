// A real door must remain passthrough, never an opaque black virtual replacement.
// Runtime PhysicalDoorOcclusion sets _StencilPass = 2 (Replace with Ref 0) on the 3D physical door leaf prism (_DepthTest = 4 when open, 8 when closed/fail-closed)
// so passthrough shows the physical door cleanly without VR bleed-through behind it; shader property default remains 0 for standalone depth-only tests.
Shader "Suzume/PhysicalDoorLeafMask"
{
    Properties
    {
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilPass ("Fail-closed stencil operation", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _DepthTest ("Depth comparison", Float) = 4
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry-25" }
        ColorMask 0
        ZWrite On
        ZTest [_DepthTest]
        Cull Off
        Stencil { Ref 0 Comp Always Pass [_StencilPass] }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 position:SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(appdata v)
            {
                v2f o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(v2f,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position=UnityObjectToClipPos(v.vertex);return o;
            }
            fixed4 frag(v2f i):SV_Target{UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);return 0;}
            ENDCG
        }
    }
}
