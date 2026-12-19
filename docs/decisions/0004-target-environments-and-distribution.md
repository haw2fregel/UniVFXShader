# 0004　対象環境と配布

accepted

> Unity 2022.3〜Unity 6 と 4 配布チャネルを単一パッケージで対象とし表現拡張を含めてリリースする

## 背景

v2.0.0 の計画にあたり、土台改修（純 HLSL 化・VRChat 対応・複数選択・移行ツール）だけで先行リリースするか表現拡張も含めるか、また対応 Unity バージョンと配布チャネルをどこまで広げるかを検討した。2026 年 12 月時点で VRChat は現行正式版の Unity `2022.3.22f1` に加え Unity 6 ベースの SDK（`6000.0.67f1` 対象）のオープンベータを開始しており、一般の Unity 開発では Unity 6.3 LTS（`6000.3`）および最新 Supported 版（`6000.6`）が使われ、次期メジャーバージョン（Unity 7）での CoreCLR 本格移行に向けた Experimental CoreCLR Desktop Player モジュールも Unity `6000.7`（`6000.7.0a2`）以降で提供されている。

## 決定

- **リリース範囲**：段階リリースに分割せず、純 HLSL 化・VRChat 対応・Editor UX 刷新・一括移行／再ベイク・表現拡張を含めて v2.0.0 として仕上げる。個別拡張の詳細仕様と採否は既存の処理順序・一方向依存を崩さない基準で各 Phase の設計時に確定する。
- **対応環境**：`Assets/UniVFX/package.json` の最低バージョン指定 `"unity": "2022.3"` による単一パッケージ構成を維持し、以下の環境を検証対象とする。
    - VRChat 現行正式環境：Unity `2022.3.22f1`（Built-in RP：PC アバター・PC／Quest ワールドを描画対象とし、SDK Mobile シェーダーのみ許可される Quest アバターはカスタムシェーダー描画対象外として区別する）
    - VRChat Unity 6 SDK 環境：Unity `6000.0.67f1`（Built-in RP：同上）
    - 一般 Unity 開発環境：Unity `2022.3` LTS、`6000.3` LTS、`6000.6`（URP / Built-in RP / uGUI Canvas）
    - 将来互換の先行検証：Experimental CoreCLR Desktop Player モジュールが提供される Unity `6000.7` 以降のデスクトップビルドでのランタイム動作確認
- **配布チャネル**：GitHub（Git URL UPM `?path=/Assets/UniVFX` および Releases `.unitypackage`）、VRChat Creator Companion（VCC / VPM リポジトリ）、BOOTH、Unity Asset Store の 4 系統に対応する。

## 採用しなかった案

- **土台改修のみで v2.0.0 を先行リリースし、GradationMap・Texture2DArray・FlowMap 等を後続マイナー版へ送る案**：純 HLSL の頂点入力（Vertex Streams）・サンプラー構造・専用シェーダー生成器の設計は表現拡張の要件と密接に関わるため、最初から一体で設計・検証して完成度の高いメジャー版として届ける方針を採る。
- **対応環境を Unity 2022.3 のみに限定する案**：VRChat SDK 自身の Unity 6 移行が始まっており、一般開発でも Unity 6 LTS が主流になっているため採用しない。
- **Unity バージョン別・レンダーパイプライン別にパッケージ本体を分割する案**：リリース管理と移行導線が複雑になるため、単一パッケージ（URP 非依存マニフェスト＋`PackageRequirements`）で全環境をカバーする構成を採る。

## 帰結

- [DESIGN.md](../../DESIGN.md) の「対応環境と配布チャネル」へ反映した。
- [docs/development.md](../development.md) の「開発・検証環境」「配布ビルド」へ反映した。
- [ROADMAP.md](../../ROADMAP.md) の Phase 構成と完了条件へ反映した。
