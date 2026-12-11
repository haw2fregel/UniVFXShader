# 0010: Particle 標準 Vertex Streams を仮想ストリーム窓と定型ペアで統合し最低対応を Unity 2022.3.22f1 とする

- accepted
- @12-12

## 背景

[0005](0005-bake-first-and-customdata-workflow.md) と [0007](0007-external-input-components-and-single-particle.md) で Particle CustomData や外部入力コンポーネントの受け口を定めたが、Unity 標準の `ParticleSystemVertexStream` には `AgePercent`・`StableRandom`・`Center`・`Speed` / `Velocity`・`PercentageAlongTrail`・`AnimFrame`・`InvStartLifetime`・`Rotation`・`Size` 等の有用な頂点ストリームがある一方、従来のシェーダーでは利用者が `ParticleSystemRenderer` の Custom Vertex Streams 一覧を手動で並べ、`TEXCOORD` 番号のずれを自己管理する必要があった。

また、20 種以上の標準ストリームをすべて固定の `TEXCOORD` 位置に常設すると GPU の頂点補間枠（`TEXCOORD0..7`）を超過する。一方で、各パラメータに 2 枠目の入力と合成演算（加算・乗算）を持たせる案も検討したが、現行でも `_Data` 選択プロパティが 56 成分あり v2 拡張後に 200 成分超へ肥大化するうえ、個体差カーブ等の合成は Particle 標準 `CustomData` モジュールの `Random Between Two Constants / Curves`（単体メッシュでは外部入力コンポーネントや `SingleParticle` 側の乱数・カーブ）で表現できる。さらに 1 つの `ParticleSystem` で本体と Trails に別マテリアルを割り当てる場合、Trails 専用の `SetActiveTrailVertexStreams` API は Unity `2022.3.11f1` で追加されており、初期 `2022.3` パッチ（`2022.3.0`〜`2022.3.10`）との境界を明確にする必要があった。

## 決定

- **単一選択の維持と定型ペアへの限定**：各パラメータの入力選択は従来どおり単一選択を維持し、① 個別機能側の専用コードを増やさず単体で直結できる標準ストリーム（`AgePercent`［`TimeMap` 時間軸を含む］・`StableRandom`・`VaryingRandom`・`Center.xyz`［`FakeLight` Point `Origin` 直結］・`Speed` / `Velocity.xyz`・`AnimFrame`＋`AnimBlend`［`Texture2DArray` Slice と補間直結］・`MeshIndex`・`NoiseImpulse`）、② `InitUV` に集約する UV ソース・補正 3 種（`Trail 0-1 UV`［`PercentageAlongTrail` × `UV0.y`］・`Rotation` による回転キャンセル UV・`Size` によるサイズ追従 UV）、③ `CustomData` カーブ単体では作れない物理・幾何計算の定型ペア（`AgePercent ÷ max(InvStartLifetime, ε)` による個体経過秒数 `Particle Time`、および `Center`＋`Size`［＋`Rotation`］によるビルボード球面フェイク法線と回転打ち消し）を採用する。
- **仮想ストリーム窓と自動同期（Streams 管理ゼロ）**：各パラメータには物理 `TEXCOORD` 番号ではなく意味の論理 ID を保存し、汎用シェーダーに設ける数本の `TEXCOORD` 仮想ストリーム窓へ割り当てる。親子 Material Variant はベイク後に単一の専用 `.shader` を共有するため、ストリーム窓の割り当ては **親子 Variant ツリー全体の使用ストリーム合算** で決定し、専用ベイク前後で使用中成分の `TEXCOORD` 受け口位置を詰め直さず維持する（編集中の追加で既存参照がずれにくい末尾追加・明示再同期の扱い、および `TEXCOORD` ではなくコンパイル時固定の `UNITY_PARTICLE_INSTANCE_DATA` 構造体で届く Mesh Particle Procedural Instancing との経路切り分けは Phase 1 詳細設計で確定する）。ヒエラルキー上で Particle 選択中は入力選択と同時に `ParticleSystemRenderer` の本体用（`SetActiveVertexStreams`）または Trails 用（`SetActiveTrailVertexStreams`）を Undo 対応で自動同期し、`.mat` 単体編集や未開 Prefab とのずれは 1 クリック同期および一括診断・修復ツールで揃える（上限超過時は同期前に理由を示して変更しない）。
- **最低対応バージョンの `2022.3.22f1` 明記**：一般の Unity 開発が Unity 6 以降へ移行している現状と VRChat 現行正式環境（`2022.3.22f1`）に合わせ、`package.json` の最低対応指定を `"unity": "2022.3", "unityRelease": "22f1"` とし、全対応環境で `SetActiveTrailVertexStreams` による本体／Trails 独立ストリーム管理を標準前提とする（[0004](0004-target-environments-and-distribution.md) の `2022.3` 系下限を具体化）。
- **計算段階のベイク時最適化の限定方針**：任意の計算を自動で頂点段階へ移動する仕組みは設けず、個体内で値が一致し描画結果が変わらないと事前に定めた安全な箇所（時間軸・Slice・補間重み・LOD を含め同一値を読める条件を満たす場合の `_TimeMap` 頂点段階サンプリング、既存の非 Bend かつピクセル依存入力を含まない場合の `UVTransform` 頂点計算、Canvas 端原点 BendUV）に限定して頂点段階へ寄せる。

## 採用しなかった案

- **全パラメータに 2 枠目の入力と加算／乗算ミキサーを追加する案**：定数バッファ（`_Data` 群）と Inspector 項目が大幅に肥大化する一方、主用途である個体差カーブや範囲ランダムは Particle `CustomData` の `Two Constants / Curves` 等で既に実現できるため採用しない。
- **20 種以上の標準ストリームをすべて固定の `TEXCOORD` 番号へ常設する案**：合計 40 成分前後となり GPU の頂点補間レジスタ上限（`TEXCOORD0..7`）に収まらないため採用しない。
- **Unity `2022.3.0`〜`2022.3.10` 向けのレガシー分岐を維持する案**：VRChat 現行正式版が `2022.3.22f1` であり初期パッチを維持する実益がないため、`unityRelease: "22f1"` に揃えて分岐を持たない構成を採る。

## 関連判断

- [0004](0004-target-environments-and-distribution.md)：対応環境と配布チャネル（本記録で `2022.3` 系の最低パッチを `22f1` に具体化）
- [0005](0005-bake-first-and-customdata-workflow.md)・[0007](0007-external-input-components-and-single-particle.md)：Bake-First と CustomData・外部入力ワークフロー
- [0008](0008-fakelight-point-origin-and-bounds-removal.md)：`FakeLight`（Point）の `Origin + Offset` 化（本記録の `Center.xyz` 直結によりスクリプト無しのビルボード Particle でも個体中心基準の点光源が成立）

## 帰結

- [DESIGN.md](../../DESIGN.md) の「2. 対応環境と配布チャネル」「3. シェーダー構成と処理パイプライン」「4. 専用シェーダー変換（ベイク）設計」へ反映した。
- [docs/features.md](../features.md) の「1. 目的」「3.1 シェーダー基盤・CustomData 供給・描画環境」「3.2 専用シェーダー変換・一括管理・一致検査・公開 API」「3.4 表現拡張・省メモリ最適化」へ反映した。
- [docs/development.md](../development.md) の「開発・検証対象環境」および [ROADMAP.md](../../ROADMAP.md) の Phase 1〜3 作業項目へ反映した。
