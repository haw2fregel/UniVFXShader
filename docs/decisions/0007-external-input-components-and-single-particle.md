# 0007: 外部入力コンポーネント群（Particle / MPB / Mesh / SingleParticle 3 方式）を採用する

- accepted
- @12-10

## 背景

[0005](0005-bake-first-and-customdata-workflow.md) で Animation 等からの動的制御を CustomData 経由へ集約し `MeshRenderer` 用 CustomData コンポーネントの追加を決定した（`TrailRenderer` 等への `MaterialPropertyBlock` 受け口は Phase 1 検討として保留していた）。その後の実機検証と設計検討により、以下の課題と要件が明確になった。

- **`ParticleSystem` への外部値同期需要**：`ParticleSystem` ではスクリプト値や `Transform.position` など `AnimationClip` から直接扱えない値を `ParticleSystem.customData` モジュールへ流し込む需要がある（同じマテリアルの Particle 同士でバッチングを維持したまま反映できる）。なお、モジュールへの設定と描画時の `ParticleSystemRenderer` 側 Custom Vertex Streams 有効化は別操作となる。
- **`additionalVertexStreams` 非対応 Renderer と頂点 8 枠の上限**：`TrailRenderer` / `LineRenderer` / `SkinnedMeshRenderer` には `additionalVertexStreams` が存在せず、また Particle の頂点 CustomData（`Custom1` / `Custom2` 計 8 枠）は Color（4 枠）等を併用すると連続した 3 枠を確保できないことが多い。
- **単体メッシュ駆動（「1 粒 Particle」代替）と `Transform` 自由度**：単体メッシュのエフェクトを `ParticleSystem` と同期再生したい場合、同期再生・寿命カーブ・ランダム・進行方向ストレッチビルボードを実現するためだけに「1 粒だけの `ParticleSystem`」を作る運用が発生していた。また、GameObject の `Transform` を外部の移動や配置スケールのために空けておきたい需要と、頂点数・カメラ条件に応じた負荷の使い分けがある。

## 決定

- **[0005](0005-bake-first-and-customdata-workflow.md) で保留していた MPB 外部入力受け口の採用を確定** し、uGUI 用の `UniVFXSetupCanvasUV` に加えて以下 4 種のランタイムコンポーネントを `Assets/UniVFX/Runtime/Script/` に新設する。共通の入力機能として、スクリプトからの `SetValue`、起動時（`Awake` 等）の `RandomValue` 自動生成、`Transform.position`（ワールド座標）および移動速度ベクトル（`Velocity`）の流し込みを扱えるようにする。
  1. **Particle CustomData 同期コンポーネント**：標準の Particle Custom Vertex Streams 入力を維持したうえで、`ParticleSystem.customData` モジュールへ外部値や `Transform.position` を流し込む任意の書き込み手段として提供する（既存チャンネル設定の保持および Renderer 側ストリーム不足の検出・修復は既存の診断・修復機能と連携する）。
  2. **MPB 外部プロパティ入力コンポーネント**：シェーダー側に事前確保した複数本の外部入力用 `Vector4` プロパティ枠へ `MaterialPropertyBlock` で入力し、マテリアルの入力元スロット指定と組み合わせて `TrailRenderer` / `LineRenderer` / `SkinnedMeshRenderer` および頂点 CustomData 8 枠超過時の補助に対応する。なお、MPB を使用する Renderer は Unity の仕様上 URP の SRP Batcher 対象外となるため、MPB 非併用構成と併用構成でバッチング保証範囲を区別する。
  3. **Mesh CustomData 注入コンポーネント（Animation / スクリプト駆動）**：Animator / Timeline / `SetValue` 等から `MeshRenderer` へ `additionalVertexStreams` で頂点ストリームを注入し SRP Batcher を維持する（既存 `additionalVertexStreams` がある場合の共存／見送り・無効化時復元は Phase 1 で確定する）。
  4. **`SingleParticle` コンポーネント（`ParticleSystem` 同期再生の単体メッシュ駆動）**：親等の `ParticleSystem` と再生・停止・時刻スクラブを同期（単体再生も可）し、寿命カーブ・ランダム・サイズ・回転・移動方向ストレッチ・CustomData を反映する。寿命管理・乱数・カーブ評価・時刻同期は共通化し、反映方式のみを以下の 3 種に分離する（利用制約を満たす中で負荷の小さい方式を選択する）。
     - **`Transform Simulate`**：描画対象の `Transform` を操作できる場合の第一候補（描画専用の子 `Transform` 指定も検討）。頂点編集やシェーダー側の追加変形を必要としない。
     - **`Mesh Simulate`**：`Transform` を維持したい低頂点数メッシュ向け。CPU で頂点を編集し、SRP Batcher 互換を維持する（`Mesh.isReadable` 条件・共有メッシュ非破壊のインスタンス分離と復帰は Phase 1 で確定する）。
     - **`GPU Simulate`**：`Transform` を維持したい高頂点数メッシュ、および VR 両目ステレオ（SPS-I）・複数カメラごとの Billboard が必要な場合向け。シェーダー側の 3D 限定 Vertex Billboard / Stretched Billboard と連動する（MPB 経由で駆動する場合は SRP Batcher 対象外となる）。
