# 0013　Composite A / B

accepted

> 共有スカラー入力 2 枠（Composite A / B）を一方向依存で採用する

適用例を開く（関連　[リングを一周する光](../idearoom/uv2-composite.md)）

## 背景

[0010](0010-particle-standard-streams-and-virtual-window.md) では、定数バッファ（`_Data` 選択プロパティ群）と Inspector 項目の肥大化（200 成分超）を防ぐため、全パラメータへ個別に 2 枠目の入力と演算ミキサーを持たせる案を不採用とし、各パラメータの単一選択を維持した。

個体（粒）ごとの乱数幅や寿命カーブは Particle 標準 `CustomData` モジュールの `Random Between Two Constants / Curves`（単体メッシュでは外部入力コンポーネントや `SingleParticle`）で表現できる一方、<strong>1 粒・1 メッシュの中で UV や空間位置（</strong>**`Spatial`**<strong>）に応じて演出の開始時刻をずらす表現</strong>（例：リング一周や斬撃を `U = 0..1` に展開し、`Particle Time` から `UV0.x` 分だけ遅らせた進行度を `TimeMap` の時間軸へ渡して発光・色変化・Dissolve を同じ順序で走らせる表現）や、`(1 - Spatial) × Custom1.x` のようなスカラー減衰合成は、単一選択だけでは組み立てられなかった。

また、`Composite` と `TimeMap` の相互参照を許して設定次第で評価順を入れ替える構成にすると、選択状態によって UI の選択肢が動的に増減して操作の予測が難しくなるほか、親マテリアルと子 Material Variant で別々の項目を上書きした際に単体 Inspector の検査をすり抜けて循環参照が生じる懸念があった。

## 決定

- <strong>Input 区画への共有スカラー入力 2 枠（</strong>**`Composite A`**<strong> / </strong>**`Composite B`**<strong>）の配置</strong>：各パラメータの入力選択は従来どおり単一選択を維持したまま、マテリアルの Input 区画に折りたたみ式の共有スカラー入力枠を 2 枠（`Composite A` / `Composite B`）設け、`TimeMap`（時間軸・Slice）および各パラメータの入力元から単一選択できるようにする。プロパティ予算は 1 枠あたり `Vector4` 2 本（入力元・演算・`OneMinus` フラグ・出力モード保持用 1 本＋数値パラメータ `ScaleA, ScaleB, Offset, Weight` 用 1 本）、2 枠合計 `Vector4` 4 本とする。
- **一方向依存の固定（循環参照の構造的排除）**：シェーダー内の評価順を **`基本入力 → Spatial Field → Composite A / B → TimeMap → 各パラメータ`** の完全一方向に固定する。`Composite` 同士の接続は不可とし、`Composite` の入力候補には `TimeMap` を含めず、前段の `Spatial Field`（`Start / End` 等）からも `Composite`・`TimeMap` を逆参照しない。これにより、親子 Material Variant の上書き組み合わせを含め、循環参照が構造上発生しないようにする。
- <strong>入力候補・要素別 </strong>**`OneMinus`**<strong> / </strong>**`Scale`**<strong>・合成演算・出力モード</strong>：
    - **入力候補**：`Time`、`Particle Time`、`CustomData`・MPB 外部入力予約枠、標準 Particle Vertex Streams、変形・回転・Flipbook・`UVTransform` 前の基本 UV 成分（`UV0.x / y`・`UV1.x / y`、および Trails 経路専用で前段の基本入力展開時に生の `PercentageAlongTrail` ストリームと未変換 `UV0.y` から取り出す未変換 `Trail 0-1 UV` 成分。描画用の `InitUV` 補正とは区別して頂点・フラグメント［補間後］双方が同じ未変換値を参照し、非供給の Particle 本体側や非 Trails Renderer では選択不可・診断対象とする）、`VertexColor` 各成分、および正規化空間入力 `Spatial` からスカラー値を 2 つ選択する（uGUI Canvas 等で供給されないストリームや `Screen Space - Overlay` での `Camera` モード `Spatial` は、既存の入力元マトリクスと診断ルールに従う）。
    - <strong>要素別の前処理（</strong>**`OneMinus`**<strong> → 個別 </strong>**`Scale`**<strong>）</strong>：各入力 `x` には先に <strong>`OneMinus`</strong><strong>（有効時 </strong>**`1 - x`**<strong>、</strong>**`0..1`**<strong> 範囲を維持した向き反転）</strong> を適用してから個別の <strong>`Scale`</strong><strong>（</strong>**`ScaleA`**<strong> / </strong>**`ScaleB`**<strong>）</strong> を掛ける。これにより、UV 向き反転時のオフセット暗算を不要にしつつ、全体の再生速度（`ScaleA`）と空間側の時間差幅（`ScaleB`）を独立に調整できるようにする。
    - **合成演算と出力モード**：前処理後の 2 値 `a, b` を `Add`（`a + b`）・`Subtract`（`a - b`）・`Multiply`（`a * b`）・`Blend`（`lerp(a, b, Weight)`、`Weight` は `0..1`）の 4 種から選んで合成し、`Offset` を加算した値 `v` に対して出力モードを適用する。出力モードは `Raw`（`v` そのまま）・`Saturate`（`0..1` クランプ、開始時刻までの `0` 待機と 1 回再生向け）・`Repeat`（`v - floor(v)`、負値入力時も負の剰余にならない周期 `1` の `0..1` 反復）・`PingPong`（<code>1 - &#124;2 \* Repeat(v / 2) - 1&#124;</code>、負側を含む偶数で `0`・奇数で `1` となる周期 `2` の往復）の 4 種とする（`TimeMap` 側のチャンネル別 Speed・Wrap と `Composite` 出力モードの適用順は Phase 1 / Phase 3 詳細設計で確定する）。
