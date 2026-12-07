# DESIGN（UniVFXShader）

現在有効な設計だけをまとめるドキュメントです。

UniVFXShader は、高度な VFX 表現を手軽に作れる Unity 向けの多機能 VFX シェーダーです。汎用シェーダーで制作・調整し、仕上げ時に専用シェーダーへ定数固定・未使用機能削減でベイクして軽量化します。

> **この文書には「現在有効な設計」だけを書きます。**

## ここに書かないもの

| 内容 | 記載先 |
| --- | --- |
| 機能の一覧と使われ方 | [docs/features.md](docs/features.md) |
| 判断の経緯と履歴 | [docs/decisions/](docs/decisions/) |
| Phase 計画 | [ROADMAP.md](ROADMAP.md) |
| 調査記録 | [docs/research/](docs/research/) |
| ビルドと開発環境 | [docs/development.md](docs/development.md) |

## v2.0.0 の確定方針

- **従来型の多機能シェーダーを改修する**：既存の機能構成・処理順序・操作感を維持したまま改修する。
- **純 HLSL 化と依存整理**：全 8 シェーダー（URP 4 種・Built-in RP 4 種）を純 HLSL 化し、`com.unity.shadergraph` 依存と VFXGraph（`UniVFXGraph`）を撤去する。
- **対応環境**：VRChat（Built-in RP / Single-Pass Instanced Stereo / Unity 2022.3 系）と通常の Unity 開発（URP / Built-in RP / uGUI Canvas）に対応する。
- **互換性と移行**：一括移行・再ベイクツールで v1 汎用／専用マテリアルを v2 へ移行できるようにする。v2 内部では汎用版と専用ベイク版の描画一致を基準とする。

詳細なモジュール構成・プロパティ設計・ベイク仕様は、各 Phase の設計確定に合わせてこの文書へ追記します。
