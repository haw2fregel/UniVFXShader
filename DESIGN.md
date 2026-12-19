# 基本設計

現在有効な設計だけをまとめるドキュメントです。

UniVFXShader は、高度な VFX 表現を手軽に作れる Unity 向けの多機能 VFX シェーダーです。汎用シェーダーで制作・調整し、仕上げの標準手順として専用シェーダーへ定数固定・未使用機能削減でベイクして実行時の負荷を最小化します。

> **この文書には「現在有効な設計」だけを書きます。**

## 章から開く

- [01　設計原則](#uv2-d1)

- [02　対応環境と配布チャネル](#uv2-d2)

- [03　シェーダー構成と処理パイプライン](#uv2-d3)

- [04　専用シェーダー変換（ベイク）設計](#uv2-d4)

- [05　互換性と v1→v2 移行設計](#uv2-d5)

- [06　モジュール構成と責務境界](#uv2-d6)

## ここに書かないもの

| 内容 | 記載先 |
| --- | --- |
| 機能の一覧と使われ方 | [docs/features.md](docs/features.md) |
| 詳細な個別設計・状態遷移 | [docs/design/](docs/design/) |
| 判断の経緯と履歴 | [docs/decisions/](docs/decisions/) |
| マイルストーン計画と進行状況 | [ROADMAP.md](ROADMAP.md) |
| 調査記録 | [docs/research/](docs/research/) |
| ビルド・検証環境と配布手順 | [docs/development.md](docs/development.md) |
| 旧 v1.1.1 時点の利用者向け仕様（v2.0.0 で Web ドキュメント等へ刷新・廃止予定） | [DOCUMENTATION.md](DOCUMENTATION.md) |

---

<a id="uv2-d1"></a>

## 1\. 設計原則

**関連する設計判断**　[0005　ベイクと動的制御](docs/decisions/0005-bake-first-and-customdata-workflow.md) / [0006　HLSL の単一正本化](docs/decisions/0006-single-source-hlsl-and-bake-specialization.md)

- **専用シェーダーへのベイクを標準前提とする（Bake-First）**：汎用シェーダーをそのまま本番で使い続ける利用は想定せず、仕上げに専用シェーダーへベイクすることを通常の手順とする（経緯: [0005](docs/decisions/0005-bake-first-and-customdata-workflow.md)）。機能の採否は汎用シェーダーの負荷ではなく **ベイク後の専用シェーダーの負荷** で判断し、汎用側の制約はエディタ制作時の動作・コンパイル時間・1 シェーダーあたりのテクスチャ／サンプラー上限の成立に置く。
- **HLSL 単一正本（Single Source HLSL）で汎用版とベイク版を構成する**：シェーダーの処理順序と計算式は `Runtime/Shader/HLSL/` の `.hlsl` 1 箇所のみを正本とし、Editor の C\# 側に計算式を文字列として二重実装しない（経緯: [0006](docs/decisions/0006-single-source-hlsl-and-bake-specialization.md)）。汎用版と専用ベイク版が同一の HLSL ロジックを通る構造にし、オフスクリーン描画を比較するピクセル一致検査ツールで描画一致を機械的に検証する。
- **一方向の処理パイプラインと非入れ子のテクスチャ構造を維持する**：既存の機能構成・処理順序・操作感を維持したまま改修する。表現拡張は既存の処理順序と一方向の依存関係に収まる機能を対象とし、後段の計算結果を前段へ戻す循環配線や任意の機能ノード接続は持ち込まない。また、数値オプション（回転・タイリング・スクロール等）は各 Texture に持たせられる一方、テクスチャ自体を抱える機能（Mask や Distortion）を各 Texture の内部に入れ子では持たせず、共有枠（Mask は 2 枠、Distortion は 1 枠）を参照する構造に保つ。
- **Animation 等からの動的制御は CustomData / 外部入力スロットへ集約する**：実行時に動かすパラメータはマテリアルプロパティへの直接アニメーション（`material.*` 駆動による個別プロパティの `MaterialPropertyBlock` 化やベイク定数化の阻害）ではなく、Particle CustomData・標準 Particle Vertex Streams（論理 ID 保存と仮想ストリーム窓への自動割り当て）/ 事前確保した外部入力用 `Vector4` プロパティ（MPB）/ uGUI `UniVFXSetupCanvasUV` / Time（および個体経過秒数 `Particle Time`）/ TimeMap / AudioLink / 正規化空間入力 `Spatial Field` / 共有スカラー入力 `Composite A・B` / パーツ別変形の `PartProgress`・`PartRandom` から統一した選択口へ単一選択で渡す運用を基本とする（経緯: [0005](docs/decisions/0005-bake-first-and-customdata-workflow.md)・[0007](docs/decisions/0007-external-input-components-and-single-particle.md)・[0010](docs/decisions/0010-particle-standard-streams-and-virtual-window.md)・[0011](docs/decisions/0011-mesh-deformations-and-vrchat-asset-bake.md)・[0012](docs/decisions/0012-spatial-field-normalized-input.md)・[0013](docs/decisions/0013-composite-shared-scalar-inputs.md)）。固定値の定数ベイク効果とバッチング効率を最大化する。
- **Material Inspector で制作と環境向け仕上げを完結させる**：既存機能の操作性向上を機能追加と並ぶ柱とし、特殊な外部素材制作工程や外部 DCC でのメッシュアニメーション持ち込みを前提にせず、素材の準備・簡易生成・チャンネル確認・プレビュー・専用シェーダーベイク（および VRChat アバター向けのメッシュ／`AnimationClip` ベイク補助）までを Material Inspector 中心に完結できるようにする。Editor 拡張は Unity の非公開（`internal`）API に依存せず公開 API の上で構築する。
- **パッケージ本体と利用者生成物・開発資産を分離する**：`Assets/UniVFX/` はそのまま配布対象ルートとなるため、専用ベイクシェーダーの出力先や開発用テストコードをパッケージフォルダ内に混在させない。

---

<a id="uv2-d2"></a>

## 2\. 対応環境と配布チャネル

**関連する設計判断**　[0004　対象環境と配布](docs/decisions/0004-target-environments-and-distribution.md) / [0010　Vertex Streams の統合](docs/decisions/0010-particle-standard-streams-and-virtual-window.md)

単一パッケージ（`Assets/UniVFX/package.json`、最低対応 `"unity": "2022.3", "unityRelease": "22f1"`）で以下の環境と配布先に対応する（経緯: [0004](docs/decisions/0004-target-environments-and-distribution.md)・[0010](docs/decisions/0010-particle-standard-streams-and-virtual-window.md)）。

### 対応・検証対象環境

- **VRChat 環境（Built-in RP / Single-Pass Instanced Stereo）**：Unity `2022.3.22f1`（現行正式版・パッケージ最低対応ライン）および Unity `6000.0.67f1`（VRChat Unity 6 SDK 環境）。PC アバターおよび PC／Quest ワールドをシェーダー描画対象とし、VRChat SDK の Mobile シェーダーのみ許可される Quest（Android）アバターはカスタムシェーダー描画保証の対象外として区別する（SDK 制約との切り分け確認を行う）。開発時のステレオ描画検証は物理 VR ヘッドセット無しの環境（XR Mock HMD の Single-Pass Instanced モード・VRChat デスクトップ／SDK 検証）を基準に行う。
- **一般 Unity 開発環境（URP / Built-in RP / uGUI Canvas）**：Unity `2022.3.22f1` 以降の `2022.3` LTS、`6000.3` LTS、`6000.6`（現行 Supported 版）。
- **将来ランタイムの先行検証**：次期メジャー世代（Unity 7）での CoreCLR 移行に備え、Experimental CoreCLR Desktop Player モジュールが提供される Unity `6000.7` 以降のデスクトップビルドでランタイムスクリプトの動作を確認する。

### 配布チャネルとパッケージ境界

- **配布先**：GitHub（Git URL UPM `?path=/Assets/UniVFX` および Releases `.unitypackage`）、VCC（VPM リポジトリ）、BOOTH、Unity Asset Store。
- **依存の最小化**：`package.json` の `dependencies` は `com.unity.ugui` のみとし、`com.unity.shadergraph` 依存と VFXGraph 対応は撤去する（経緯: [0001](docs/decisions/0001-pure-hlsl-and-vfxgraph-removal.md)）。Built-in RP / VRChat プロジェクトへ不要なパッケージを導入させないため、`package.json` および `.asmdef` には URP や AudioLink 等の外部パッケージ依存を追加しない。

---

<a id="uv2-d3"></a>

## 3\. シェーダー構成と処理パイプライン

### 入力の評価順

図は依存できる向きを示す。すべての段階を通す必要はない。（関連　[リングを一周する光](docs/idearoom/uv2-composite.md) / [0013　Composite A / B](docs/decisions/0013-composite-shared-scalar-inputs.md)）

```mermaid
flowchart TD
  n1["基本入力"]
  n2["Spatial Field"]
  n3["Composite A / B"]
  n4["TimeMap"]
  n5["各パラメータ"]
  n1 --> n2
  n2 --> n3
  n3 --> n4
  n4 --> n5
```

**関連する設計判断**　[0001　純 HLSL への移行](docs/decisions/0001-pure-hlsl-and-vfxgraph-removal.md) / [0007　外部入力と予約枠](docs/decisions/0007-external-input-components-and-single-particle.md) / [0008　FakeLight の原点](docs/decisions/0008-fakelight-point-origin-and-bounds-removal.md) / [0009　SingleParticle の3方式](docs/decisions/0009-single-particle-simulation-modes.md) / [0010　Vertex Streams の統合](docs/decisions/0010-particle-standard-streams-and-virtual-window.md) / [0011　メッシュ変形と VRChat](docs/decisions/0011-mesh-deformations-and-vrchat-asset-bake.md) / [0012　Spatial Field](docs/decisions/0012-spatial-field-normalized-input.md) / [0013　Composite A / B](docs/decisions/0013-composite-shared-scalar-inputs.md)

### 8 シェーダー構成と Surface Type 切替

以下の全 8 シェーダーを純 HLSL（`.shader` ＋ `Assets/UniVFX/Runtime/Shader/HLSL/*.hlsl`）で構成する。利用者には内部の複数汎用シェーダーを意識させず、Inspector の Surface Option 最上部に置く `Surface Type`（Transparent / Cutout / Opaque / Canvas）の選択に応じて Inspector が対応するシェーダーへ付け替え、その種類で使えない機能区画や行はグレーアウトではなく非表示にする。

| レンダーパイプライン | シェーダー（4 種 × 2 系統） |
| --- | --- |
| URP | UniVFXTransparent / UniVFXOpaque / UniVFXCutout / UniVFXCanvas |
| Built-in RP | UniVFXBRPTransparent / UniVFXBRPOpaque / UniVFXBRPCutout / UniVFXBRPCanvas |

- **URP 未導入環境でのエラー防止**：URP 用シェーダー（汎用版および専用ベイク出力）の SubShader 先頭には ShaderLab の `PackageRequirements { "com.unity.render-pipelines.universal" }` を指定し、Built-in RP 専用プロジェクトで `#include` エラーが発生しないようにする。
- <strong>旧 </strong>**`.shadergraph`**<strong> からの GUID 引き継ぎ・既定値スナップショット補完・Variant 境界維持</strong>：v1 で `.shadergraph` だった 6 シェーダーを `.shader` に置き換える際は、旧 `.shadergraph.meta` の GUID を `.shader.meta` へ引き継ぐ。あわせて、旧 `.mat` が保持する Graph 内サブアセット `fileID`（`m_Shader` およびサブマテリアルを指す `m_Parent`）は単一 `.shader`（`fileID: 4800000`、サブマテリアル無し）と異なるため、削除前に抽出した旧 `.shadergraph` 6 種の v1.1.1 既定値スナップショット表を Editor 移行ツール内に保持する。移行時は `m_Parent` の参照先を区別し、①旧 `.shadergraph` 内サブマテリアルを指していた通常 `.mat` はスナップショット表で未保存の旧既定値を補完したうえで `m_Shader` を新 `.shader`（`fileID: 4800000`）・`m_Parent` を `{fileID: 0}`（独立マテリアル）へ変換し、②別の実 `.mat` アセット（`fileID: 2100000`）を指す Material Variant は親から順に移行して `m_Parent` 参照を維持し、子側では上書き（override）項目のみを変換することで親の非上書き値と子の上書きの区別を維持する。

### 一方向パイプラインの順序と関数モジュール構造

現行 `UniVFX.hlsl` / `UniVFXCanvas.hlsl` の処理順序を基準とし、Shader Graph の Custom Function 制約でマクロ全文展開になっていた各機能モジュールを型付きの HLSL 関数へ整理する。コードの有無を決めるコンパイル時条件（`#if UNIVFX_COMPILE_*`：汎用版では有効またはキーワード、ベイク時のみ確定 OFF を `0` にして除去）と、残ったコードを実行する実行時条件（uniform トグルやベイク保護フラグ、ベイク確定 ON 時は `true`）を区別し、入力値取得・テクスチャサンプリングを薄いマクロ境界越しに記述することで汎用コンパイルとベイク時特殊化の双方に共用する。

1. **頂点段階**：CustomData / 外部入力 / 仮想ストリーム窓（標準 Particle Vertex Streams を含む）と定型ペア・未変換基本入力前処理（`Particle Time`、および Trails 経路での生の `PercentageAlongTrail` と未変換 `UV0.y` からの未変換 `Trail 0-1 UV` 成分取り出し等）の展開 →（`Center / Object` 評価時）`Spatial Field` の頂点側評価 →（個体共通入力または頂点変形用の変形前入力のみで構成される場合）`Composite A / B` の頂点側評価 →（時間軸・Slice・補間重み・LOD を含め個体内で同一値を読める安全条件を満たす場合）`_TimeMap` の頂点段階サンプリング → UV 回転・Flipbook・描画用 Particle UV 補正（`InitUV` への `Trail 0-1 UV` 適用 / 回転キャンセル / サイズ追従。`Composite`・`TimeMap` 経由を含め場所依存入力を参照する UV 生成の扱いは Phase 1 入力元マトリクスで確定）→ 基本 UV 配列初期化 →（UV Bend 無効かつ場所依存入力［UV・頂点カラー・`Pixel` 評価 `Spatial` 等、`Composite`・`TimeMap` 経由を含む］を参照しない場合）フラグメント描画機能用の UV Transform → 頂点変形（変形用 `UVTransform` を含むローカル微小変位の `VertexAnimation`、および 3D シェーダー限定の構造変形［パーツ別頂点変形 / 2 点間曲線（ムチ）メッシュ変形 / `GPU Simulate` 連動を含む Vertex Billboard・Stretched Billboard］。併用・排他ルール［曲線リボン展開と既存 Billboard の二重適用防止、および `SingleParticle` の CPU 側変形 `Mesh Simulate` との併用境界を含む］・変形順序・法線／接線同時更新および後段への変形後座標・ビルボード球面フェイク法線引き渡しは Phase 1 で確定）
2. **フラグメント前段（座標・マスク準備）**：CustomData・（`Pixel` 評価時）変形後座標に基づく `Spatial Field` →（UV・頂点カラー・`Pixel` 評価 `Spatial` 等の場所依存入力を含み補間後に合成する場合）`Composite A / B` →（頂点段階条件を満たさない場合）`_TimeMap` の展開 →（UV Bend 有効時のみ）BendUV 実行 →（UV Bend 有効または場所依存入力［`Composite`・`TimeMap` 経由を含む］参照時）フラグメント描画機能用の UV Transform → Mask Texture（Mask 1 / Mask 2）サンプリング → SurfaceFade 計算 → UV Distortion（1 枠） / FlowMap 変位 → Parallax Mapping
3. **フラグメント後段（色・Alpha 合成）**：Main Texture（および個別着色）→ Blend Texture → GradationColor → FakeLight / Lighting → Dissolve → 最終着色（GradationMap / HSV Shift）→ SurfaceFade / Dither Fade 適用 → FaceColor → Premultiply Alpha（`_ColorMultiplAlpha`）（背景屈折の組み込み位置・パス構成は Phase 3 設計時に確定）

### 描画基盤・Renderer 別 CustomData 供給・基本品質の基準

- **VRChat SPS-I 対応**：汎用・専用の全対象シェーダーに Single-Pass Instanced Stereo マクロを組み込み、`SoftParticle` や `ScreenPosition` UV を両目ステレオ描画で正しく補正する。
- **GPU Instancing / Batching と環境・Renderer 別 CustomData 受け渡し**：
    - 通常の `multi_compile_instancing` と Particle System（Mesh）の Procedural Instancing を区別して対応し、URP では `MeshRenderer` の SRP Batcher 互換（`CBUFFER_START(UnityPerMaterial)` の全パス一致）を維持する。なお、Unity の仕様上 `MaterialPropertyBlock`（MPB）を使用する Renderer（外部入力用 MPB コンポーネントの併用、`SkinnedMeshRenderer`・8 枠超過時の補助、MPB 駆動の `GPU Simulate` 等）は SRP Batcher 対象外となり、`MeshRenderer.additionalVertexStreams` を使用する構成では通常の GPU Instancing / Dynamic Batching との併用制限があるため、MPB 非併用・追加頂点ストリーム・通常 Instancing それぞれの保証範囲を区別する。
    - CustomData / 外部入力の供給経路は環境制約と Renderer 特性に合わせ、3D メッシュの第 2 UV（`Mesh.uv2`）やパーツ別変形焼き込み UV（`Pivot.xyz + PartRandom`）と頂点チャンネルが衝突しないよう共通設計する（経緯: [0007](docs/decisions/0007-external-input-components-and-single-particle.md)・[0010](docs/decisions/0010-particle-standard-streams-and-virtual-window.md)・[0011](docs/decisions/0011-mesh-deformations-and-vrchat-asset-bake.md)）。
    - **Particle 標準 Vertex Streams の仮想ストリーム窓と自動同期**：各パラメータの入力選択は単一選択を維持し、入力元セレクタ自体はベイク時に確定して実行時切替・ベイク保護の対象外とする。各項目には物理 `TEXCOORD` 番号ではなく意味の論理 ID を保存する。標準ストリーム直結（`AgePercent`・`StableRandom`・`VaryingRandom`・`Center.xyz`・`Speed` / `Velocity.xyz`・`AnimFrame`＋`AnimBlend`［未変換 `0..1` UV 前提・`Tiles != 1×1` 診断付き］・`MeshIndex`・`NoiseImpulse`）、`InitUV` 補正（`Trail 0-1 UV`・回転キャンセル UV・サイズ追従 UV）、および定型ペア（`Particle Time`・ビルボード球面フェイク法線＆回転打ち消し）で必要となるストリーム集合は、**親子 Material Variant ツリー全体の合算** で数本の `TEXCOORD` 仮想ストリーム窓へ割り当て、専用ベイク前後で使用中成分の `TEXCOORD` 位置を維持する（編集時の末尾追加／明示再同期の扱い、本体専用 `MeshIndex` と Trails 専用 `PercentageAlongTrail` が同一 Variant ツリーへ混在する際の経路別物理列と共通項目位置の診断、および `UNITY_PARTICLE_INSTANCE_DATA` 構造体で届く Mesh Particle Procedural Instancing との経路切り分けは Phase 1 で確定）。ヒエラルキーで Particle 選択中は `ParticleSystemRenderer` の本体用（`SetActiveVertexStreams`）と Trails 用（`SetActiveTrailVertexStreams`、Unity `2022.3.22f1` 以降で独立管理可能）を Undo 対応で自動同期し、`.mat` 単体編集や未開 Prefab のずれは 1 クリック同期および一括診断・修復ツールで揃える（Mesh Particle GPU Instancing 時の本体／Trails 同一 Shader エラー、および元 Mesh UV 上限・Renderer Streams 列・ターゲット別フラグメント補間枠の上限超過は同期前に理由を示して変更しない）。
    - 一般 Unity 開発では標準の Particle Custom Vertex Streams および uGUI Canvas の `UniVFXSetupCanvasUV`（`ModifyMesh`＋親 `Canvas.additionalShaderChannels` の該当ビット有効化・既存ビット保持）に加え、共通の入力機能（`SetValue`・起動時 `RandomValue` 生成・`Transform.position` / 移動速度 `Velocity` 流し込み）を備える以下 4 種のランタイムコンポーネントを提供する（`Velocity` の座標系・単位・差分を取る時計基準・初回／停止後の履歴扱い・シーク／ゼロ速度・視線平行時の扱い、および各コンポーネントの無効化時復元は Phase 1 で確定）。
        1. **Particle CustomData 同期**：標準の Particle Custom Vertex Streams 入力を維持したうえで、`ParticleSystem.customData` モジュールへ外部値や `Transform.position` を流し込む任意の書き込み手段として提供する（既存設定の保持および `ParticleSystemRenderer` 側ストリーム不足は自動診断・修復と連携する）。
        2. **MPB 外部プロパティ入力**：シェーダー側に事前確保した複数本の外部入力用 `Vector4` プロパティ枠へ `MaterialPropertyBlock` で入力し、マテリアルの入力元スロット指定と組み合わせて `TrailRenderer` / `LineRenderer` / `SkinnedMeshRenderer` や頂点 CustomData 8 枠超過時の補助に対応する（既存 MPB を持つ複数マテリアル Renderer での Renderer 単位／マテリアル単位の扱いと既存プロパティ維持条件は Phase 1 で確定）。
        3. **Mesh CustomData 注入（Animation / スクリプト駆動）**：Animator / Timeline / `SetValue` 等から `MeshRenderer` へ `additionalVertexStreams` で頂点ストリームを注入し SRP Batcher を維持する（既存 `additionalVertexStreams` がある場合の共存／見送り・無効化時復元は Phase 1 で確定）。
        4. <strong>`SingleParticle`</strong><strong>（</strong>**`ParticleSystem`**<strong> 同期再生の単体メッシュ駆動）</strong>：親等の `ParticleSystem` と再生・停止・時刻スクラブを同期（単体再生も可）し、寿命管理・乱数・カーブ評価・時刻同期を共通化したうえで、反映方式を <strong>`Transform Simulate`</strong><strong>（描画対象 Transform を操作できる場合の第一候補）・</strong><strong>`Mesh Simulate`</strong><strong>（Transform 維持の低頂点メッシュ向け・CPU 頂点編集で SRP Batcher 維持）・</strong><strong>`GPU Simulate`</strong><strong>（Transform 維持の高頂点メッシュ／VR SPS-I・複数カメラ Billboard 向け・3D 限定の Vertex Billboard / Stretched Billboard 連動）</strong> の 3 種から選択する（経緯: [0009](docs/decisions/0009-single-particle-simulation-modes.md)。各方式で形状更新とは別に CustomData をどの経路で渡しどの条件で SRP Batcher を維持するか、親停止種別 `StopEmitting` / `StopEmittingAndClear`・一時停止・同一再生中の乱数再利用と新規再生再抽選の境界、`Mesh Simulate` の `Mesh.isReadable` 条件・Player で読めないメッシュの案内や別方式への切替条件・共有メッシュ非破壊のインスタンス分離、`GPU Simulate`／Billboard の描画判定用 `Renderer.localBounds` 保証方針は Phase 1 で確定）。
    - 独自ランタイムスクリプトが制限される VRChat では、PC アバターは上記 4 コンポーネントを使用できないため、標準 Particle Custom Vertex Streams、ベイク保護プロパティ／予約枠の Animator 直接駆動、および Editor での <strong>VRChat アバター向けベイク補助出力</strong>（パーツ別 `Pivot + PartRandom`・静的 CustomData・拡張 `Mesh.bounds` を焼き込んだ `.mesh` アセット出力と、`SingleParticle` 等の固定シード・固定時間再生結果を `Transform`＋予約枠カーブへ書き出す `.anim` 出力。`Transform Simulate`＋MPB 予約枠はそのまま出力可とし、`Mesh Simulate` / `GPU Simulate` / `Mesh CustomData 注入` は `Transform`＋予約枠［必要なら元マテリアル共有を壊さない複製で入力元付け替え］へ変換して一致確認できる範囲のみ対応、再生ごとの乱数再抽選・親 Particle の任意停止／シーク追従・動く外部 Transform 終点のリアルタイム追従・変換不能な頂点変形は非対応として出力前に条件と VRChat Gesture / FX レイヤーのマスク・鏡クローン制約を明示）を組み合わせて案内し、Udon が使えるワールド（Particle / Animator / Udon MPB 等）と経路を区別する（経緯: [0007](docs/decisions/0007-external-input-components-and-single-particle.md)・[0011](docs/decisions/0011-mesh-deformations-and-vrchat-asset-bake.md)）。
    - **3D 頂点変形（パーツ別変形・2 点間曲線変形）の保証境界**：頂点 UV に焼き込んだローカル重心（`Pivot.xyz`）を使うパーツ別頂点変形と、自身のオブジェクト原点を始点とする 2 点間曲線（ムチ）変形（基準 Up フレーム輸送による 3D 断面変形および VR カメラ正面向きリボン展開の両対応）は、オブジェクト空間の頂点と個体ごとの変換行列が保たれる <strong>動的・静的バッチング無効の </strong><strong>`MeshRenderer`</strong><strong>（および GPU Instancing の Mesh）</strong> を保証対象とし、CPU 事前変換・静的結合やボーン変形が入る Dynamic Batching・Static Batching（`Batching Static`）・非 Instancing Particle・`SkinnedMeshRenderer`（VRChat アバター最適化ツールによる自動メッシュ結合を含む）は対象外として区別する（子 Variant のみ変形を有効化するケースを含めた `DisableBatching` タグ付与・診断方針は Phase 1 で確定）。
    - <strong>`FakeLight`</strong><strong>（Point）の基準点統一と正規化空間入力 </strong>**`Spatial Field`**：Built-in RP に `unity_RendererBounds` が存在せず URP でも Bounds 参照により Particle バッチ分断と光源揺れが起きるため、`Bounds` 基準を廃止する（経緯: [0008](docs/decisions/0008-fakelight-point-origin-and-bounds-removal.md)）。Point Light のワールド空間光源位置は <strong>`Origin`</strong><strong>（ワールド空間基準点：</strong>**`Object`**<strong> 原点、</strong>**`Particle Center`**<strong> ストリーム、または CustomData / MPB の個別成分スロット指定）＋ </strong><strong>`Offset`</strong><strong>（</strong>**`FakeLightParam.xyz`**<strong>、ワールド空間オフセット）</strong> に統一する。外部入力スロット選択時は連続 3 枠を必須とせず X・Y・Z の枠またぎや一部固定値に対応し、UI で一括指定を補助する。`Origin = Object` は動的・静的バッチング無効の `MeshRenderer` を基本対象とし、ビルボード Particle では `Particle Center` ストリームまたは外部入力スロットで座標を渡す運用とする。あわせて Input 区画に 1 基の <strong>`Spatial Field`</strong>（形状：`Sphere`［`Origin + Offset` 基準］／`Plane・Height`／`Camera`［uGUI `Screen Space - Overlay` Canvas 対象外］、評価基準：`Pixel`［変形後フラグメント座標・フラグメント項目専用で `Composite`・`TimeMap` 経由の頂点参照も禁止］／`Center・Object`［`Particle Center` または動的・静的バッチング無効のオブジェクト原点・Canvas 対象外］、動的駆動対応の `Start → End` 正規化レンジ［`Composite`・`TimeMap` の逆参照は不可、`Start > End` は反転、<code>&#124;End - Start&#124; &lt; ε</code> は `step` 段差フォールバック］）を設け、各パラメータの入力元から正規化済み `0..1` の `Spatial` を単一選択できるようにする（経緯: [0012](docs/decisions/0012-spatial-field-normalized-input.md)）。
    - <strong>共有スカラー入力 </strong><strong>`Composite A / B`</strong><strong>（2 枠・一方向依存）</strong>：各パラメータの単一選択を維持したまま 1 粒・1 メッシュ内の場所や個体乱数に応じた開始時刻ずらし・減衰合成を行えるよう、Input 区画に 2 枠の共有スカラー合成枠（1 枠 `Vector4` 2 本・計 4 本）を設ける（経緯: [0013](docs/decisions/0013-composite-shared-scalar-inputs.md)）。評価順は **`基本入力 → Spatial Field → Composite A / B → TimeMap → 各パラメータ`** の完全一方向に固定し（`Composite` 同士の接続不可、`Composite` 入力候補への `TimeMap` 除外）、親子 Material Variant を含め循環参照を構造上排除する。2 つのスカラー入力（`Time` / `Particle Time` / `CustomData`・MPB 予約枠 / 標準 Stream / 変形前の基本 UV 成分［Trails 経路専用で前段の基本入力展開時に取り出す未変換 `Trail 0-1 UV` 成分を含み、描画用 `InitUV` とは区別］ / `VertexColor` / `Spatial`）それぞれに `OneMinus (1 - x)` → 個別 `Scale`（`ScaleA` / `ScaleB`）を適用したうえで `Add / Subtract / Multiply / Blend (Weight)` で合成し、`Offset` 加算後に `Raw / Saturate / Repeat［v - floor(v)］ / PingPong` を出力する。`Pixel` 評価 `Spatial` を含む枠および場所依存入力を使った `TimeMap` は頂点段階（頂点変形用 `UVTransform` を含む）での参照を親子 Variant 各マテリアルの実効設定ごとに検証・禁止し、UV・頂点カラー・`Pixel Spatial` 等の場所依存入力を含む枠をフラグメント側や `TimeMap` から参照する際は頂点属性を線形補間した後にフラグメント段階で評価する（同一枠を頂点変形と兼用する場合は頂点側のみ変形前の頂点値で評価する）。確定 OFF でない利用先から `TimeMap` 経由を含め到達する枠が要求する Stream は上流変更時も含めて自動同期へ合流させる。
- **色空間・数値安全性（NaN / 0 除算防止）と精度統一**：全色プロパティに `[HDR]` 属性を統一指定し、Linear 色空間での `ColorField(hdr: true)` やスクリプト設定時のガンマ二重変換を防ぐ。全計算モジュールで 0 除算・ゼロ長 `normalize`・`pow` 負底／0 底・逆順や同値の `smoothstep`（モバイル GPU での未定義動作）・HDR 色シフト時の外挿／負値による `NaN` / `Inf`（Bloom 黒潰れの原因）を防ぎ、円周率等の定数精度や接空間 `tangent.w` 符号を正しく扱う。既存マテリアルの見た目バランスに直結する固有カーブ式（Dissolve 閾値等）は勝手に別式へ置き換えず、オプション切替または実機比較で判断する。
- **バリアント・サンプラー枠整理と計算段階の安全な最適化**：過剰な `KEYWORD_PERMUTATION` 等を整理し、Mask 2 枠化や新規テクスチャ機能を含めても 1 シェーダーあたりのテクスチャ・サンプラー上限とコンパイル時間に収まるよう構成する（汎用シェーダー自体の不要負荷削減をどこまで優先するかは Phase 1 設計時に整理する）。任意の計算を自動で頂点段階へ移動する仕組みは採らず、変換前後 HDR ピクセル一致検査との整合を保てる事前確定の安全箇所（個体内で同一値を読める条件を満たす場合の `_TimeMap` 頂点段階サンプリング、非 Bend かつ場所依存入力［`Pixel` 評価 `Spatial` や UV・頂点カラーを含む `Composite`・`TimeMap` 経由］非参照時のフラグメント描画機能用 `UVTransform` 頂点計算［頂点変形用の `UVTransform` は変形前に値が揃う入力のみで常に頂点評価］、Canvas 非 Polar 端原点 0 / 1 の頂点計算維持と途中原点の分岐・ベイク最適化解決）に限定して頂点段階へ寄せる（経緯: [0010](docs/decisions/0010-particle-standard-streams-and-virtual-window.md)・[0013](docs/decisions/0013-composite-shared-scalar-inputs.md)）。

---

<a id="uv2-d4"></a>

## 4\. 専用シェーダー変換（ベイク）設計

**関連する設計判断**　[0003　出力先とテストの分離](docs/decisions/0003-generated-shader-output-and-test-layout.md) / [0005　ベイクと動的制御](docs/decisions/0005-bake-first-and-customdata-workflow.md) / [0006　HLSL の単一正本化](docs/decisions/0006-single-source-hlsl-and-bake-specialization.md)

汎用マテリアルの現在の設定から、正本 HLSL を特殊化して有効な機能・必要なサンプリングとパスだけを残し固定パラメータを定数化した専用 `.shader` を生成して割り当てる（経緯: [0006](docs/decisions/0006-single-source-hlsl-and-bake-specialization.md)）。

- **単一正本からの特殊化バンドル・親子 Variant 合算ベイク・再ベイク識別**：C\# ベイク生成器は数式を直接組み立てず、①残す `Properties`・`CBUFFER`・`Pass` 宣言、②真偽を確定できる UniVFX 固有設定についての `#define` 束縛ヘッダ（uGUI `Image` が描画時に差し込む `_MainTex` や `UNITY_UI_CLIP_RECT`・Stencil 等の Unity / Renderer 供給入力・キーワード、親子 Variant ツリー合算で割り当てた仮想ストリーム窓の使用中 `TEXCOORD` 受け口位置［未使用成分を除いても使用中成分の位置は詰め直さず維持］、親子 Variant ツリー内の確定 OFF でない［有効またはベイク保護フラグにより実行時に有効化され得る］利用先から `TimeMap` 経由を含めて到達可能な `Composite A / B` 枠および MPB 外部入力用予約枠［`.anim` ベイク補助出力を含む外部制御対象を保持し、どの確定 OFF でない機能からも到達しない未参照 `Composite` 枠・予約枠・その枠のみが要求する Stream は子に上書き値が残っていても専用 `.shader` 生成物から完全除去。ただし `.mat` 側の保存値・上書き状態自体は破棄せず汎用シェーダー復帰時に維持・復元する。なお各パラメータおよび `Composite` の入力元セレクタ・演算・`OneMinus`・出力モード自体はベイク時に確定して実行時切替・ベイク保護の対象外とし、`Composite` 枠内では到達枠の数値パラメータ `ScaleA / ScaleB / Offset / Weight` のみを動的保持対象とする。親子間で到達枠の固定選択が食い違い単一の共有専用 `.shader` 上で再現できない構成は親子を切ったり親の値で置換したりせずベイク前に理由を診断表示して無変更とする］、およびベイク保護指定された機能・テクスチャは手動保護なしで自動保持。また子 Material Variant は親の `Shader` に追従するため、親マテリアルをベイクする際は到達・有効範囲内で子孫 Variant が有効化・上書きしている機能とプロパティ［テクスチャを含む］を削らず動的プロパティとして残す親子ツリー合算ベイクを行う。同一サンプル共有は Array の Slice 番号・駆動元・補間重み一致かつ保護・子孫上書き対象外に限る）、③正本 `.hlsl` から確定無効 `#if` ブロックを除去してインライン展開した本体コードを結合し、自己完結 `.shader` を出力する。ヘッダコメントにはジェネレータ版・元シェーダー識別子に加え、埋め込んだ正本 HLSL 群（推移依存を含む）の内容ハッシュを記録し、正本 HLSL のみの修正でも再ベイク対象として検出できるようにする。
- **未ベイク検出と一括ベイク導線**：ベイクが標準の仕上げ工程であるため、まだ汎用シェーダーのまま残っているマテリアルや古い正本 HLSL で生成された専用シェーダーに気づける表示・一覧検出と、プロジェクト内をまとめてベイク／再ベイクする一括管理ツールを提供する。
- **変換前後のピクセル一致検査**：同一マテリアル設定の変換前（汎用）と変換後（専用ベイク）を、トーンマップ前の線形浮動小数（HDR float RGBA）バッファへ時刻・外部入力を固定してオフスクリーン描画し、許容誤差内の一致かつ `NaN` / `Inf`（非有限値）を含まないことを検証する検査ツールを用意する。
- **既定出力先・GUID 保全と親子 Variant 一単位の再ベイク／復帰**：既定の出力先ルートはパッケージ外の `Assets/UniVFXGenerated`（カテゴリ別サブフォルダ配下）とし、利用者が `Assets/` 配下の任意のフォルダを指定できるようにする（経緯: [0003](docs/decisions/0003-generated-shader-output-and-test-layout.md)）。再ベイク時は既存 `.shader.meta` の GUID を維持して参照切れを防ぐ。上書き防止判定では合算ベイク対象の同一 Variant ツリー内の子孫参照と無関係な別マテリアルの参照を区別し、無関係なマテリアルが参照しているシェーダーや非生成シェーダーへの上書きを防止しつつ、親子 Variant ツリーは一単位として再ベイクおよび汎用シェーダーへの復帰（子の `m_Parent` と上書き値を維持）を行えるようにする。
- **外部制御プロパティの保護**：推奨の CustomData 駆動以外に、`AnimationClip`・Timeline・`MaterialPropertyBlock`・Udon 等から直接動かすプロパティがある場合は、定数固定対象から除外できる保護指定を用意する。

---

<a id="uv2-d5"></a>

## 5\. 互換性と v1→v2 移行設計

**関連する設計判断**　[0002　プロパティ名の移行](docs/decisions/0002-property-renaming-and-migration.md)

- **内部識別子の綴り修正**：v1 のシェーダープロパティ・キーワードに含まれる綴り誤り（`_Frenel` → `_Fresnel`、`_FRIPBOOK` → `_FLIPBOOK` 等）は v2.0.0 で修正し、Editor 内の単一の新旧対応表で管理する（経緯: [0002](docs/decisions/0002-property-renaming-and-migration.md)）。
- **一括移行・再ベイクの保証範囲と配布サンプルの責務分離**：パッケージ同梱の配布原本 `Samples~` はリリース前に開発側で v2 形式へ更新する。利用者向け一括管理ツールは、利用者プロジェクトの `Assets/` 配下にある `.mat`（導入・編集済みサンプルコピーを含む v1 汎用・v1 専用変換済み、旧 `.shadergraph` の v1.1.1 既定値スナップショット表に基づく非上書き既定値補完と `m_Shader` / `m_Parent` 整理）および実 `.mat` を親に持つ Material Variant（親先行移行による `m_Parent` と子上書き境界の維持）を事前プレビュー付きで自動移行・再ベイクできるようにする（`[HDR]` 統一に伴う色値整合、旧 `_TimeSpeed` から「新マスター速度 = 1・直接 `Time` 項目 = `旧倍率 × 旧_TimeSpeed`・`TimeMap` 各チャンネル速度 = `旧_TimeSpeed`」への一組移行、旧物理番号 `TEXCOORD1` 等から論理 ID への移行時におけるプロジェクト内参照 `ParticleSystemRenderer` の既存 Streams 並び走査［参照先で意味が割れる・特定不能な `.mat` はプレビュー警告で旧配置維持または手動選択へ保留］、および旧 `FakeLight` Point マテリアルの原則 `Origin = Object` 初期化・旧 `_FakeLightParam`（xyz / w）と `_FakeLightParam_Data` 動的指定の引き継ぎ・`Bounds` 基準廃止による光源位置ずれ可能性のプレビュー警告と手直し案内を含む）。また旧 `.unitypackage`（v1.1.0 以前）で `Assets/UniVFX/` 内に出力された専用 `.shader` を `.meta` ごと保護してから更新する手順を移行ガイドに定める。
- **自動移行の対象外**：`AnimationClip` からの `material.*` 直接アニメーション（推奨外の使い方）、外部 C\# スクリプト内の文字列・ID 参照（`SetFloat` / `PropertyToID` / `MaterialPropertyBlock`）、および `ShaderVariantCollection` は移行保証の対象外とし、同じ新旧対応表から出力する移行ガイドで案内する（`AnimationClip` バインディングの補助変換は実装負担が小さい場合のみ検討する）。

---

<a id="uv2-d6"></a>

## 6\. モジュール構成と責務境界

**関連する設計判断**　[0003　出力先とテストの分離](docs/decisions/0003-generated-shader-output-and-test-layout.md)

| パス | 役割と境界 |
| --- | --- |
| Assets/UniVFX/Runtime/Shader/ | 純 HLSL 8 シェーダー（.shader）と、汎用・専用ベイク双方の唯一の計算正本となる機能別モジュール（HLSL/\*.hlsl）。パッケージ外アセットへ依存しない |
| Assets/UniVFX/Runtime/Script/ | ランタイム補助コンポーネント（UniVFX.asmdef：uGUI 用の UniVFXSetupCanvasUV、および Particle CustomData 同期・MPB 外部プロパティ入力・Mesh CustomData 注入・ParticleSystem 同期再生の単体メッシュ駆動 SingleParticle）。Mono / IL2CPP / CoreCLR で動作する最小限の標準 Unity API のみを使用する |
| Assets/UniVFX/Editor/Script/ | 機能別プロパティ・入力宣言スキーマ、Material Inspector GUI（IMGUI / ShaderGUI・Unity 公開 API ベース・Particle 本体／Trails の Vertex Streams 自動同期）、\#define 束縛＋正本 HLSL インライン展開による専用シェーダー生成器、VRChat アバター向け等のメッシュ（Pivot・静的 CustomData・拡張 Mesh.bounds 焼き込み・分割済みベースメッシュ生成）／AnimationClip ベイク補助、未ベイク検出・一括移行・再ベイク管理、ピクセル一致検査、Texture Picker・簡易素材生成、および C\# Editor Public API（UniVFXEditor.asmdef） |
| Assets/UniVFX/Samples\~/ | URP / Built-in RP 向けサンプルとスターターアセット |
| Assets/UniVFXGenerated/ | 利用者環境および開発環境での専用ベイクシェーダー既定出力先（リポジトリの配布パッケージ外） |
| Assets/Tests/ | 開発リポジトリ専用の Editor / Runtime 自動テスト・ピクセル一致検証と移行検証用フィクスチャ（配布パッケージ外） |
