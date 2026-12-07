# UniVFXShader

Unity 向けの多機能 VFX シェーダー（UPM / VCC / Releases 配布の OSS）です。URP・Built-in RP・uGUI Canvas に対応し、汎用シェーダーでの制作と専用シェーダーへの変換（ベイク）による最適化を提供します。

## リポジトリの構成

### 文書

- `DESIGN.md`: 設計の基準（現在有効な設計のみ）
- `docs/features.md`: 目的から導いた必要機能の一覧（新しい設計案の判定対象）
- `docs/decisions/`: 判断の経緯
- `ROADMAP.md`: Phase 計画と現在地（暫定）
- `docs/research/`: 調査記録
- `docs/development.md`: ビルドと動作確認
- 設計や実装を判断する時は、コードより先にこれらの文書を読みます。

### 現行コード

- `Assets/UniVFX/Runtime/Shader/`: シェーダー本体と `HLSL/`
- `Assets/UniVFX/Runtime/Script/`: ランタイム用コンポーネント・スクリプト
- `Assets/UniVFX/Editor/Script/`: Material Inspector と専用シェーダー変換・管理機能
- `Assets/UniVFX/Samples~/`: Built-in RP / URP 向けサンプル
- `Assets/UniVFX/package.json`: UPM パッケージマニフェスト
- 個々の型や関数の契約は実装ファイルの公開宣言・ガード節とサマリコメントで表し、テストは契約や動かして確かめるべき動作に合わせて用意します（対象ディレクトリに触れた時に規約が読み込まれます）。

> **OSS 公開を前提としています。リポジトリに置くのは、フォークした第三者にも意味がある内容だけにしてください。**
> 社内の固有名詞、個人環境（ローカルパスやマシン名）、個人の運用都合（費用・契約・名義の判断）は、ファイルにもコミットメッセージにも書かないでください。参照する時は一般化した表現に変換します。
> 文書やコメントはリポジトリの標準言語で、用語は一般的な技術用語で書きます。
