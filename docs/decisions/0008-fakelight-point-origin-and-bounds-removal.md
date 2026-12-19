# 0008　FakeLight の原点

accepted

> FakeLight 点光源の Bounds 基準を廃止し Origin（Object 原点または外部入力）＋ Offset に統一する

## 背景

Built-in RP と URP で `FakeLight`（Point）の基準点挙動が食い違う問題を調査するため Unity 6000.0.16f1 の内蔵シェーダーを確認したところ、以下の事実が判明した。

- Built-in RP の `UnityShaderVariables.cginc`（`UnityPerDraw`）には `unity_RendererBounds_Min` / `Max` が存在せず、Shader Graph の BuiltIn ターゲット（`ShaderGraphFunctions.hlsl`）でも `shadergraph_RendererBoundsWS_Min()` / `Max()` は常に `0.0f` を返すダミー実装だった。
- v1 の専用ベイク生成器（`FakeLight.cs`）では Built-in RP 時のみ `mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz` で代替していたが、ビルボード Particle では `unity_ObjectToWorld` の原点が `(0, 0, 0)` になるためワールド原点基準へずれる。
- 一方、URP で `unity_RendererBounds` を参照すると、同じマテリアルの Particle 同士でも Bounds の違いにより描画バッチが分断され、粒の散り方に応じて点光源の基準位置が揺れる。
- また、Particle の CustomData（`Custom1` / `Custom2` 計 8 枠）は Color（4 枠）等を併用すると連続した 3 枠を確保できないことが多く、光源の基準座標を連続 3 枠固定で要求すると実運用で破綻しやすい。

## 決定

- <strong>`Bounds`</strong><strong>（</strong>**`unity_RendererBounds`**<strong>）基準の廃止</strong>：URP / Built-in RP 共通で `unity_RendererBounds` 参照を廃止し、両パイプラインで同一の HLSL 計算式を用いる。
- **`Origin + Offset`**<strong> 構造への統一</strong>：Point Light のワールド空間光源位置を <strong>`Origin`</strong><strong>（ワールド空間基準点）＋ </strong><strong>`FakeLightParam.xyz`</strong><strong>（ワールド空間オフセット）</strong> に統一する。
    - `Origin` は <strong>オブジェクト原点（</strong>**`Object`**<strong>：</strong>**`mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz`**<strong>）</strong> または **外部入力スロット（CustomData / MPB 予約枠）** から選択する。
    - 外部入力スロット選択時は連続 3 枠を必須とせず、X・Y・Z を個別成分スロット（`Custom1` / `Custom2` / MPB の枠またぎや一部固定値を含む）へ割り当てられる構造とし、Inspector UI で連続 3 枠の一括指定を補助する。
    - `Origin = Object` は `MeshRenderer`（非 Dynamic Batching）を基本対象とし、Dynamic Batching やビルボード Particle など個別のオブジェクト原点が維持されない描画では、外部入力コンポーネント（[0007](0007-external-input-components-and-single-particle.md)）で `Transform.position` 等を渡す運用を案内する（`Origin = Object` 確定ベイク時の Dynamic Batching 抑止要否は Phase 1 で確認する）。
- **v1→v2 移行時の扱い**：旧 `FakeLight`（Point）マテリアルの移行時は原則 `Origin = Object` とし、旧 `_FakeLightParam`（オフセット `xyz` および減衰距離 `w`）と `_FakeLightParam_Data` による成分ごとの動的指定をそのまま引き継ぐ。旧 URP の Bounds 中心基準等との差によりメッシュ形状によっては光源位置がずれる可能性があるため、一括移行ツールの事前プレビューで警告を表示し、必要に応じたオフセット調整または Particle 同期コンポーネントによる `Origin` 指定を案内する。

## 採用しなかった案

- <strong>Built-in RP のベイク版でも </strong>**`unity_RendererBounds`**<strong> を統一利用する案</strong>：Built-in RP の組み込み変数として存在せず（Shader Graph BuiltIn でも `0` 固定）、URP でもバッチ分断と光源揺れを引き起こすため採用しない。
- **`FakeLightParam.xyz`**<strong> 自体をワールド光源座標に置き換えてオフセット欄を廃止する案</strong>：`Transform.position` を基準点にしつつマテリアル側で光源位置をオフセット調整する需要を失うため採用しない。
- **`Origin`**<strong> の外部入力指定を連続 3 枠（</strong>**`Custom1.xyz`**<strong> 等）固定にする案</strong>：Color（4 枠）や複数の Float を併用する Particle で枠が分断されやすく設定できなくなるため採用しない。

## 関連判断

- [0007](0007-external-input-components-and-single-particle.md)：外部入力コンポーネント群（Particle 同期・MPB 外部入力等からの `Transform.position` 供給）

## 帰結

- [DESIGN.md](../../DESIGN.md) の「3. シェーダー構成と処理パイプライン」「5. 互換性と v1→v2 移行設計」へ反映した。
- [docs/features.md](../features.md) の「3.1 シェーダー基盤・CustomData 供給・描画環境」「3.2 専用シェーダー変換・一括管理・一致検査・公開 API」へ反映した。
- [ROADMAP.md](../../ROADMAP.md) の Phase 0・Phase 1・Phase 2 作業項目へ反映した。
