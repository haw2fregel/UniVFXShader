# 機能要件と使い方

目的から必要な機能を導き出し、新しい設計案を「この一覧の機能がすべて無理なく乗るか」で評価するためのドキュメントです。

上から下へ順に導出する構成になっており、目的があり、使われ方を想定し、それに基づいて必要な機能を決めます。

- 設計レビューの判定対象

> **必要な機能は漏れなく記載します。**

> 「後で考える」として一覧から外した要件が、リリース後に設計の土台を壊すことがあります。構想段階のものは「構想段階」と明記して載せ、判定できるだけの情報が無ければ `:判定できない` と書いて一覧に残します。

**このファイルには進捗を書きません。** どこまで実装したかは ROADMAP.md の一箇所だけで管理します。二箇所で同じ状態を持つと、片方だけ更新した時にどちらが正しいか分からなくなるためです。　[参照](./uv2-roadmap.md)

## 1\. 目的

- 高度な VFX 表現を、外部ツールへの往復（特殊な素材制作や外部 DCC でのボーン／メッシュアニメーション持ち込みを含む）を最小限にして Material Inspector 中心で手軽に作れるようにする。
- 汎用シェーダーでの制約のない表現試行と、専用シェーダーへのベイク（標準の仕上げ手順）による実行時の描画軽さを両立する。
- VRChat（Built-in RP / VCC）と通常の Unity 開発（URP / Built-in RP / uGUI Canvas）、および Unity `2022.3.22f1` から Unity 6（将来の CoreCLR ランタイム先行検証を含む）まで単一パッケージで使える完成済み VFX シェーダーを提供する。

### 約束しないこと

- 汎用シェーダーをベイクせずそのまま本番で使い続ける運用での最小負荷は約束しない（本番負荷は専用シェーダーへベイクした状態で保証し、汎用側の負荷を理由に表現機能を削らない）。
- 任意の機能ノード接続や、後段の計算結果を前段へ戻す循環依存、またはテクスチャを持つ機能の中にさらに別テクスチャ機能を際限なく入れ子にする自由構築型シェーダー基盤は目指さない。
- 複数の生成・加工工程を自由にスタックして複雑なテクスチャを構築する本格的なプロシージャル素材制作ツールの代替は目指さない。
- アバター全身用の総合 PBR シェーダーの代替は目指さない。

## 2\. 前提（誰が、どう使うか）

- **U1 :中心** VRChat / Unity の制作者が、手持ち素材またはプリセットと簡易素材生成・ベースメッシュ生成からエフェクトを作成し、環境に応じた動的入力（標準 Particle Vertex Streams の自動同期、一般 Unity の外部入力コンポーネント群［Particle 同期 / MPB / Mesh 注入 / `SingleParticle`］、VRChat アバターの Animator 保護プロパティ／予約枠駆動と `.mesh`・`.anim` ベイク補助、VRChat ワールドの Udon 等）と Material Inspector で見た目・頂点変形・空間反応・場所や個体ごとの時間差演出を調整したうえで、通常の仕上げ手順として専用シェーダーへベイクして軽量化する。
- **U2** v1 利用者が、既存の汎用マテリアル・専用ベイク済みマテリアルを v2.0.0 へ一括移行・再ベイクする。
- **U3** 利用者や外部自動化ツールが、C\# Editor Public API 経由でマテリアル設定・ベイク・復帰・未ベイク検出・変換前後の描画一致検査・Vertex Streams 診断をバッチ処理する。

## 3\. 必要な機能

### 3.1 シェーダー基盤・CustomData 供給・描画環境（U1）

