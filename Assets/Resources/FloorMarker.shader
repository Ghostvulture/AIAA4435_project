Shader "Museum/FloorMarker" {
    SubShader {
        Tags { "Queue"="Geometry+1" }
        Pass {
            Cull Off
            Offset -1, -1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Vertex { float4 vertex : POSITION; fixed4 color : COLOR; };
            struct Pixel { float4 pos : SV_POSITION; fixed4 color : COLOR; };
            Pixel vert(Vertex v) {
                Pixel o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                return o;
            }
            fixed4 frag(Pixel i) : SV_Target { return i.color; }
            ENDCG
        }
    }
}
