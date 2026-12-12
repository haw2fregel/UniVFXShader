# ROADMAP（UniVFXShader）

これから実装するマイルストーンの計画と、現在の進行状況を一箇所で管理するドキュメントです。

- 現在の状態: `v2.0.0` Phase 0 完了 ／ Phase 1 着手前

> **ここにあるのは暫定の計画であり、確定した設計ではありません。**
> Phase の内容・順序・完了条件は、作業を進める中で見えた状況に合わせて変更して構いません。確定した判断は [docs/decisions/](docs/decisions/) に、現在有効な設計は [DESIGN.md](DESIGN.md) に記載します。
> マイルストーンのリリース完了時は、完了済み Phase の作業チェックリストを残さず、変更履歴を [CHANGELOG.md](CHANGELOG.md) へ引き渡して次期マイルストーンへ切り替えます。

## 進行中のマイルストーン: v2.0.0

### Phase 0: 準備と設計土台の整備 :完了

- [x] `v2.0.0` ブランチ作成と AI 作業用テンプレートの取り込み
- [x] `DESIGN.md`・`docs/features.md`・判断記録（`docs/decisions/0001`〜`0013`）・実装／テスト規約の整備

### Phase 1: 純 HLSL 単一正本化・VRChat 土台・CustomData 拡張・識別子刷新

- [ ] VFXGraph（`UniVFXGraph`）撤去、`package.json` の `com.unity.shadergraph` 依存撤去と最低対応 `"unity": "2022.3", "unityRelease": "22f1"` 指定
- [ ] コンパイル時条件と実行時条件を区別した HLSL 単一正本マクロ境界、第 2 UV（`Mesh.uv2`）・パーツ別変形 UV（`Pivot.xyz + PartRandom`）・親子 Variant ツリー合算の仮想ストリーム窓（標準 Particle Vertex Streams 直結・定型ペア／未変換基本入力前処理［`Particle Time` / Trails 経路の未変換 `Trail 0-1 UV` 成分 / ビルボード球面フェイク法線＆回転打ち消し］・ベイク前後 `TEXCOORD` 位置維持）が衝突しない頂点入力割り当てと評価段階付き入力元マトリクス一覧表（`Spatial Field`・`Composite A / B` の一方向依存・親子 Variant 実効設定での段階制約検証・場所依存入力の補間後フラグメント評価条件と `_TimeMap`・フラグメント描画用 `UVTransform` の安全な頂点段階計算条件を含む）、環境別の動的入力（Particle CustomData 同期・事前確保 `Vector4` プロパティへの MPB 入力［複数マテリアル既存 MPB との共存・無効化復元を含む］・Animation 駆動用 Mesh CustomData 注入［既存 `additionalVertexStreams` 共存・復元を含む］・`ParticleSystem` 同期再生対応の `SingleParticle`［`Transform Simulate` / `Mesh Simulate`（`isReadable`・Player 不可時案内や別方式切替・共有メッシュ非破壊分離） / `GPU Simulate`（3D 頂点変形パイプライン順序・`Renderer.localBounds` 保証）の 3 方式、各方式の CustomData 経路と SRP Batcher 維持条件、親停止種別と同一再生中乱数再利用／新規再生再抽選境界］および共通の `SetValue` / `Awake` RandomValue / `Transform.position`・`Velocity`［座標系・単位・時計基準・初回／停止後履歴・シーク／ゼロ速度］入力、VRChat PC アバター／ワールドの実行可能経路整理）、GPU Instancing / Mesh Particle Procedural Instancing（`UNITY_PARTICLE_INSTANCE_DATA` 経路切り分け）/ SPS-I の共通設計と新旧識別子対応表確定
- [ ] 全 8 シェーダーの純 HLSL 化と既存 HLSL 計算モジュールの関数化リファクタ（旧 `.shadergraph` 6 種の削除前 v1.1.1 既定値スナップショット抽出・`.meta` GUID 引き継ぎ・旧ローカル `fileID`／Variant 境界復元仕様の確定、URP 4 種への `PackageRequirements` 指定、コンパイル時間・サンプラー枠に関わるバリアント整理）
- [ ] 数値安全性と基本品質の改善（0 除算・`NaN`・モバイル未定義動作の排除、定数精度・接空間符号修正、全色プロパティの `[HDR]` 統一、Canvas 非 Polar 途中原点 BendUV の分岐・ベイク最適化解決、BRP 変形後座標・Gradation Repeat・FakeLight 初期挙動統一、および FakeLight 点光源の `Bounds` 基準廃止→`Origin`［Object 原点／`Particle Center`／外部入力の個別成分スロット］＋`Offset` 統一）

### Phase 2: 単一正本ベイク生成器・Editor UX・一括移行・一致検査・公開 API

