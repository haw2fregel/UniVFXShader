# 0009　SingleParticle の3方式

accepted

> SingleParticle の反映方式を Transform / Mesh / GPU Simulate の 3 種に分離する

## 背景

[0007](0007-external-input-components-and-single-particle.md) で「1 粒だけの `ParticleSystem`」を代替する単体メッシュ駆動コンポーネント（`SingleParticle`）の採用を決めたが、サイズ・回転・位置オフセット・Billboard / Stretched Billboard の反映手段には以下のトレードオフがある。

- 描画対象の `Transform` を直接更新する方式は最軽量で SRP Batcher も保てる一方、外部の移動スクリプトやプレハブ配置スケールと `Transform` が競合し、Editor スクラブでシーン差分を残しやすい。
- `Transform` を空けたまま CPU で頂点編集する方式は 4 頂点 Quad 等の低頂点メッシュなら軽量かつ SRP Batcher 互換を維持できるが、高頂点メッシュでは毎フレームの頂点コピーとバッファ転送が重くなり、VR 両目ステレオ（SPS-I）や複数カメラごとの厳密な Billboard 向きも CPU だけでは表現しきれない。また `Mesh.isReadable` が無効なインポートメッシュでは Player ビルドで元頂点を読めない制約がある。
- GPU 頂点変形（シェーダー側 Billboard / Stretched Billboard 連動）は高頂点メッシュや VR 両目ステレオ・複数カメラでも軽量に破綻なく描ける一方、MPB 経由で駆動する場合は URP の SRP Batcher から外れ、変形後の画面端カリング防止（`Renderer.localBounds` 等）も別途必要になる。

## 決定

- **共通コアと 3 反映方式の分離**：`SingleParticle` の寿命管理・乱数・カーブ評価・親 `ParticleSystem` との時刻同期は共通化し、反映方式のみを以下の 3 種に分離する。利用制約を満たす中で負荷の小さい方式を選択する方針とする。
    1. **`Transform Simulate`**：描画対象の `Transform` を操作できる場合の第一候補（描画専用の子 `Transform` 指定も検討）。頂点編集やシェーダー側の追加変形を必要としない。
    2. **`Mesh Simulate`**：`Transform` を維持したい低頂点数メッシュ向け。CPU で頂点を編集し、SRP Batcher 互換を維持する。
    3. **`GPU Simulate`**：`Transform` を維持したい高頂点数メッシュ、および VR 両目ステレオ（SPS-I）・複数カメラごとの Billboard が必要な場合向け。シェーダー側の 3D 限定 Vertex Billboard / Stretched Billboard と連動する（MPB 経由で駆動する場合は SRP Batcher 対象外となる）。
- **Phase 1 で確定する詳細境界**：各方式における CustomData の受け渡し経路と SRP Batcher 維持条件（形状更新と CustomData 経路の組み合わせ）、`Mesh Simulate` で `Mesh.isReadable` を満たさない場合の案内および別方式への切替条件・共有メッシュ非破壊のインスタンス分離と復帰、親の停止種別（`StopEmitting` / `StopEmittingAndClear`）・一時停止・同じ再生中の乱数再利用と新規再生再抽選の境界、および `GPU Simulate`／Billboard の描画判定用 `Renderer.localBounds` 保証方針は Phase 1 で確定する。

## 採用しなかった案

- **GPU 頂点変形のみに一本化する案**：4 頂点 Quad 等の低頂点メッシュでも常に MPB やシェーダー側変形コストを負うことになり、軽量な `Transform` / CPU 頂点編集の利点を失うため採用しない。
- **`additionalVertexStreams`**<strong> への毎フレーム注入のみに一本化する案</strong>：高頂点メッシュで毎フレーム全頂点コピー・転送が発生し、VR 両目ステレオでのカメラ別 Billboard も満たせないため採用しない。

## 関連判断

- [0007](0007-external-input-components-and-single-particle.md)：外部入力コンポーネント群（`SingleParticle` を含む 4 コンポーネントの採用と MPB 予約枠）

## 帰結

- [DESIGN.md](../../DESIGN.md) の「3. シェーダー構成と処理パイプライン」へ反映した。
- [docs/features.md](../features.md) の「3.1 シェーダー基盤・CustomData 供給・描画環境」へ反映した。
- [ROADMAP.md](../../ROADMAP.md) の Phase 0・Phase 1 作業項目へ反映した。
