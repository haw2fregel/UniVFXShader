# 設計判断の記録

記録は 13 件。各ページに原文の背景、決定、採用しなかった案、帰結を収録。過去の記録と現行仕様で差があるときは基本設計を参照する。　[参照](./uv2-design.md)

## 入力と描画

共有スカラー入力 2 枠（Composite A / B）を一方向依存で採用する　[ADR 0013](./uv2-adr0013.md)

空間情報入力を正規化レンジ付きの Spatial Field 1 基へ集約して採用する　[ADR 0012](./uv2-adr0012.md)

Particle 標準 Vertex Streams を仮想ストリーム窓と定型ペアで統合し最低対応を Unity 2022.3.22f1 とする　[ADR 0010](./uv2-adr0010.md)

FakeLight 点光源の Bounds 基準を廃止し Origin（Object 原点または外部入力）＋ Offset に統一する　[ADR 0008](./uv2-adr0008.md)

## ランタイムとメッシュ

外部入力コンポーネント群（Particle / MPB / Mesh / SingleParticle）と MPB 予約枠を採用する　[ADR 0007](./uv2-adr0007.md)

SingleParticle の反映方式を Transform / Mesh / GPU Simulate の 3 種に分離する　[ADR 0009](./uv2-adr0009.md)

パーツ別頂点変形・2 点間曲線（ムチ）メッシュ変形と VRChat アバター向けメッシュ／Animation ベイク補助を採用する　[ADR 0011](./uv2-adr0011.md)

## ベイクと移行

全 8 シェーダーを純 HLSL 化し Shader Graph 依存と VFXGraph 対応を撤去する　[ADR 0001](./uv2-adr0001.md)

本番利用は専用シェーダーへのベイクを標準前提とし Animation 等からの動的制御は CustomData コンポーネント経由を基本とする　[ADR 0005](./uv2-adr0005.md)

シェーダー計算ロジックを HLSL 単一正本に統合し C\# 側の数式二重管理を廃止する　[ADR 0006](./uv2-adr0006.md)

内部プロパティ・キーワードの綴り誤りを修正しマテリアル一括移行ツールで吸収する　[ADR 0002](./uv2-adr0002.md)

## 配布と運用

専用シェーダーの既定出力先を Assets/UniVFXGenerated とし開発テストをパッケージ外へ分離する　[ADR 0003](./uv2-adr0003.md)

Unity 2022.3〜Unity 6 と 4 配布チャネルを単一パッケージで対象とし表現拡張を含めてリリースする　[ADR 0004](./uv2-adr0004.md)
