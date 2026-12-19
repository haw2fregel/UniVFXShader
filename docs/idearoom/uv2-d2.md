# 対応環境と配布

関連する設計判断　[ADR 0004](./uv2-adr0004.md) [ADR 0010](./uv2-adr0010.md)

## 2\. 対応環境と配布チャネル

単一パッケージ（`Assets/UniVFX/package.json`、最低対応 `"unity": "2022.3", "unityRelease": "22f1"`）で以下の環境と配布先に対応する（経緯: 0004・0010）。　[ADR 0004](./uv2-adr0004.md) [ADR 0010](./uv2-adr0010.md)

### 対応・検証対象環境

- **VRChat 環境（Built-in RP / Single-Pass Instanced Stereo）**：Unity `2022.3.22f1`（現行正式版・パッケージ最低対応ライン）および Unity `6000.0.67f1`（VRChat Unity 6 SDK 環境）。PC アバターおよび PC／Quest ワールドをシェーダー描画対象とし、VRChat SDK の Mobile シェーダーのみ許可される Quest（Android）アバターはカスタムシェーダー描画保証の対象外として区別する（SDK 制約との切り分け確認を行う）。開発時のステレオ描画検証は物理 VR ヘッドセット無しの環境（XR Mock HMD の Single-Pass Instanced モード・VRChat デスクトップ／SDK 検証）を基準に行う。
- **一般 Unity 開発環境（URP / Built-in RP / uGUI Canvas）**：Unity `2022.3.22f1` 以降の `2022.3` LTS、`6000.3` LTS、`6000.6`（現行 Supported 版）。
- **将来ランタイムの先行検証**：次期メジャー世代（Unity 7）での CoreCLR 移行に備え、Experimental CoreCLR Desktop Player モジュールが提供される Unity `6000.7` 以降のデスクトップビルドでランタイムスクリプトの動作を確認する。

### 配布チャネルとパッケージ境界

- **配布先**：GitHub（Git URL UPM `?path=/Assets/UniVFX` および Releases `.unitypackage`）、VCC（VPM リポジトリ）、BOOTH、Unity Asset Store。
- **依存の最小化**：`package.json` の `dependencies` は `com.unity.ugui` のみとし、`com.unity.shadergraph` 依存と VFXGraph 対応は撤去する（経緯: 0001）。Built-in RP / VRChat プロジェクトへ不要なパッケージを導入させないため、`package.json` および `.asmdef` には URP や AudioLink 等の外部パッケージ依存を追加しない。　[ADR 0001](./uv2-adr0001.md)