- **純 HLSL 単一正本ベースの 8 シェーダー構成**：URP 4 種（Transparent / Opaque / Cutout / Canvas）と Built-in RP 4 種（BRPTransparent / BRPOpaque / BRPCutout / BRPCanvas）を `com.unity.shadergraph` 非依存の純 HLSL で提供し、汎用シェーダーと専用ベイクシェーダーが同一の `.hlsl` 計算ロジックを共有する単一正本構造とする。URP 用には `PackageRequirements` を指定し、Built-in RP 環境でもエラーなく共存させる。
- **横断 CustomData / 標準 Particle Streams（仮想ストリーム窓・自動同期）/ 外部入力とランタイム制御コンポーネント群**：各パラメータの入力選択は単一選択を維持し（入力元セレクタ自体はベイク時に確定し実行時切替・ベイク保護の対象外）、Particle CustomData・標準 Particle Vertex Streams（物理スロット番号ではなく論理 ID で保存し、親子 Material Variant ツリー合算で数本の `TEXCOORD` 仮想ストリーム窓へ自動割り当て・専用ベイク前後で使用中 `TEXCOORD` 位置を維持） / 事前確保した外部入力用 `Vector4` プロパティ（MPB・専用ベイク時は使用中枠を自動保持し未使用枠のみ除去）/ Time（および個体経過秒数 `Particle Time`）/ TimeMap（`AgePercent` や `Composite A・B` 等の時間軸選択を含む）/ AudioLink / 正規化空間入力 `Spatial Field` / 共有スカラー入力 `Composite A・B` / パーツ別変形の `PartProgress`・`PartRandom` を統一した選択口から各パラメータへ渡せる構造とする。Particle 標準ストリーム連携では、ヒエラルキーで Particle 選択中に入力選択と同時に `ParticleSystemRenderer` の本体用（`SetActiveVertexStreams`）および Trails 用（`SetActiveTrailVertexStreams`、最低対応 `2022.3.22f1` 以降で独立管理）を Undo 対応で自動同期し、① 値直結（`AgePercent`・`StableRandom`・`VaryingRandom`・`Center.xyz`・`Speed` / `Velocity.xyz`・`AnimFrame`＋`AnimBlend`［未変換 `0..1` UV 前提・`Tiles != 1×1` 自動診断付き］・`MeshIndex`・`NoiseImpulse`）、② `InitUV` 集約の UV 補正（`Trail 0-1 UV`［`PercentageAlongTrail` × `UV0.y`］・`Rotation` 回転キャンセル UV・`Size` サイズ追従 UV）、③ 入口の定型ペア（`Particle Time`［`AgePercent ÷ max(InvStartLifetime, ε)`］・`Center`＋`Size`［＋`Rotation`］によるビルボード球面フェイク法線＆回転打ち消し）を提供する。一般 Unity 開発では、標準の Particle Custom Vertex Streams および uGUI 用の `UniVFXSetupCanvasUV`（親 `Canvas.additionalShaderChannels` の該当ビット有効化・既存ビット保持を含む）に加えて、共通入力機能（`SetValue`・起動時 `RandomValue` 生成・`Transform.position` / 移動速度 `Velocity` 流し込み）を備えた以下 4 種のランタイムコンポーネントを提供する（`Velocity` の座標系・単位・差分を取る時計基準・初回／停止後の履歴扱い・シーク／ゼロ速度・視線平行時の扱いは Phase 1 で確定）。
    1. **Particle CustomData 同期**：標準の Particle Custom Vertex Streams 入力を維持したうえで、`ParticleSystem.customData` モジュールへ外部値や `Transform.position` を流し込む任意の書き込み手段として提供する（既存設定の保持および Renderer 側ストリーム不足は自動診断・修復と連携する）。
    2. **MPB 外部プロパティ入力**：事前確保した外部入力用 `Vector4` プロパティ枠へ `MaterialPropertyBlock` で入力し、`TrailRenderer` / `LineRenderer` / `SkinnedMeshRenderer` や頂点 CustomData 8 枠超過時の補助に対応する（MPB 併用時は SRP Batcher 対象外。既存 MPB を持つ複数マテリアル Renderer での Renderer 単位／マテリアル単位の対応範囲・既存プロパティ維持・無効化時復元は Phase 1 で確定）。
    3. **Mesh CustomData 注入（Animation / スクリプト駆動）**：Animator / Timeline / `SetValue` 等から `MeshRenderer` へ頂点ストリームを注入し SRP Batcher を維持する（既存 `additionalVertexStreams` がある場合の共存／見送り・無効化時復元は Phase 1 で確定）。
    4. <strong>`SingleParticle`</strong><strong>（</strong>**`ParticleSystem`**<strong> 同期再生の単体メッシュ駆動）</strong>：「1 粒だけの `ParticleSystem`」を作らずに単体メッシュを駆動できるよう、親等の `ParticleSystem` と再生・停止・時刻スクラブを同期（単体再生も可）し、寿命管理・乱数・カーブ評価・時刻同期を共通化したうえで、反映方式を `Transform Simulate`（Transform 操作可の第一候補）・`Mesh Simulate`（Transform 維持の低頂点メッシュ向け、CPU 頂点編集で SRP Batcher 維持）・`GPU Simulate`（Transform 維持の高頂点メッシュ／VR SPS-I・複数カメラ Billboard 向け、シェーダー側 3D 限定 Vertex Billboard / Stretched Billboard 連動、MPB 経由時は SRP Batcher 対象外）の 3 種から選べるようにする（外部入力スロット本数・推奨頂点数基準・描画専用子 Transform 指定・内部コンポーネント境界・各方式での CustomData 受け渡し経路と SRP Batcher 維持条件・親停止種別 `StopEmitting` / `StopEmittingAndClear` と一時停止・同一再生中の乱数再利用と新規再生再抽選の境界・`Mesh Simulate` の `Mesh.isReadable` 条件と Player 不可時の案内／別方式切替・共有メッシュ非破壊分離・`GPU Simulate`／Billboard の `Renderer.localBounds` 保証方針は Phase 1 で確定）。
