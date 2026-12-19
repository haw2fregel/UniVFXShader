# 0011　メッシュ変形と VRChat

accepted

> パーツ別頂点変形・2 点間曲線（ムチ）メッシュ変形と VRChat アバター向けメッシュ／Animation ベイク補助を採用する

## 背景

破片飛散・バリア展開や、しなるムチ・触手・曲線ビーム等の表現では、従来 Blender 等の外部 DCC ツールでボーンやカーブを仕込んだメッシュアニメーションを作成して Unity へ持ち込む必要があり、軌道や着弾点に応じた動的な変形も難しかった。また、[0007](0007-external-input-components-and-single-particle.md)・[0009](0009-single-particle-simulation-modes.md) で一般 Unity 開発向けに `SingleParticle` や外部入力コンポーネント群を採用した一方、独自 C\# ランタイムスクリプトが禁止される VRChat PC アバター環境へ制作物を持ち込む際の仕上げ経路が課題となっていた。

ただし、頂点データに焼き込んだローカル重心（`Pivot.xyz`）やオブジェクト原点を始点とする曲線変形は、シェーダーへオブジェクト空間の頂点と個体ごとの変換行列が届くことを前提とするため、CPU で頂点が事前変換される Dynamic Batching・非 Instancing の Mesh Particle や、ボーン変形後の座標が届く `SkinnedMeshRenderer`（VRChat アバター最適化ツールによる自動メッシュ統合を含む）では座標系が崩れる。また `AnimationClip`（`.anim`）への事前焼き出しでは実行時の乱数再抽選や動的ターゲットへのリアルタイム追従までは再現できないため、保証境界を明確に分ける必要がある。

## 決定

- **パーツ別頂点変形（3D シェーダー対象・Canvas 対象外）の採用**：Editor でメッシュの独立パーツごとにローカル重心（`Pivot.xyz`）と正規化 `PartID / PartRandom (w)` を頂点 UV（`float4` 1 本）へ事前焼き込みし、単一 `MeshRenderer`（1 ドローコール）内でパーツ別の拡縮・回転・飛散を行う。外からは `Progress` と `Spread`（または高さ・`Origin` からの距離順）でパーツ別進行度 `PartProgress` を算出し、`PartProgress`・`PartRandom` を後段の `Dissolve`・`GradationMap`・`Texture2DArray` Slice 等の入力元として選択可能にする。
- **2 点間曲線（ムチ）メッシュ変形（3D シェーダー対象・Canvas 対象外）の採用**：外部 DCC への往復なしにムチ・触手・鎖・曲線ビームを制作できるよう、自身の Transform を始点とし、外部入力（MPB 予約枠／VRChat アバターでは Animator 直接駆動＋ローカル相対座標切替／VRChat ワールドでは Udon MPB）から終点の `Position`・`Forward` を受ける 3 次曲線（エルミート／ベジェ）変形を採用する。進行度 `t` に応じた太さテーパー・しなり波・捻れを防ぐ基準 Up フレーム輸送により、<strong>3D チューブ／鎖等の断面変形（位置・法線・接線の同時回転）と VR 両目対応カメラ正面向きリボン展開の両方</strong>に対応する。あわせて Inspector で分割済みベースメッシュ（3D チューブ／クロス板／リボン）を生成（または同梱）し、曲線長に応じた UV スケール補正を備える。
- **頂点変形パイプラインと対象 Renderer 保証境界**：3D シェーダーの頂点変形はローカル微小変位（`VertexAnimation`）と構造変形（パーツ別変形／2 点間曲線変形／`Vertex Billboard`、原則排他とし曲線リボン展開と既存 Billboard の二重適用は行わない）の順序・法線および接線更新、ならびに `SingleParticle` の CPU 側頂点変形（`Mesh Simulate`）との併用境界（CPU 移動時に `Pivot` を同伴変換するか併用対象外として事前案内するか）を Phase 1 詳細設計で統一し、変形後の座標・法線を後段（`FakeLight` / Lighting / `Fresnel` / `SoftParticle` / `Spatial Field`）へ引き渡す。オブジェクト空間と個別原点を要するパーツ別変形・2 点間曲線変形は <strong>動的・静的バッチング無効の </strong><strong>`MeshRenderer`</strong><strong>（および GPU Instancing の Mesh）</strong> を保証対象とし、頂点が事前変換・結合される Dynamic Batching・Static Batching（`Batching Static`）・非 Instancing Particle・`SkinnedMeshRenderer`（アバター最適化ツールのメッシュ結合除外案内を含む）は対象外として区別する（子 Variant のみ変形を有効化するケースを含めた `DisableBatching` タグ付与・診断方針は Phase 1 で確定）。
- <strong>VRChat アバター向け </strong>**`.mesh`**<strong> / </strong>**`.anim`**<strong> ベイク補助の採用</strong>：独自 C\# スクリプト不可の VRChat PC アバター向け仕上げ出力として、① パーツ別 `Pivot + PartRandom`・静的 CustomData・最大変形量／終点範囲を覆う拡張 `Mesh.bounds` を焼き込んだ `.mesh` アセット出力、および ② `SingleParticle` や外部入力コンポーネントの再生結果を固定シード・固定時間の `Transform`＋外部入力予約枠（親子 Variant 合算ベイク自動保持と連動）カーブへ書き出す `AnimationClip`（`.anim`）出力を提供する。
    - **`.anim`**<strong> 出力の方式別判定と VRChat レイヤー制約</strong>：出力前に元構成を判定し、`Transform Simulate`＋MPB 予約枠駆動はそのまま出力可能、`Mesh Simulate` / `GPU Simulate` / `Mesh CustomData 注入`（頂点 `Custom1` 等を読む構成）は `Transform`＋予約枠駆動（必要なら元の共有マテリアルを変更せずアバター用マテリアル複製で入力元を予約枠へ付け替え）へ変換して一致確認できる範囲のみ対応し、再現できない構成（再生ごとの乱数再抽選・親 Particle の任意タイミング停止やシーク追従・動く別 Transform 終点へのリアルタイム追従・変換不能な頂点変形）は出力前に非対応または条件付きとして明示・停止する。あわせて VRChat アバターでの Gesture / FX レイヤーのマスク衝突および鏡クローンへのマテリアル反映条件（必要に応じた移動用親 Transform と Renderer 子の階層分離）を出力前に案内する。

