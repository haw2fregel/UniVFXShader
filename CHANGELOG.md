# ChangeLog

## v1.1.1
#### 改善・安全化
- 専用シェーダー変換の出力先フォルダ指定（自動記憶）と、UPM 導入時の出力先フォールバック・同名衝突回避を追加
- 専用シェーダーの再生成失敗時に旧シェーダーと GUID を保持する保護、手書きシェーダーの上書き防止、ShaderLab 内部名のサニタイズ、ロケール非依存の数値出力に対応
- 汎用シェーダーへ戻す際の確認ダイアログを改善し、他マテリアル・Material Variant からの参照チェックとゴミ箱移動による安全削除を追加
- `UniVFXSetupCanvasUV` を頂点属性保持・GC ゼロ方式へ刷新し、0 頂点・0 幅保護を追加
- Fresnel の乗算展開・UVRotate 固定値の事前計算による軽量化、および `UniVFXCanvas.hlsl` / `FakeLight.hlsl` の整理

#### 不具合修正
- Canvas シェーダーの汎用／専用間の色差、uGUI Mask・`RectMask2D`、UV Bend、`TEXCOORD2/3` 配線、`Cull Off` 統一、無条件 premultiply を修正
- URP Opaque 専用シェーダーの `DepthOnly` パス（FakeLight・VertexAnimation・TimeMap・UVRotate/FlipBook・Cull）および Cutout の `RenderType` を修正
- World 投影と頂点変形の併用時のワールド座標再計算・負スケール補正、MaskTexture 境界、Gradation Distortion、Overlay 明部式、PositionYFace、URP ViewNormal を修正
- Built-in RP の FakeLight・SoftParticle・ScreenZ・SurfaceFade（`saturate` 抜け等）のコンパイルエラーおよび描画不整合を修正
- 通常・専用 Inspector 全 8 種を変更時のみ `SetDirty` するよう修正し、不正インデックス・Tile/Offset 表示・VertexData 削除時の不具合を修正

#### パッケージ・サンプル・ドキュメント
- `package.json` へ `com.unity.ugui` 依存を、`UniVFX.asmdef` へ `UnityEngine.UI` 参照を追加
- サンプルから未参照の作業用アセット・壊れた参照を削除
- `README.md`・`DOCUMENTATION.md` の v1.1.1 リンク、導入手順、説明の誤記を更新

## v1.1.0
- [最適化機能の実装](https://github.com/haw2fregel/UniVFXShader/blob/v1.1.0/DOCUMENTATION.md#%E6%9C%80%E9%81%A9%E5%8C%96)

## v1.0.3
- TransparentShaderでBlendAlphaを変更できるようにする

## v1.0.2
- 負荷軽減
- TransparentShaderのDepthWriteを強制的にOffにする

## v1.0.1
#### Bug Fix
CanvasShaderの修正
- CanvasOverlayでも正常に表示されるように修正
- CanvasUV1~3にCustomUVを設定するコンポーネントを追加 (UniVFXSetupCanvasUV)
- Shader切り替え時にエラーが発生する問題を修正

UVBendの修正
- PolarOnの時に一部テクスチャが途切れる不具合の修正


## v1.0.0
#### Release