- **VRChat 環境での動的供給経路の切り分けとアバター向けベイク補助**：独自ランタイムスクリプトが制限される VRChat では、PC アバターは上記 4 コンポーネントを使用できないため、標準 Particle Custom Vertex Streams、ベイク保護プロパティ／予約枠の Animator 直接駆動、および Editor でのアバター向けベイク補助（パーツ別 `Pivot + PartRandom`・静的 CustomData・拡張 `Mesh.bounds` を焼き込んだ `.mesh` 出力と、`SingleParticle` 等の固定シード・固定時間再生結果を `Transform`＋予約枠カーブへ書き出す `.anim` 出力。方式別の対応可否［`Transform Simulate`＋MPB 予約枠はそのまま可、`Mesh Simulate` / `GPU Simulate` / `Mesh CustomData 注入` は `Transform`＋予約枠へ変換して一致確認できる範囲のみ対応し元マテリアル共有を壊さない複製を案内、再生ごとの乱数再抽選・親 Particle の任意停止／シーク追従・動く外部 Transform 終点のリアルタイム追従・変換不能な頂点変形は非対応］と、VRChat Gesture / FX レイヤーのマスク・鏡クローン反映条件を出力前に明示）を組み合わせて提供し、Udon が使える VRChat ワールド（Particle / Animator / Udon MPB 等）と経路を分けて案内する。
- **VRChat（Single-Pass Instanced Stereo）対応**：汎用・専用双方での SPS-I 対応（最低対応 `2022.3.22f1`、PC アバターおよび PC／Quest ワールド対象。Quest アバターは SDK Mobile シェーダー制限のため対象外）、`SoftParticle` / `ScreenPosition` UV の両目ステレオ補正、専用版の `multi_compile_instancing`・Fog 対応。
- **GPU Instancing・バッチングと第 2 UV／パーツ変形 UV 共存の頂点入力整理**：通常の `multi_compile_instancing`、Particle System（Mesh）の Procedural Instancing（`UNITY_PARTICLE_INSTANCE_DATA` 構造体経路と頂点 `TEXCOORD` 仮想ストリーム窓の切り分けを含む）、URP SRP Batcher 互換（および `additionalVertexStreams` 使用時の通常 Instancing / Dynamic Batching 併用制限の切り分け）、uGUI Canvas バッチングへの対応と、3D メッシュの第 2 UV（`Mesh.uv2`）・パーツ別変形焼き込み UV（`Pivot.xyz + PartRandom`）・仮想ストリーム窓が頂点チャンネルを取り合わない共通 Vertex Streams 設計。
- **計算モジュールの関数リファクタ・数値安全性・基本品質統一と計算段階の安全最適化**：Shader Graph 制約だったマクロ全文重複を型付き HLSL 関数へ整理し、0 除算・`NaN` / `Inf`（Bloom 黒潰れ防止）・モバイル GPU 未定義動作（逆順 `smoothstep` 等）・円周率等の定数精度・接空間符号を修正する（既存表現の見た目バランスに関わる式はオプション切替等で互換に配慮）。あわせて全色プロパティの `[HDR]` 指定統一（Linear 色空間整合）、事前確定した安全条件のみに限定した頂点段階計算（個体内で同一値を読める条件を満たす場合の `_TimeMap` 頂点サンプリング、非 Bend かつ場所依存入力［`Pixel` 評価 `Spatial` や UV・頂点カラーを含む `Composite`・`TimeMap` 経由］非参照時のフラグメント描画機能用 `UVTransform` 頂点計算［頂点変形用の `UVTransform` は変形前に値が揃う入力のみで常に頂点評価］、Canvas 非 Polar 途中原点 BendUV の端原点 0 / 1 頂点計算維持＋分岐・ベイク最適化解決）、Built-in RP の頂点変形後 Fresnel / SoftParticle 座標整合、Gradation Repeat・未指定 FakeLight テクスチャの汎用／専用挙動一致、FakeLight 点光源の `Bounds` 基準廃止とワールド空間 `Origin`（`Object` 原点［非 Dynamic Batching の `MeshRenderer` 基準］、`Particle Center` ストリーム［スクリプト無しのビルボード Particle 対応］、または CustomData / MPB の個別成分スロット［枠またぎ・一部固定値対応、UI 一括指定補助］）＋ ワールド空間 `Offset`（`FakeLightParam.xyz`）への統一、過剰なキーワード順列の廃止を行う（汎用版自体の不要負荷削減の優先度は設計時に整理）。
- **3D 頂点変形パイプライン（Vertex Billboard / Stretched Billboard・パーツ別頂点変形・2 点間曲線［ムチ］メッシュ変形、Canvas 対象外）**：
    - **Vertex Billboard / Stretched Billboard**：`MeshRenderer` 等の単体メッシュでも VR 両目ステレオ（SPS-I）や複数カメラで破綻せずカメラ正面向きおよび移動速度ベクトル（`Velocity`）方向への伸縮を行える頂点変形オプション（`SingleParticle` の `GPU Simulate` モードや外部入力コンポーネントからの `Velocity` 入力と連動）。
    - **パーツ別頂点変形**：Editor で独立パーツごとのローカル重心（`Pivot.xyz`）と正規化 `PartID / PartRandom (w)` を頂点 UV へ事前焼き込みし、単一 `MeshRenderer`（1 ドローコール）内でパーツ別の拡縮・回転・飛散を行うとともに、`Progress + Spread`（または高さ・`Origin` 距離順）から算出した `PartProgress` と `PartRandom` を後段の `Dissolve`・`GradationMap`・`Texture2DArray` Slice 等の入力元へ公開する機能。
    - **2 点間曲線（ムチ）メッシュ変形**：外部 DCC でのメッシュアニメーション持ち込みなしにムチ・触手・鎖・曲線ビームを作れるよう、自身の Transform を始点、外部入力（MPB 予約枠／VRChat アバターでは Animator 直接駆動＋ローカル相対座標切替／VRChat ワールドでは Udon MPB）を終点（`Position`・`Forward`）とする 3 次曲線（エルミート／ベジェ）・太さテーパー・しなり波・捻れ防止の基準 Up フレーム輸送により、<strong>3D チューブ／鎖等の断面変形（位置・法線・接線の同時回転）と VR 両目対応カメラ正面向きリボン展開の両方</strong>に対応する頂点変形機能（曲線長に応じた UV スケール補正を含む）。
    - いずれも未使用時は専用ベイクで完全除去する。既存の `VertexAnimation` との変形順序・構造変形同士の排他ルール（曲線リボン展開と既存 Billboard の二重適用防止、および `SingleParticle` の CPU 側変形 `Mesh Simulate` との併用境界を含む）・法線／接線更新と後段への座標引き渡し、画面端カリングを防ぐ `Renderer.localBounds` / 拡張 `Mesh.bounds` 保証方針、およびオブジェクト空間・個別原点を要するパーツ別／曲線変形の保証対象 Renderer（動的・静的バッチング無効の `MeshRenderer`・GPU Instancing Mesh を対象とし、Dynamic Batching・Static Batching［`Batching Static`］・非 Instancing Particle・アバター最適化ツールの自動結合を含む `SkinnedMeshRenderer` を対象外とする境界および子 Variant のみ変形 ON 時を含めた `DisableBatching` タグ・診断方針）は Phase 1 で確定する。

