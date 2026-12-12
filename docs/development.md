# 開発環境・ビルド

UniVFXShader 本体の開発・動作確認・配布ビルドに関する手順をまとめるドキュメントです。

## 開発・検証対象環境

パッケージ本体は `Assets/UniVFX/`（マニフェスト: `Assets/UniVFX/package.json`、最低対応 `"unity": "2022.3", "unityRelease": "22f1"`）に配置し、単一パッケージで以下の環境を対象とします（経緯: [0004](decisions/0004-target-environments-and-distribution.md)・[0010](decisions/0010-particle-standard-streams-and-virtual-window.md)）。

| 区分 | 対象バージョン | 確認対象パイプライン・条件 |
| --- | --- | --- |
| **VRChat 現行正式版** | Unity `2022.3.22f1`（最低対応ライン） | Built-in RP / Single-Pass Instanced Stereo（PC アバターおよび PC／Quest ワールドを描画対象。Quest アバターは SDK Mobile シェーダー制限のため対象外・SDK 制限確認のみ） |
| **VRChat Unity 6 SDK 版** | Unity `6000.0.67f1` | Built-in RP / Single-Pass Instanced Stereo（SDK 3.11 系、PC／Quest 区分は同上） |
| **一般開発（LTS・現行版）** | Unity `2022.3.22f1` 以降 / `6000.3` LTS / `6000.6` | URP / Built-in RP / uGUI Canvas |
| **将来ランタイム先行検証** | Unity `6000.7` 以降（対応モジュール提供版） | デスクトップ向け Experimental CoreCLR Desktop Player ビルドでのランタイムスクリプト動作確認 |

## パッケージ境界とディレクトリ規約

- **配布ルート**：`Assets/UniVFX/` は GitHub UPM（`?path=/Assets/UniVFX`）等でそのまま利用者に配布されます。開発中の一時アセット、ベイク生成シェーダー、テストコードを `Assets/UniVFX/` 内に置かないでください。
- **専用シェーダー出力先**：既定の出力先はパッケージ外の `Assets/UniVFXGenerated/` です（経緯: [0003](decisions/0003-generated-shader-output-and-test-layout.md)）。開発リポジトリで動作確認用に生成した `Assets/UniVFXGenerated/` はコミット対象に含めません。

## 動作確認・一致検査・自動テスト

- **変換前後 HDR ピクセル一致検査ツール（整備予定）**：汎用シェーダーと専用ベイクシェーダーを、時刻や外部入力を固定した同一条件でトーンマップ前の線形浮動小数（HDR float RGBA）バッファへオフスクリーン描画し、許容誤差内の一致かつ `NaN` / `Inf`（非有限値）が発生しないことを自動検査するツールを用意します。
- **Editor / Runtime 自動テスト（整備予定）**：開発リポジトリ専用のテストを配布パッケージ外の `Assets/Tests/` に配置し、専用シェーダー変換・復帰・ピクセル一致検査、v1→v2 マテリアル移行、複数選択編集、Vertex Streams 診断などを検証します。
- **ゴーグル無しでの SPS-I・描画確認**：物理 VR ヘッドセットを用いない検証環境（Unity Editor の XR Mock HMD `SinglePassInstanced` モード／Game View `Both Eyes`、Frame Debugger、VRChat デスクトップモードおよび SDK ビルド検査）を基本の検証手段とし、両目ステレオ補正・コンパイル警告有無・SRP Batcher / GPU Instancing 状態・ベイク後 GPU 負荷を確認します。

## 配布ビルド（整備予定）

v2.0.0 では以下の 4 系統に向けたパッケージング手順を整備します。

- **GitHub**：Git URL からの UPM 導入（`?path=/Assets/UniVFX`）および Releases での `.unitypackage` 配布（v1 系の `.unitypackage` で `Assets/UniVFX/` 内に出力された旧ベイク資産を `.meta` ごと保護してから旧配布ファイルを整理・更新する移行手順を併せて整備）
- **VRChat Creator Companion（VCC / VPM）**：VPM パッケージおよびリポジトリインデックス生成
- **BOOTH**：配布用 `.unitypackage`（サンプル・導入案内同梱）
- **Unity Asset Store**：Asset Store 提出基準に準拠したパッケージ構成

---

リポジトリ管理用の AI Automation（Hook・Lint・設定テスト）については [.agents/tools/automation/README.md](../.agents/tools/automation/README.md) を参照してください。
