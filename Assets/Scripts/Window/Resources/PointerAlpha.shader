Shader "Hidden/DesktopBoni/PointerAlpha"
{
    Properties { _MainTex ("Source", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            fixed4 frag(v2f_img input) : SV_Target
            {
                float2 uv = input.uv;
                if (_MainTex_TexelSize.y < 0) { uv.y = 1 - uv.y; }
                return tex2D(_MainTex, uv);
            }
            ENDCG
        }
    }
}
