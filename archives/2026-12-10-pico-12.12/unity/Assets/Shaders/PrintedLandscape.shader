Shader "Suzume/PrintedLandscape"
{
    Properties { _Color ("Color", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Stencil { Ref 0 ReadMask 2 Comp Equal }
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct Input { float4 vertex:POSITION;float3 normal:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 position:SV_POSITION;float3 normal:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Output vert(Input input)
            {
                Output output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_OUTPUT(Output, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.position=UnityObjectToClipPos(input.vertex);
                output.normal=UnityObjectToWorldNormal(input.normal);
                return output;
            }
            fixed4 frag(Output input):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float shade=.48+.52*max(0,dot(normalize(input.normal),normalize(float3(-.4,.8,.5))));
                return fixed4(_Color.rgb*shade,1);
            }
            ENDCG
        }
    }
}