- **評価段階（頂点／フラグメント）の整合ルール**：
    - 評価段階は枠単位の固定ではなく、利用先と入力元の性質で決める。頂点段階の項目（`VertexAnimation` とその変形用 `UVTransform`・パーツ別変形 `Progress` 等）では、一方向パイプラインを守るため `Pixel` 評価の `Spatial` を含む `Composite` の参照（`TimeMap` 経由を含む）を禁止し、変形前に確定する入力（未変換 `Trail 0-1 UV` を含む生の基本 UV・頂点カラー・`Center / Object` 評価 `Spatial`・個体共通入力）のみを許可する。単体マテリアル内で利用先を先に設定して後から `Composite`・`TimeMap` 側の入力元を変更する順序に加え、親または子 Material Variant の編集によって継承先の実効設定でのみ禁止経路が成立するケースも含め、親子 Variant ツリー内の各マテリアルの実効設定ごとに頂点項目から入力元まで依存をたどって（Inspector・公開 API・一括診断・ベイク前検査で）検証・防止する。
    - フラグメント項目および `TimeMap`・フラグメント描画機能用の `UVTransform` から参照する場合、UV 成分・頂点カラー・`Pixel` 評価 `Spatial` のように <strong>1 個体内で一定でない（場所依存の）入力を含む </strong>**`Composite`** は、4 頂点ポリゴン等での非線形出力（`Saturate` / `Repeat` / `PingPong`［例：両端 `UV.x = 0, 1` の頂点で `Repeat` すると両端とも `0` になり中央の変化が消える問題］や `TimeMap` カーブ）の頂点間補間潰れを防ぐため、頂点属性をフラグメントへ線形補間した後にフラグメント段階で合成・評価する。これに依存する `_TimeMap` サンプリングおよびフラグメント描画機能用の `UVTransform` も個体共通頂点最適化の対象から除外してフラグメント評価とする一方、頂点変形用の `UVTransform` は変形前に値が揃う入力のみで常に頂点段階評価とし（同じ `Composite` 枠を頂点項目とフラグメント項目で兼用する場合は、頂点側は変形前の頂点値、フラグメント側は補間後の属性からそれぞれ評価する）、場所依存入力を時間軸・Slice に使う `TimeMap` を頂点段階の項目（頂点変形用 `UVTransform` を含む）から参照する設定も禁止する。
