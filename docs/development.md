# 開発環境・ビルド

UniVFXShader 本体の開発・動作確認・配布ビルドに関する手順をまとめるドキュメントです。

## 開発環境

- Unity 2022.3 系（URP / Built-in RP / uGUI Canvas）
- パッケージ本体: `Assets/UniVFX/`（UPM マニフェスト: `Assets/UniVFX/package.json`）

## 動作確認・テスト

- Unity Editor 上でのコンパイル確認、シェーダー描画確認（URP / Built-in / uGUI Canvas）、および Editor テスト（`UniVFX.Tests.Editor`）で検証します。
- 詳細な実機確認手順・ベンチマーク手順は v2.0.0 実装に合わせて追記します。

## 配布ビルド（整備予定）

v2.0.0 の配布形式が確定した段階で、以下のビルド・パッケージング手順をここへ整備します。

- UPM（GitHub）
- VRChat 向け VCC（VPM）パッケージ
- 配布用 `.unitypackage`（BOOTH 等）
- Unity Asset Store 向けパッケージ

---

リポジトリ管理用の AI Automation（Hook・Lint・設定テスト）については [.agents/tools/automation/README.md](../.agents/tools/automation/README.md) を参照してください。
