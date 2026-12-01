
    #define GetMaskTextureValue maskValue

    #define MaskTextureSample(uv) \
        half maskValue = 1;\
        if(_MASKTEXTURE)\
        {\
            half4 maskTex = half4(1, 1, 1, 1);\
            TextureSampler(maskTex, _Mask, uv);\
            maskValue = maskTex.x + (GetVertexDataArray1(_MaskOffset));\
            half maskRepeat = abs(frac(maskValue * 0.5 + 0.5) * 2.0 - 1.0);\
            maskValue = _MaskRepeat ? maskRepeat : saturate(maskValue);\
        }
