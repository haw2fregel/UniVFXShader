# 0012　Spatial Field

accepted

> 空間情報入力を正規化レンジ付きの Spatial Field 1 基へ集約して採用する

## 背景

爆発の中心から外側へ向かって順番に進む Dissolve・発光減衰、足元から頭へ向かうスキャン消滅、VRChat でのカメラ近接フェードなどを、パーティクル放出速度からの逆算カーブや外部スクリプトでの距離計算なしに扱える空間情報入力を検討した。

当初案では各パラメータの入力元ドロップダウンへ `Point Distance`・`Axis Distance`・`Plane Distance`・`Direction Dot`・`Camera Distance`・`Local Height` の 6 種を直接並べる形が挙がったが、生の距離（メートル値）は `0..1` に正規化されていないため `Dissolve` 閾値や `TimeMap` 時間軸へ直接渡しても機能せず、項目ごとに開始／終了距離や軸ベクトルを持たせると定数バッファと UI が肥大化する。また、ピクセル座標で評価する空間値を頂点変形の入力や頂点段階の UV / `TimeMap` 計算へ無制限に渡すと、変形後座標を変形入力へ戻す循環依存や、4 頂点 Quad での球距離の直線補間ずれ（`UV Bend` 切替での見た目変化）が生じる。

## 決定

- <strong>Input 区画への </strong>**`Spatial Field`**<strong> 1 基集約と </strong>**`0..1`**<strong> 正規化</strong>：生の距離種別を各ドロップダウンへ直接並べる方式は採らず、マテリアルの Input 区画に 1 基の **`Spatial Field`** を設け、各パラメータの入力元からは正規化済み（`0..1`）の **`Spatial`** を単一選択できるようにする。未使用時は専用ベイクで設定プロパティと計算を完全除去する。
    - **形状モード（3 種）**：`Sphere`（`FakeLight` Point と共通化可能な `Origin + Offset` 基準の球距離）、`Plane / Height`（ローカルまたはワールドの指定軸・平面距離）、`Camera`（カメラからの距離。基準カメラを持たない uGUI `Screen Space - Overlay` Canvas は対象外とし、利用先診断で検出可能とする）。
    - **評価基準（2 種）**：`Pixel`（変形後のフラグメント位置で評価し、粗いポリゴンでも滑らかな球面・平面断面を得る）、および `Center / Object`（Particle の `Center` ストリームまたは動的・静的バッチング無効の `MeshRenderer` オブジェクト原点で評価し、1 粒・1 個体単位で内側から外側へ順番に反応させる。個別原点を持たない Canvas は対象外とし、ビルボード Particle で `Center` を選んだ場合は [0010](0010-particle-standard-streams-and-virtual-window.md) の自動ストリーム同期で `Center.xyz` を要求する）。
    - <strong>動的駆動対応の正規化レンジ（</strong>**`Start → End`**<strong>）</strong>：距離を `0..1` へ変換する `Start` / `End`（または基準位置＋幅）自体も `Time` や `CustomData` 等で駆動できるようにし、中心から外へ広がる衝撃波リングや移動スキャン面を単一マテリアル内で完結させる。動的駆動時に `Start > End` となった場合は反転（`1 → 0`）としてそのまま評価し、<code>&#124;End - Start&#124; &lt; ε</code> の同値・近接瞬間は 0 除算と `NaN` を防ぐため `step(Start, distance)` の段差（`0` または `1`）へ安全にフォールバックする。
- **一方向パイプラインと評価段階の整合ルール**：
    - 頂点段階の項目（`VertexAnimation`・パーツ別変形 `Progress` 等）では一方向パイプラインを守るため、`Pixel` 評価の `Spatial` の直接選択だけでなく **`TimeMap`**<strong> の時間軸・Slice・補間等をたどった先に </strong>**`Pixel`**<strong> 依存がある場合も含めて</strong> 参照不可とし（後から `TimeMap` 側の入力を変更する順序でも検証・防止する）、変形前に確定する `Center / Object`（または変形前頂点基準）のみを許可する。
    - フラグメント項目および UV / `_TimeMap` が `Pixel` 評価の `Spatial` を参照する場合は、非 Bend 時 `UVTransform` や `_TimeMap` の頂点段階サンプリング対象（個体共通条件）から除外してフラグメント段階で評価する（`BendUV` 自体は UV Bend ON 時のみ実行し、Bend OFF で `Pixel` 依存入力を参照する場合は素の `UVTransform` のみをフラグメント側で実行する）。また `UVRotate` や `Flipbook` 等の基本 UV 生成が `TimeMap` 経由を含め `Pixel` 依存入力を読む場合の扱い（頂点固定で拒否するか、依存する UV 生成からフラグメントへ移すか）は Phase 1 の入力元マトリクス一覧表で確定する。

## 採用しなかった案

- **6 種の生距離・内積を全パラメータの入力元ドロップダウンへ直接並べる案**：正規化レンジ（`Start → End`）や軸向きの設定場所が無くそのままでは `0..1` 前提の各機能で使えないうえ、選択肢と設定項目が過密になるため採用しない。
- <strong>空間情報を汎用入力元に入れず </strong>**`SurfaceFade`**<strong> と </strong>**`Mask`**<strong> の個別機能だけに分解する案</strong>：爆発の中心からの距離で `Dissolve`・`GradationMap` Offset・`TimeMap`・`Distortion` 強度を横断制御する用途を満たせないため採用しない。

## 関連判断

- [0008](0008-fakelight-point-origin-and-bounds-removal.md)：`FakeLight`（Point）の `Origin + Offset` 化（`Sphere` モードの基準点指定と共通化）
- [0010](0010-particle-standard-streams-and-virtual-window.md)：Particle 標準 Vertex Streams 統合と計算段階のベイク時最適化の安全条件

## 帰結

- [DESIGN.md](../../DESIGN.md) の「1. 設計原則」「3. シェーダー構成と処理パイプライン」へ反映した。
- [docs/features.md](../features.md) の「3.1 シェーダー基盤・CustomData 供給・描画環境」「3.4 表現拡張・省メモリ最適化」へ反映した。
- [ROADMAP.md](../../ROADMAP.md) の Phase 1・Phase 3 作業項目へ反映した。
