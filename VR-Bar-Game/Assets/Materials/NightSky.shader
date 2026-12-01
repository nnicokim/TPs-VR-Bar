Shader "VRBar/Night Sky"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.07, 0.09, 0.15, 1)
        _Horizon ("Horizon", Color) = (0.20, 0.25, 0.34, 1)
        _BelowHorizon ("Below horizon", Color) = (0.10, 0.12, 0.18, 1)
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            fixed4 _Zenith;
            fixed4 _Horizon;
            fixed4 _BelowHorizon;

            struct Attributes
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 direction : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                UNITY_INITIALIZE_OUTPUT(Varyings, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.position = UnityObjectToClipPos(input.vertex);
                output.direction = input.vertex.xyz;
                return output;
            }

            fixed4 Frag(Varyings input) : SV_Target
            {
                float elevation = normalize(input.direction).y;
                float blend = smoothstep(0.0, 0.7, abs(elevation));
                fixed4 endColor = elevation >= 0.0 ? _Zenith : _BelowHorizon;
                return lerp(_Horizon, endColor, blend);
            }
            ENDCG
        }
    }
}