- [ ] C# 側の数式文字列二重管理を廃止し、宣言スキーマ＋`#define` 束縛（Renderer 供給入力・仮想ストリーム窓の使用中 `TEXCOORD` 位置維持・確定 OFF でない利用先から `TimeMap` 経由を含め到達可能な `Composite A / B` 枠と MPB 予約枠の自動保持および未参照枠／専用 Stream 除去・汎用復帰時の上書き値復元・親子間固定セレクタ衝突診断・ベイク保護対象・親子 Material Variant 合算ベイクの保持を含む）＋正本 HLSL インライン展開による自己完結 `.shader` ベイク生成器へ刷新（`Assets/UniVFXGenerated` 既定出力・同一 Variant ツリー一単位での GUID 保全再ベイク／復帰と無関係参照の上書き防止・正本 HLSL 内容ハッシュによる再ベイク検出・未ベイク検出・未使用テクスチャクリア）
- [ ] 変換前後の HDR ピクセル一致検査ツール（線形 float RGBA・非有限値検出）の整備
- [ ] `Surface Type` 切替（非対応区画の非表示・プロパティ引き継ぎ）・複数マテリアル選択編集・Material Variant 対応と Inspector 共通整理
- [ ] v1→v2 一括移行・再ベイクツール（旧 `.shadergraph` の v1.1.1 既定値スナップショット表による `m_Shader` / `m_Parent` 復元・実親 `.mat` を持つ Material Variant の上書き境界維持・旧 `_TimeSpeed` 一組移行・旧物理番号から論理 ID 移行時の参照 `ParticleSystemRenderer` 並び走査と不一致時プレビュー保留・旧 `FakeLight` Point の `Origin = Object` 初期化と位置ずれプレビュー警告・専用ベイク済みマテリアル・一括ベイク対応）と Particle（本体 `SetActiveVertexStreams`／Trails `SetActiveTrailVertexStreams` 自動同期・GPU Instancing 同一 Shader 共有エラー／本体・Trails 混在／元 Mesh UV・補間枠上限／`AnimFrame` 直結 `Tiles != 1×1` の一括診断）／Trail／Canvas チャンネル自動診断・修復
- [ ] C# Editor Public API・プロパティ名定数公開、VRChat アバター向け等のメッシュ（`Pivot`・静的 CustomData・拡張 `Mesh.bounds` 焼き込み・分割済みベースメッシュ生成）／`AnimationClip` ベイク補助、Texture Picker（`None` 空解除・Array Slice 選択）、Canvas 対応 UV Editor、公開 API ベースの自前 TimeMap 4 カーブエディタ、簡易素材生成と可視化強化

### Phase 3: 表現拡張・省メモリ最適化（ベイク後負荷基準）

- [ ] Mask Texture 2 枠化（Mask 1 / Mask 2・Alpha 単体適用）、GradationMap（個別 Gradient 着色・最終段 LUT 着色）、`Texture2DArray`（`TimeMap` を含む全欄対応・`TimeMap` 自身の Slice からは自己参照を除外した `Material` / `CustomData`・標準 Particle Streams（`AnimFrame`＋`AnimBlend`・`MeshIndex` 等）/ `Time` / `TimeMap` 駆動）と前後フレーム／スライスの重みブレンド補間、FlowMap、AudioLink（外部パッケージ非依存）の設計と実装
- [ ] 3D 頂点変形拡張（パーツ別頂点変形［`Pivot.xyz + PartRandom` 焼き込み・`PartProgress` / `PartRandom` 入力公開］・2 点間曲線［ムチ］メッシュ変形［3 次曲線・太さテーパー・基準 Up フレーム輸送による 3D 断面＆カメラ向きリボン両対応］）、正規化空間入力 `Spatial Field`（`Sphere` / `Plane・Height` / `Camera` × `Pixel / Center` × 動的 `Start → End`）、共有スカラー入力 `Composite A / B`（2 枠・一方向依存・要素別 `OneMinus` / `Scale`・4 演算・4 出力モード）、第 2 UV（`Mesh.uv2`）・Object / Local Position UV（3 面）・オブジェクト追従 Screen UV・Particle UV 補正 3 種（`Trail 0-1 UV` / 回転キャンセル / サイズ追従）、項目別 Time Speed（旧固定 8 択統合）・`Particle Time`・TimeMap 時間軸＆チャンネル別 Speed・外部時刻入力、ビルボード球面フェイク法線＆回転打ち消し、RGBA チャンネル指定・同一条件サンプル統合、Dissolve リニア閾値、および構想候補（背景屈折、Dither Fade、RGBA 別 Distortion、簡易 Lit、交差発光、SDF 共有・勾配法線 等）の採否確定と実装

### Phase 4: 配布整備・Web ドキュメント刷新・検証

- [ ] スタータープリセット・配布原本 `Samples~` の v2 刷新と `Assets/Tests/` の自動テスト整備
- [ ] GitHub（UPM / Releases `.unitypackage`）・VCC（VPM）・BOOTH・Unity Asset Store の 4 系統配布ビルド整備と、現行 `DOCUMENTATION.md` に代わる Web ドキュメント・移行ガイド（旧 `.unitypackage` ベイク資産の更新前保護手順を含む）整備
- [ ] Unity `2022.3.22f1` / `6000.0.67f1`（Mock HMD 等を用いたゴーグル無し SPS-I・VRChat PC／Quest ワールド・SDK 制限検証）・`6000.3` LTS・`6000.6` での通常検証、および `6000.7` 以降（Experimental CoreCLR Desktop Player ビルド）での先行互換検証

## 今後の検討候補（v2.1 以降）

- Quest アバター向け VRChat SDK Mobile マテリアルへの単一テクスチャベイク出力
- VAT（Vertex Animation Texture）、オプティカルフロー（Motion Vector マップ）を用いたフレーム補間
- シェーダー単独の疑似パーティクル、テクスチャ Alpha からのタイトメッシュ自動生成ツール