### 3.2 専用シェーダー変換・一括管理・一致検査・公開 API（U1, U2, U3）

- **単一正本 HLSL からの専用シェーダーベイク（親子 Variant 合算対応）・復帰と未ベイク／更新対象検出**：C\# 側で数式を二重管理せず、コンパイル時条件と実行時条件を区別した正本 `.hlsl` に対して真偽確定済みの UniVFX 設定のみを `#define` 束縛・無効ブロック除去し（uGUI `Image` の `_MainTex` や `UNITY_UI_CLIP_RECT`・Stencil 等の Renderer 供給入力、親子 Variant ツリー合算で割り当てた仮想ストリーム窓の使用中 `TEXCOORD` 受け口位置［未使用成分を除いても使用中成分の位置は詰め直さず維持］、親子 Variant ツリー内の確定 OFF でない［有効またはベイク保護フラグにより実行時に有効化され得る］利用先から `TimeMap` 経由を含めて到達可能な `Composite A / B` 枠および MPB 外部入力用予約枠［`.anim` ベイク補助出力を含む外部制御対象を保持し、どの確定 OFF でない機能からも到達しない未参照 `Composite` 枠・予約枠・その枠のみが要求する Stream は子に上書き値が残っていても専用 `.shader` 生成物から完全除去し、汎用シェーダー復帰時は子の `m_Parent` と未参照枠を含む上書き値を維持・復元。各パラメータおよび `Composite` の入力元セレクタ・演算・`OneMinus`・出力モード自体はベイク時確定とし実行時切替・ベイク保護の対象外、`Composite` 枠内では到達枠の数値パラメータ 4 項目のみを動的保持対象とし、親子間で到達枠の固定選択が食い違い単一専用 `.shader` 上で再現できない構成はベイク前に理由を診断表示して無変更］、およびベイク保護対象は自動保持し、親子 Material Variant では到達・有効範囲内で子孫が有効化・上書きしている機能とプロパティ［テクスチャを含む］を親の専用 `.shader` に動的プロパティとして残す合算ベイクを行う）、自己完結した専用 `.shader` を `Assets/UniVFXGenerated`（または `Assets/` 配下の指定先）へ `.meta` GUID を保って出力・復帰・再ベイクできる機能（上書き防止判定では同一 Variant ツリー内の子孫参照と無関係な他マテリアル参照を区別し、親子ツリーを一単位として子の上書きを維持したまま再ベイク・復帰する）。埋め込んだ正本 HLSL 群の内容ハッシュも記録し、未ベイクのマテリアルおよび正本 HLSL 更新で古くなった専用シェーダーを一覧検出・一括ベイクできる導線を備える。
- **変換前後の HDR ピクセル一致検査ツール**：汎用シェーダーと変換後の専用ベイクシェーダーを時刻・外部入力を固定してトーンマップ前の線形浮動小数（HDR float RGBA）バッファへオフスクリーン描画し、許容誤差内の一致と `NaN` / `Inf` 非発生を自動検査・比較できる開発／検証ツール。
- **外部制御プロパティのベイク保護**：推奨の CustomData 駆動以外に、`AnimationClip`・Timeline・`MaterialPropertyBlock`・Udon 等から直接変更するプロパティ・フラグ・テクスチャを定数固定や機能除去・未使用参照クリアの対象から除外できる指定機能。
- **未使用テクスチャ参照のクリア**：無効化した機能（ベイク保護対象を除く）に残っている不要なテクスチャ参照を整理し、アバター容量・ビルドサイズを削減する機能。
- **v1→v2 一括移行・再ベイクツール**：配布原本 `Samples~` は開発側で事前 v2 化したうえで、利用者プロジェクト内の v1 汎用マテリアル（旧 `.shadergraph` 6 種の v1.1.1 既定値スナップショット表による非上書き既定値補完と独立 `.mat` への `m_Shader` / `m_Parent` 復元を含む）・v1 専用マテリアル・実 `.mat` を親とする Material Variant（導入済みサンプルコピーを含み、親先行移行で `m_Parent` と子上書き境界を維持）を、内部識別子綴り修正・`[HDR]` 統一・旧 `_TimeSpeed` 一組移行・旧物理番号（`TEXCOORD1` 等）から論理 ID への移行時におけるプロジェクト内参照 `ParticleSystemRenderer` の既存 Streams 並び走査（参照先ごとに意味が割れる場合や特定不能な場合はプレビュー警告で旧配置維持または手動選択へ保留）・旧 `FakeLight` Point マテリアルの原則 `Origin = Object` 初期化（旧 `_FakeLightParam` の xyz / w および `_FakeLightParam_Data` 動的指定を引き継ぎ、`Bounds` 基準廃止による光源位置ずれ可能性をプレビュー警告と手直し方法で案内）に対応して事前プレビュー付きで一括移行・再ベイクする機能（推奨外の `AnimationClip` 直接駆動書き換えは必須要件外・低コスト時の補助候補）。
- **Particle（本体・Trails）/ Trail / Canvas の頂点・シェーダーチャンネル自動同期・診断と修復**：Particle 編集中の自動同期（本体 `SetActiveVertexStreams`／Trails `SetActiveTrailVertexStreams`）に加え、`.mat` 単体編集・未開 Prefab・GPU Instancing（本体／Trails の同一 Procedural Instancing Shader 共有エラー検出を含む）・本体専用／Trails 専用ストリーム混在時の共通項目位置ずれ・`Texture2DArray` の `AnimFrame` 直結時 `Tiles != 1×1`・元 Mesh UV 上限／Renderer Streams 列／ターゲット別補間枠の上限超過・Flipbook 補間に対して不足や非対応構成を検出し、同期・変更前に理由を表示し、修復可能な構成をワンクリックまたは API から修復（既存設定ビットは保持）する機能。
- <strong>VRChat アバター向け等のメッシュ（</strong>**`.mesh`**<strong>）／Animation（</strong>**`.anim`**<strong>）ベイク補助</strong>：パーツ別変形の `Pivot.xyz + PartRandom`・静的 CustomData・最大変形量を覆う拡張 `Mesh.bounds` を焼き込んだ `.mesh` アセット生成、および `SingleParticle` や外部入力コンポーネントの固定シード・固定時間再生を `Transform`＋外部入力予約枠（合算ベイク自動保持連動）カーブへ書き出す `.anim` 生成機能（方式別の変換可否判定［元マテリアル共有を壊さない複製付け替えを含む］・再現不能条件の事前停止／警告・VRChat Gesture / FX レイヤーのマスク衝突と鏡クローン反映条件の案内を含む）。
- **C\# Editor Public API とプロパティ名定数の公開**：`MaterialEditor` 非依存でマテリアル設定・ベイク・復帰・移行・未ベイク検出・ピクセル一致検査・Vertex Streams 同期／診断・メッシュ／Animation ベイク補助を呼び出せる公開 API（可視化プレビュー画像取得 API は構想段階）。

