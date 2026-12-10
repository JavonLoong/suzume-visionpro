// A real door must remain passthrough, never an opaque black virtual replacement.
// Normal operation writes real leaf depth only, so virtual fragments in front survive.
// Lost feedback uses a separate fail-closed state that clears the whole aperture stencil.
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
            fixed4 frag(v2f i):SV_Target{return 0;}
            ENDCG
        }
    }
}
