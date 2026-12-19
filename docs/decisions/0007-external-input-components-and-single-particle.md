# 0007　外部入力と予約枠

accepted

> 外部入力コンポーネント群（Particle / MPB / Mesh / SingleParticle）と MPB 予約枠を採用する

## 背景

[0005](0005-bake-first-and-customdata-workflow.md) で Animation 等からの動的制御を CustomData 経由へ集約し `MeshRenderer` 用 CustomData コンポーネントの追加を決定した（`TrailRenderer` 等への `MaterialPropertyBlock` 受け口は Phase 1 検討として保留していた）。その後の実機検証と設計検討により、以下の課題と要件が明確になった。

- **`ParticleSystem`**<strong> への外部値同期需要</strong>：`ParticleSystem` ではスクリプト値や `Transform.position` など `AnimationClip` から直接扱えない値を `ParticleSystem.customData` モジュールへ流し込む需要がある（同じマテリアルの Particle 同士でバッチングを維持したまま反映できる）。なお、モジュールへの設定と描画時の `ParticleSystemRenderer` 側 Custom Vertex Streams 有効化は別操作となる。
- **`additionalVertexStreams`**<strong> 非対応 Renderer と頂点 8 枠の上限</strong>：`TrailRenderer` / `LineRenderer` / `SkinnedMeshRenderer` には `additionalVertexStreams` が存在せず、また Particle の頂点 CustomData（`Custom1` / `Custom2` 計 8 枠）は Color（4 枠）等を併用すると連続した 3 枠を確保できないことが多い。
- **単体メッシュ駆動（「1 粒 Particle」代替）の需要**：単体メッシュのエフェクトを `ParticleSystem` と同期再生したい場合、同期再生・寿命カーブ・ランダム・進行方向ストレッチビルボードを実現するためだけに「1 粒だけの `ParticleSystem`」を作る運用が発生していた。

## 決定

- **[0005](0005-bake-first-and-customdata-workflow.md) で保留していた MPB 外部入力受け口の採用を確定** し、uGUI 用の `UniVFXSetupCanvasUV` に加えて以下 4 種のランタイムコンポーネントを `Assets/UniVFX/Runtime/Script/` に新設する。共通の入力機能として、スクリプトからの `SetValue`、起動時（`Awake` 等）の `RandomValue` 自動生成、`Transform.position`（ワールド座標）および移動速度ベクトル（`Velocity`）の流し込みを扱えるようにする。
    1. **Particle CustomData 同期コンポーネント**：標準の Particle Custom Vertex Streams 入力を維持したうえで、`ParticleSystem.customData` モジュールへ外部値や `Transform.position` を流し込む任意の書き込み手段として提供する（既存チャンネル設定の保持および Renderer 側ストリーム不足の検出・修復は既存の診断・修復機能と連携する）。
    2. **MPB 外部プロパティ入力コンポーネント**：シェーダー側に事前確保した複数本の外部入力用 `Vector4` プロパティ枠へ `MaterialPropertyBlock` で入力し、マテリアルの入力元スロット指定と組み合わせて `TrailRenderer` / `LineRenderer` / `SkinnedMeshRenderer` および頂点 CustomData 8 枠超過時の補助に対応する。なお、MPB を使用する Renderer は Unity の仕様上 URP の SRP Batcher 対象外となるため、MPB 非併用構成と併用構成でバッチング保証範囲を区別する。
    3. **Mesh CustomData 注入コンポーネント（Animation / スクリプト駆動）**：Animator / Timeline / `SetValue` 等から `MeshRenderer` へ `additionalVertexStreams` で頂点ストリームを注入し SRP Batcher を維持する（既存 `additionalVertexStreams` がある場合の共存／見送り・無効化時復元は Phase 1 で確定する）。
    4. **`SingleParticle`**<strong> コンポーネント（</strong>**`ParticleSystem`**<strong> 同期再生の単体メッシュ駆動）</strong>：親等の `ParticleSystem` と再生・停止・時刻スクラブを同期（単体再生も可）し、寿命カーブ・ランダム・サイズ・回転・移動方向ストレッチ・CustomData を単体メッシュへ反映する（反映方式の 3 方式分離は [0009](0009-single-particle-simulation-modes.md) で定義する）。
- **MPB 外部入力用予約枠のベイク自動保持**：専用シェーダーへベイクする際、使用中の予約枠（親子 Material Variant の合算参照を含む。なお入力元セレクタ自体はベイク時に確定し実行時切替・ベイク保護の対象外とする）は手動の保護指定なしで動的に保持し、どこからも参照されない未使用枠のみを除去する。
- **VRChat 環境での適用境界**：独自ランタイムスクリプトが禁止される VRChat PC アバターでは上記 4 コンポーネントは使用できないため、標準 Particle Custom Vertex Streams またはベイク保護プロパティ／予約枠の Animator 直接駆動を案内し、Udon が利用できる VRChat ワールドとは経路を区別する。

## 採用しなかった案

- <strong>MPB 外部入力枠を導入せず </strong>**`additionalVertexStreams`**<strong> だけで全 Renderer を賄う案</strong>：`TrailRenderer` / `LineRenderer` / `SkinnedMeshRenderer` には `additionalVertexStreams` API が存在せず、頂点 CustomData 8 枠を超過するケースも救済できないため採用しない。

## 関連判断

- [0005](0005-bake-first-and-customdata-workflow.md)：Bake-First と CustomData 基本方針（本記録で保留だった MPB 受け口の採用を確定）
- [0008](0008-fakelight-point-origin-and-bounds-removal.md)：`FakeLight`（Point）の `Bounds` 基準廃止と `Origin + Offset` 化（Particle 等での基準点供給に本記録のコンポーネントを利用）
- [0009](0009-single-particle-simulation-modes.md)：`SingleParticle` の 3 反映方式（`Transform` / `Mesh` / `GPU Simulate`）の分離

## 帰結

- [DESIGN.md](../../DESIGN.md) の「1. 設計原則」「3. シェーダー構成と処理パイプライン」「4. 専用シェーダー変換（ベイク）設計」「6. モジュール構成と責務境界」へ反映した。
- [docs/features.md](../features.md) の「2. 前提」「3.1 シェーダー基盤・CustomData 供給・描画環境」「3.2 専用シェーダー変換・一括管理・一致検査・公開 API」「3.4 表現拡張・省メモリ最適化」へ反映した。
- [ROADMAP.md](../../ROADMAP.md) の Phase 0・Phase 1・Phase 2 作業項目へ反映した。