- **自動ストリーム同期と親子 Variant 合算ベイク**：
    - 親子 Material Variant ツリー内の各マテリアルの実効設定において、確定 OFF でない（有効またはベイク保護された機能フラグにより実行時に有効化され得る）利用先から `TimeMap`（時間軸・Slice）経由を含めて到達可能な `Composite` 枠が要求する標準 Particle Stream は、[0010](0010-particle-standard-streams-and-virtual-window.md) の仮想ストリーム窓と自動同期に含める。利用先側の選択時だけでなく、間接参照を組んだ後に上流の `TimeMap` や `Composite` の設定・入力元を変更した際にも同期判定を更新する。
    - 専用ベイク時は、親子 Material Variant ツリー内の各マテリアルの実効設定ごとに「確定 OFF でない（有効またはベイク保護等で実行時に有効化され得る）利用先 →（`TimeMap` の時間軸・Slice 経由を含む）→ 到達する `Composite` 枠 → その入力元」の到達可能な和集合を求め、ツリー全体でどの確定 OFF でない機能からも到達しない未参照の `Composite` 枠は、子 Variant に数値の上書きが残っている場合でも専用 `.shader` 生成物から設定 Property・計算・その枠のみが要求する Stream / MPB 予約枠を完全除去する（`.mat` 側の保存値・子の上書き状態自体は破棄せず、汎用シェーダーへ復帰した際には未参照枠を含む子の `m_Parent` と上書き値を維持・復元する）。入力元セレクタ・演算・`OneMinus`・出力モード自体は [0010](0010-particle-standard-streams-and-virtual-window.md) と同じくベイク時確定（実行時切替・ベイク保護対象外）とし、到達した `Composite` 枠内では数値パラメータ `ScaleA / ScaleB / Offset / Weight` のみをベイク保護・子孫上書き時の動的プロパティ保持対象とする（他の有効機能におけるテクスチャ等を含む子孫上書き保持は従来どおり維持する）。親子 Variant 間で到達可能な同一 `Composite` 枠の固定セレクタや演算モードが食い違い共有の単一専用 `.shader` 上で再現できない構成は、親子関係を切断したり親の値で黙って置換したりせず、ベイク前に理由を診断表示して無変更とする（軽量な分岐保持で吸収する範囲との線引きは Phase 1 / Phase 2 で確定する）。

## 採用しなかった案

- **`Composite`**<strong> と </strong>**`TimeMap`**<strong> の双方向参照を許可し設定に応じて評価順を切り替える案</strong>：`TimeMap` 出力に対する縦軸の乗算（`TimeMap.R × Spatial` 等）が可能になる一方、選択状態によって Inspector の選択肢が動的に消える複雑さや、親子 Material Variant 越しに別項目を上書きした際の循環参照リスクが生じるため初期仕様では採用しない（一方向仕様は上位互換を保ったまま将来の解禁余地を残せる）。
- <strong>合成後の単一 </strong>**`Scale`**<strong>・</strong>**`Offset`**<strong> のみを持ち入力別の </strong>**`OneMinus`**<strong>・</strong>**`Scale`**<strong> を持たない案</strong>：`Particle Time - UV0.x` で再生速度を変えると空間側の時間差幅まで同時に変化してしまい、また `(1 - Spatial) × Custom1.x` のような `0..1` 反転乗算を単一乗算と全体オフセットだけでは表現できないため採用しない。
- **`Composite`**<strong> 同士の多段接続を許可する案</strong>：依存段階と評価条件の管理が複雑化し、自由な機能スタック構築を扱う別企画との責務境界が曖昧になるため採用しない。

## 関連判断

- [0005](0005-bake-first-and-customdata-workflow.md)・[0006](0006-single-source-hlsl-and-bake-specialization.md)：Bake-First と単一正本 HLSL・親子 Variant 合算ベイク
- [0010](0010-particle-standard-streams-and-virtual-window.md)：単一選択の維持、Particle 標準 Vertex Streams の仮想ストリーム窓・自動同期、および頂点段階計算の安全条件
- [0012](0012-spatial-field-normalized-input.md)：正規化空間入力 `Spatial Field` と頂点／フラグメント評価段階の整合ルール

## 帰結

- [DESIGN.md](../../DESIGN.md) の「1. 設計原則」「3. シェーダー構成と処理パイプライン」「4. 専用シェーダー変換（ベイク）設計」へ反映した。
- [docs/features.md](../features.md) の「2. 前提」「3.1 シェーダー基盤・CustomData 供給・描画環境」「3.2 専用シェーダー変換・一括管理・一致検査・公開 API」「3.4 表現拡張・省メモリ最適化」へ反映した。
- [ROADMAP.md](../../ROADMAP.md) の Phase 0〜3 作業項目へ反映した。