- **MPB 外部入力用予約枠のベイク自動保持**：専用シェーダーへベイクする際、使用中の予約枠（親子 Material Variant の合算参照、およびベイク保護された入力元セレクタが実行時に選択し得る枠を含む）は手動の保護指定なしで動的に保持し、どこからも参照されない未使用枠のみを除去する。
- **VRChat 環境での適用境界**：独自ランタイムスクリプトが禁止される VRChat PC アバターでは上記 4 コンポーネントは使用できないため、標準 Particle Custom Vertex Streams またはベイク保護プロパティ／予約枠の Animator 直接駆動を案内し、Udon が利用できる VRChat ワールドとは経路を区別する。

## 採用しなかった案

- **MPB 外部入力枠を導入せず `additionalVertexStreams` だけで全 Renderer を賄う案**：`TrailRenderer` / `LineRenderer` / `SkinnedMeshRenderer` には `additionalVertexStreams` API が存在せず、頂点 CustomData 8 枠を超過するケースも救済できないため採用しない。
- **`SingleParticle` の反映方式を GPU 頂点変形のみ、または `additionalVertexStreams` 毎フレーム注入のみに固定する案**：4 頂点 Quad 等の低頂点メッシュでは CPU 側での Transform / Mesh 編集の方が軽く SRP Batcher も保てる一方、高頂点メッシュや VR 両目ステレオ Billboard では GPU 側が有利であるため、単一方式に固定せず 3 方式を分離して選べる構成とした。

## 関連判断

- [0005](0005-bake-first-and-customdata-workflow.md)：Bake-First と CustomData 基本方針（本記録で保留だった MPB 受け口の採用を確定）
- [0008](0008-fakelight-point-origin-and-bounds-removal.md)：`FakeLight`（Point）の `Bounds` 基準廃止と `Origin + Offset` 化（Particle 等での基準点供給に本記録のコンポーネントを利用）

## 帰結

- [DESIGN.md](../../DESIGN.md) の「1. 設計原則」「3. シェーダー構成と処理パイプライン」「4. 専用シェーダー変換（ベイク）設計」「6. モジュール構成と責務境界」へ反映した。
- [docs/features.md](../features.md) の「2. 前提」「3.1 シェーダー基盤・CustomData 供給・描画環境」「3.2 専用シェーダー変換・一括管理・一致検査・公開 API」「3.4 表現拡張・省メモリ最適化」へ反映した。
- [ROADMAP.md](../../ROADMAP.md) の Phase 0 および Phase 1 作業項目へ反映した。