### 3.3 Material Inspector の制作 UX・簡易素材生成（U1）

- **Surface Type 切替と非対応区画の非表示**：Surface Option 先頭の `Surface Type`（Transparent / Cutout / Opaque / Canvas）で対象シェーダーを付け替え、選択した種類で使えない区画・行（Opaque の Face Color、Canvas の UV Parallax / Surface Fade / Fake Light / Vertex Animation / Face Color および Main Texture の Texture 指定行）はグレーアウトで残さず非表示にする（切替時の閾値プロパティ引き継ぎとベイク後の扱いは設計時に確定）。
- **複数マテリアル選択編集と Inspector 共通化**：`MaterialProperty[]` / `targets` による複数選択編集・Mixed 表示・Material Variant 対応と、開くだけで未編集差分が出ない Inspector 実装。
- **Texture Picker**：Texture 名欄から独立ウィンドウを開き、編集中 Material が使用中のテクスチャフォルダと個人登録フォルダの素材一覧、`None` 選択によるテクスチャ解除（空にする動作）、および `Texture2DArray` の Slice サムネイル選択を行える機能（開いたままの対象切替、標準 Picker への入口 `Browse all`、`None` のボタン配置等は構想段階）。
- <strong>Canvas 対応を含む UV Editor（</strong>**`Edit on texture`**<strong>）</strong>：テクスチャ上での UV 編集機能。Canvas で Main Texture の Texture 行を非表示にする場合も `Edit on texture` は維持し、選択中の uGUI `Image` の画像（取得できない場合はグリッド）を表示して UV を調整できるようにする。
- **公開 API ベースの自前 TimeMap 4 カーブエディタ**：Unity の `internal` クラスに依存せず公開 API（`AnimationUtility` / `Keyframe`）で構築し、1 つの起動ボタンから RGBA 4 本のカーブを重ねて編集でき、Unity 標準カーブエディタと同等の右クリックメニュー（左右別接線・Broken・Weighted・Edit Key...）を備えたカーブ編集・焼き込み機能。
- **有効機能フィルタ・検索・負荷内訳表示**：有効な機能だけを表示するフィルタと、汎用版・専用ベイク版の推定サンプル数・Pass 数・削減内訳の表示（折りたたみ見出しへの有効チェック・サンプル数表示、Texture Input 設定の折りたたみと最大 3 件＋残り件数の要約表示は構想段階）。
- **既存機能の操作・可視化強化（構想段階を含む）**：
    - Dissolve 境界・ぼかし幅・発光帯のプレビュー（MainTexture への Dissolve 適用結果表示を既定とし、単体表示切替は構想段階）
    - テクスチャの R / G / B / A 個別チャンネル確認、UV Transform ハンドル編集、UV Flipbook 再生・シーク確認、SurfaceFade 応答グラフ、Vertex Animation 変位可視化、FakeLight / Lighting 方向操作、Distortion 変位確認（構想段階）
    - CustomData / Time / AudioLink の仮入力スクラブによる停止中プレビュー（Material 実データやベイク結果には混入させない。仮入力での Slice サムネイル小窓は構想段階）
    - Surface Option（Alpha / Additive / Premultiply 等）の設定プリセット（構想段階）
