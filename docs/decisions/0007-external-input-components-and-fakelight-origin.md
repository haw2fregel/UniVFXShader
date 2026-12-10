# 0007: 外部入力コンポーネント群（Particle / MPB / Mesh / SingleParticle 3 方式）と FakeLight 点光源の Origin 基準点を採用する

- accepted
- @12-10

## 背景

[0005](0005-bake-first-and-customdata-workflow.md) で Animation 等からの動的制御を CustomData 経由へ集約し `MeshRenderer` 用 CustomData コンポーネントの追加を決めた後、実機検証と設計検討により以下の課題が明確になった。

- **Built-in RP での `FakeLight`（Point）基準点不整合と URP バッチ分断**：Unity 6000.0.16f1 の内蔵シェーダーを確認したところ、Built-in RP の `UnityShaderVariables.cginc`（`UnityPerDraw`）には `unity_RendererBounds_Min` / `Max` が存在せず、Shader Graph の BuiltIn ターゲット（`ShaderGraphFunctions.hlsl`）でも `shadergraph_RendererBoundsWS_Min()` / `Max()` は常に `0.0f` を返す実装だった。一方、URP で `unity_RendererBounds` を参照すると、同じマテリアルの Particle 同士でも Bounds の違いにより描画バッチが分断され、粒の散り方に応じて点光源の基準位置が揺れる。さらにビルボード Particle では `unity_ObjectToWorld` の原点が `(0, 0, 0)` になるため、オブジェクト原点ではエミッタ位置を取得できない。
- **Particle / Trail / Mesh それぞれで異なる外部入力と単体メッシュ駆動の需要**：
  - `ParticleSystem` ではスクリプト値や `Transform.position` など `AnimationClip` から直接扱えない値を `ParticleSystem.customData` モジュールへ流し込む需要がある（バッチングを維持したまま反映可能）。
  - `TrailRenderer` / `LineRenderer` / `SkinnedMeshRenderer` には `additionalVertexStreams` が存在せず、また Particle の頂点 CustomData（`Custom1` / `Custom2` 計 8 枠）は Color（4 枠）等を併用すると連続した 3 枠を確保できないことが多い。
  - 単体メッシュのエフェクトを `ParticleSystem` と同期再生したい場合、同期再生・寿命カーブ・ランダム・進行方向ストレッチビルボードを実現するためだけに「1 粒だけの `ParticleSystem`」を作る運用が発生していた。また、GameObject の `Transform` を外部の移動や配置スケールのために空けておきたい需要と、頂点数・カメラ条件に応じた負荷の使い分けがある。

## 決定

- **外部入力コンポーネント 4 種の整備（uGUI 用 `UniVFXSetupCanvasUV` に加え `Assets/UniVFX/Runtime/Script/` に新設）**：スクリプトからの `SetValue`、起動時（`Awake` 等）の `RandomValue` 自動生成、`Transform.position`（ワールド座標）および前フレーム差分の移動速度ベクトル（`Velocity`）の流し込みを共通の入力機能として扱えるようにする。
  1. **Particle CustomData 同期コンポーネント**：`ParticleSystem.customData` モジュールへ外部値や `Transform.position` を流し込む。
  2. **MPB 外部プロパティ入力コンポーネント**：シェーダー側に事前確保した外部入力用 `Vector4` プロパティ枠（余裕を持たせた複数スロットとし、専用ベイク時は未使用枠を除去）へ `MaterialPropertyBlock` で入力し、マテリアルの入力元スロット指定と組み合わせて `TrailRenderer` / `LineRenderer` / `SkinnedMeshRenderer` および頂点 CustomData 8 枠超過時の補助に対応する。
  3. **Mesh CustomData 注入コンポーネント（Animation / スクリプト駆動）**：Animator / Timeline / `SetValue` 等から `MeshRenderer` へ頂点ストリームを注入し SRP Batcher を維持する。
  4. **`SingleParticle` コンポーネント（`ParticleSystem` 同期再生の単体メッシュ駆動）**：親等の `ParticleSystem` と再生・停止・時刻スクラブを同期（単体再生も可）し、寿命カーブ・ランダム・サイズ・回転・移動方向ストレッチ・CustomData を反映する。寿命管理・乱数・カーブ評価・時刻同期は共通化し、反映方式のみを以下の 3 種に分離する（利用制約を満たす中で負荷の小さい方式を選択する）。
     - **`Transform Simulate`**：描画対象の `Transform` を操作できる場合の第一候補（描画専用の子 `Transform` 指定も検討）。頂点編集やシェーダー側の追加変形を必要としない。
     - **`Mesh Simulate`**：`Transform` を維持したい低頂点数メッシュ向け。CPU で頂点を編集し、SRP Batcher 互換を維持する。
     - **`GPU Simulate`**：`Transform` を維持したい高頂点数メッシュ、および VR 両目ステレオ（SPS-I）・複数カメラごとの Billboard が必要な場合向け。シェーダー側の Vertex Billboard / Stretched Billboard と連動する。
- **`FakeLight`（Point）の `Bounds` 基準廃止と `Origin + Offset` 化**：URP / Built-in RP 共通で `unity_RendererBounds` 参照を廃止し、点光源の位置を **`Origin`（基準点）＋ `FakeLightParam.xyz`（マテリアル側 Offset）** に統一する。`Origin` は **オブジェクト原点（`Object`）** または **外部入力スロット（CustomData / MPB）** から選択でき、連続 3 枠を確保できない構成でも X・Y・Z を個別成分スロット（枠またぎや一部固定値を含む）へ割り当てられる構造とする（UI で一括指定を補助する）。

## 採用しなかった案

- **Built-in RP のベイク版で `unity_RendererBounds` を統一利用する案**：Built-in RP の組み込み変数として存在せず（Shader Graph BuiltIn でも `0` 固定）、URP でもバッチ分断と光源揺れを引き起こすため採用しない。
- **`FakeLight`（Point）の `FakeLightParam.xyz` 自体をワールド光源座標に置き換えてオフセット欄を廃止する案**：`Transform.position` を基準点にしつつマテリアル側で光源位置をオフセット調整する需要を失うため採用しない。
- **`SingleParticle` の反映方式を GPU 頂点変形のみ、または `additionalVertexStreams` 毎フレーム注入のみに固定する案**：4 頂点 Quad 等の低頂点メッシュでは CPU 側での Transform / Mesh 編集の方が軽く SRP Batcher も保てる一方、高頂点メッシュや VR 両目ステレオ Billboard では GPU 側が有利であるため、単一方式に固定せず 3 方式を分離して選べる構成とした。

## 帰結

- [DESIGN.md](../../DESIGN.md) の「設計原則」「一方向パイプラインの順序」「描画基盤・Renderer 別 CustomData 供給・基本品質の基準」「モジュール構成と責務境界」へ反映した。
- [docs/features.md](../features.md) の「前提」「3.1 シェーダー基盤・CustomData 供給・描画環境」「3.4 表現拡張・省メモリ最適化」へ反映した。
- [ROADMAP.md](../../ROADMAP.md) の Phase 0（判断記録番号）および Phase 1 作業項目へ反映した。