## 採用しなかった案

- **2 点間曲線変形をカメラ正面向きリボン専用に限定する案**：Blender でのメッシュアニメーション持ち込みを置き換える主目的（立体的なムチ・鎖・触手）を満たせないため、基準 Up フレーム輸送による 3D 断面変形とリボン展開の両対応とする。
- **パーツ別変形や曲線変形を v2.1 以降へ先送りする案**：Bake-First 方針により未使用マテリアルでは専用ベイク後に 0 命令・0 プロパティとなり、頂点入力チャンネル割り当てや頂点変形順序は Phase 1 で一体設計する方が手戻りが無いため v2.0.0 に含める。

## 関連判断

- [0005](0005-bake-first-and-customdata-workflow.md)・[0006](0006-single-source-hlsl-and-bake-specialization.md)：Bake-First と単一正本 HLSL ベイク
- [0007](0007-external-input-components-and-single-particle.md)・[0009](0009-single-particle-simulation-modes.md)：外部入力コンポーネント群と `SingleParticle` 3 方式

## 帰結

- [DESIGN.md](../../DESIGN.md) の「3. シェーダー構成と処理パイプライン」「4. 専用シェーダー変換（ベイク）設計」「6. モジュール構成と責務境界」へ反映した。
- [docs/features.md](../features.md) の「2. 前提」「3.1 シェーダー基盤・CustomData 供給・描画環境」「3.2 専用シェーダー変換・一括管理・一致検査・公開 API」「3.3 Material Inspector の制作 UX・簡易素材生成」「3.4 表現拡張・省メモリ最適化」へ反映した。
- [ROADMAP.md](../../ROADMAP.md) の Phase 1〜3 作業項目へ反映した。