- **Inspector 内の簡易素材・ベースメッシュ生成とスタータープリセット（構想段階を含む）**：
    - GradationMap（HDR 1D LUT）、TimeMap（RGBA カーブ焼き込み）、Dissolve 用基本ノイズ／方向混合、Distortion / FlowMap 用ベクトル素材、Mask / Main 用基本グラデーション・形状、既存テクスチャからの SDF 生成、複数画像・連番からの `Texture2DArray` 生成（既存アトラス切り分け入口は構想段階）、2 点間曲線（ムチ）変形等ですぐ使える分割済みベースメッシュ（3D チューブ／クロス板／リボン）生成（または同梱）と、生成設定（Seed・Gradient・Curve・分割数等）の再編集データ保持
    - 素材ゼロから斬撃・オーラ・煙・衝撃波・UI 発光等を試して調整できるスタータープリセットと逆引きレシピ（Preset の Save as・適用前確認、Gradient / Curve の名前付き再利用は構想段階）

### 3.4 表現拡張・省メモリ最適化（U1）

既存の処理順序と一方向依存を維持できる範囲で構成し、ベイク後の専用シェーダー負荷を基準に評価する。各項目の細部仕様で未確定の部分は Phase 3 設計時に確定する。

- **Mask Texture の 2 枠化（Mask 1 / Mask 2）と Alpha 単体適用**：用途の異なるマスクを併用できるよう Mask Texture を 2 枠（Mask 1 / Mask 2）に拡張する（Distortion は 1 枠を維持し、各 Texture が個別にマスクテクスチャを抱える入れ子構造は採らない。利用先ごとの「なし / Mask 1 / Mask 2」選択・適用強度・設定箇所への移動導線と、シェーダー全体のサンプラー上限整合は設計時に確定）。あわせて通常 Alpha Blend での縁の黒ずみを防ぐ Alpha のみ適用モードを備える。
- **GradationMap（1D LUT 着色・HDR 発光）**：MainTexture / BlendTexture / Dissolve の個別カラー欄での単色／Gradient 切替（MainTexture は R / G / B / A / RGB 輝度から参照選択、Blend / Dissolve の参照値と HSV Shift との前後順・Offset Wrap・輝度式は設計時に確定）と、Dissolve 発光合成後の明るさを全体再着色する最終段 GradationMap（Offset の CustomData 等による駆動に対応）。
- **Texture2DArray 対応とフレーム／スライス重みブレンド補間**：`TimeMap` を含む全 Texture 欄での `Texture2DArray` 受け入れ、Texture 欄ごとの Slice 入力元選択（描画用の各 Texture 欄は `Material` / `Custom1`・`Custom2` の xyzw / `Time` / `Composite A・B` / `TimeMap` の RGBA を基本選択肢とし、`TimeMap` 自身の Slice 入力元からは一方向評価を保つため `TimeMap` 自己参照のみを除外して前段確定済みの入力［`Composite A・B` を含む］を選択可能にする。MPB 外部入力枠・`VertexColor`・`AudioLink`・Canvas 時の選択可否は他パラメータ種別と合わせて Phase 1 詳細設計の入力元マトリクス一覧表で一括確定し、`Time`・`TimeMap` 等の Slice 番号換算式も設計時に確定する）、ミップ滲みのないコマ送り・共通 Array によるマテリアル統合（従来の UV Flipbook は 2D アトラス専用候補）。あわせて、`Texture2DArray` の前後スライス、UniVFX 独自 UV Flipbook のフレーム小数部、および Particle System `TextureSheetAnimation`（UV2＋AnimBlend）における前後フレーム間の重みブレンド（クロスフェード）補間に対応する（共通 Array 利用時や補間不要時は OFF でサンプル数を削減）。
- **FlowMap**：方向ベクトルによる時間方向の UV 流動と位相クロスフェードによるループ緩和。
- **AudioLink 対応（外部パッケージ非依存）**：`_AudioTexture`（128×64）の 4 バンドを CustomData 入力ソースへ統合し、`_AudioTexture_TexelSize` で有効判定（専用ベイク時に未使用ならサンプリングコードを出力しない）。
- **RGBA チャンネル指定と同一条件サンプル統合**：Main / Blend の RGB・Alpha 入力分離、スカラー系（Mask 1 / Mask 2 / Dissolve / Parallax / FakeLight 等）の R / G / B / A 選択、ベクトル系（Distortion / FlowMap）の X・Y チャンネル選択と、同一テクスチャ・同一変形後 UV・同一 Sampler / LOD・同一 Array Slice（番号・駆動元・補間重み）かつベイク保護・子孫 Variant 上書き対象外の条件でのサンプル共有およびベイク時のスウィズル定数化（構想段階）。
- <strong>正規化空間入力 </strong><strong>`Spatial Field`</strong><strong>（1 基集約）</strong>：Input 区画に 1 基の `Spatial Field`（形状：`Sphere`［`Origin + Offset` 基準の球距離］／`Plane・Height`［ローカル／ワールド指定軸・平面距離］／`Camera`［カメラ距離・uGUI `Screen Space - Overlay` Canvas 対象外］、評価基準：`Pixel`［変形後フラグメント座標・フラグメント項目専用とし `Composite`・`TimeMap` 経由の頂点参照を禁止、参照時の UV / `_TimeMap` はフラグメント評価へ回す］／`Center・Object`［`Particle Center` ストリームまたは動的・静的バッチング無効のオブジェクト原点・Canvas 対象外］、`Time` や `CustomData` 等でも駆動可能な `Start → End` 正規化レンジ［`Composite`・`TimeMap` の逆参照は不可、`Start > End` は反転、<code>&#124;End - Start&#124; &lt; ε</code> は `step` 段差フォールバック］）を設け、爆発の中心から外側へ順番に進む Dissolve／発光減衰、足元からのスキャン消滅、カメラ近接フェードを正規化済み `0..1` の `Spatial` 入力として各機能から単一選択できる機能（未使用時は専用ベイクで完全除去）。
- <strong>共有スカラー入力 </strong><strong>`Composite A / B`</strong><strong>（2 枠・一方向依存）</strong>：各パラメータの単一選択を維持したまま 1 粒・1 メッシュ内の場所や個体乱数に応じた開始時刻ずらし・減衰合成を行えるよう、Input 区画に折りたたみ式の共有スカラー合成枠を 2 枠（1 枠 `Vector4` 2 本・計 4 本）設ける機能。評価順を `基本入力 → Spatial Field → Composite A / B → TimeMap（時間軸・Slice） → 各パラメータ` の一方向に固定し（`Composite` 同士の接続不可、`Composite` 入力候補への `TimeMap` 除外）、2 つのスカラー入力（`Time` / `Particle Time` / `CustomData`・MPB 予約枠 / 標準 Particle Streams / 変形前の基本 UV 成分［`UV0`・`UV1`、および Trails 経路専用で前段の基本入力展開時に取り出す未変換 `Trail 0-1 UV` 成分］ / `VertexColor` / `Spatial`）それぞれに `OneMinus (1 - x)` と個別 `Scale`（`ScaleA` / `ScaleB`）を適用したうえで `Add / Subtract / Multiply / Blend (Weight)` で合成し、`Offset` 加算後に `Raw / Saturate / Repeat［v - floor(v)］ / PingPong` を出力する（親子 Variant 各マテリアルの実効設定ごとの `Pixel` 評価 `Spatial`・場所依存 `TimeMap` の頂点参照禁止、UV・頂点カラー・`Pixel Spatial` 等の場所依存入力を含む枠を参照する `TimeMap`・フラグメント描画項目の補間後フラグメント評価［同一枠を頂点変形と兼用時は頂点側のみ変形前の頂点値で評価］、確定 OFF でない利用先から `TimeMap` 経由を含め到達する枠が要求する Stream の上流変更時を含む自動同期、親子 Variant 全体で未参照の枠の専用 `.shader` からの Property・計算・専用 Stream 完全除去と汎用復帰時の上書き値復元を含む）。
- <strong>第 2 UV（</strong>**`Mesh.uv2`**<strong>）・Object / Local Position UV・オブジェクト追従 Screen UV・Particle UV 補正 3 種の追加</strong>：既存の `UV0`・`WorldPos`（XY / XZ / YZ）・`ScreenPosition`・`ViewNormal` に加え、3D メッシュでもメイン模様（`UV0`）とマスク等（第 2 UV）を分けられる第 2 UV 選択、オブジェクトの移動・回転に模様が追従する Object / Local Position UV（XY / XZ / YZ の 3 面）、常にカメラ正面を向きつつオブジェクトの位置と距離（見かけの大きさ）に追従するオブジェクト追従 Screen UV（アスペクト比・VR ステレオ視差を考慮した計算方式は設計時に確定）、および Particle 標準ストリーム連動の `Trail 0-1 UV`（`PercentageAlongTrail` × `UV0.y`）・`Rotation` 回転キャンセル UV・`Size` サイズ追従 UV を追加する。
- <strong>項目別 Time Speed・チャンネル別 TimeMap Speed・個体経過秒数 </strong>**`Particle Time`**<strong>・外部時刻入力</strong>：従来の単一 `_TimeSpeed` と固定倍率 8 択（`TimeX〜W` / `MinusTimeX〜W`）を単一の `Time` 入力へ統合し、各パラメータ自身の数値スロットを使って箇所ごとに任意の正負 Speed を設定できるようにする（`CBUFFER` 肥大を防ぎ、v1 移行時は「新マスター速度 = 1・直接 `Time` 項目 = `旧倍率 × 旧_TimeSpeed`・`TimeMap` 各チャンネル速度 = `旧_TimeSpeed`」へ一組で初期化。Inspector 上で固定値と `Time` を行き来した際の値復元 UX も検討）。あわせて同じシミュレーション条件のもとで有限の初期寿命によらず生まれた瞬間 `0 秒` 起点かつ同一のシミュレーション秒速度で進む `Particle Time`（`AgePercent ÷ max(InvStartLifetime, ε)`、無限寿命や `InvStartLifetime < ε` はガード対象）、`TimeMap` の時間軸選択（`Time` / `Particle Time` / `AgePercent` / `Composite A・B` 等）と RGBA チャンネル別 Speed（同速度チャンネルはベイク時にサンプル統合）、全体のマスター速度、および Timeline / Animator / Udon から任意時刻を渡す外部時刻（External Time）入力モードを備える。
- **Dissolve リニア閾値オプション**：CustomData カーブ等で素直に制御しやすい Dissolve の線形閾値スイッチ。
- **追加の表現候補（構想段階）**：
    - **背景屈折（Scene Color / GrabPass 歪み）**：ヒートヘイズや衝撃波向けの画面歪み表現（URP の `_CameraOpaqueTexture` / Built-in RP の共有 `GrabPass` 等のパイプライン別実装と、未使用マテリアルの専用ベイク時にパス・参照を完全除去する構成を設計時に確定）
    - **Dither Fade（ディザフェード）**：半透明ソート破綻を避けたい場面やカメラ近接フェード向けのスクリーン空間ディザ抜き表現
    - RGBA 別 Distortion 強度（色収差・Alpha 固定内部歪み等、必要な変位 UV 数に応じた最小サンプル制御とベイク最適化）
    - VFX 向け簡易 Lit / Lighting オプション（メインライト・環境光 / Light Probe・Normal Map、発光成分を暗くしない合成、ベイク時の無効処理除去。Canvas は対象外案）
    - SurfaceFade の Target 別反転による交差発光（既存深度サンプルの共用）および Distortion / SurfaceFade / BlendTexture の Target・合成拡張
    - 共通 UV・サンプラー・入力値加工（BendUV から独立した `PolarUV`、UV Pivot、フィルタ／Mip Bias／U・V 個別 WrapMode、入力値の Remap・Clamp・Power・Reverse。3 サンプルを要する Triplanar 等は低優先で採否判断）
    - VRChat 向け表示制御（VRC Light Volumes 連携、ミラー／カメラ別表示制御、Stencil 制御）
    - SDF（距離場）を共通形状入力として Main / Blend / 発光 / Dissolve 等で共有解釈する表現、および SDF の勾配から法線方向を導出して FakeLight や UV Distortion 等に利用する案（特殊な出現・消滅 2 時刻パッキングは一般向け優先対象外 `:判定できない`）

