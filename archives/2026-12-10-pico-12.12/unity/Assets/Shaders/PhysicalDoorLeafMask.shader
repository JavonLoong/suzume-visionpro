// 2-bit stencil contract: bit 0 (1) is PortalMask aperture, bit 1 (2) is physical door leaf occluder.
// Runtime PhysicalDoorOcclusion sets _StencilPass = 2 (Replace) to write Ref 2 with WriteMask 3 on the 3D physical door leaf prism (_DepthTest = 4 open, 8 closed/fail-closed),
// clearing bit 0 (blocking PortalTarget Ref 1 Comp Equal) and setting bit 1 (blocking PrintedLandscape Ref 0 ReadMask 2 Comp Equal); _StencilPass = 0 (Keep) preserves standalone depth-only tests.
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
        Stencil { Ref 2 WriteMask 3 Comp Always Pass [_StencilPass] }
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