### 3.5 配布・ドキュメント・検証（U1, U2, U3）

- **4 系統配布整備**：GitHub（UPM / Releases `.unitypackage`）、VCC（GitHub Pages 等での VPM インデックス公開）、BOOTH、Unity Asset Store 向けのパッケージング。
- **Web ドキュメント基盤による日英ドキュメントと移行ガイド（形式未確定・構想段階）**：現行の単一 `DOCUMENTATION.md` 形式は廃止し、専用 Web ドキュメントサイト（ホスティング基盤・サイト構成は未確定）を視野に入れた体系的な日英ドキュメント、導入先別ガイド、逆引きレシピ、新旧プロパティ対応表および旧 `.unitypackage` 内ベイク資産の更新前保護手順を含む v1→v2 移行ガイドを整備する。
- **自動テスト・HDR ピクセル一致検査・ゴーグル無し検証環境での確認**：`Assets/Tests/` での移行・再ベイク・複数選択等の自動テスト、変換前後ピクセル一致検査ツール（トーンマップ前 HDR float RGBA・非有限値検出）による描画一致検証、Unity `2022.3` / `6000.0` / `6000.3` / `6000.6` での通常動作確認と `6000.7` 以降の Experimental CoreCLR Desktop Player 先行確認、および物理 VR ヘッドセットを用いない検証環境（XR Mock HMD Single-Pass Instanced モード・VRChat デスクトップ／SDK ビルド検査）でのステレオ描画・ベイク後 GPU 負荷検証。

## 作らないと決めたもの

- <strong>VFXGraph（</strong>**`UniVFXGraph`**<strong>）対応</strong>：設計・保守の相性が悪いため v2.0.0 で撤去する（v1 利用者は旧タグ固定で継続利用）。
- **Quest アバター向け VRChat SDK Mobile マテリアルへの単一テクスチャベイク出力**：独立ツール規模になるため v2.0.0 本体の範囲には含めず、v2.1 以降の別枠検討とする。
- **VAT（Vertex Animation Texture）・オプティカルフロー（Motion Vector マップ）補間**：外部 DCC での専用マップ書き出しが前提となるため v2.0.0 の対象外とし、v2.1 以降の保留候補とする（通常の前後フレーム／スライス間の重みブレンド補間は v2.0.0 の 3.4 に含む）。
- **シェーダー単独の疑似パーティクル・テクスチャ Alpha タイトメッシュ自動生成**：VRChat を含む全対象環境で標準 `ParticleSystem` が利用可能であり、タイトメッシュ生成も独立 Editor ツール規模となるため v2.0.0 本体の範囲には含めず、v2.1 以降の別枠検討とする。
