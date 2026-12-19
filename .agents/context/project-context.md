# UniVFXShader

Unity 向けの多機能 VFX シェーダー（GitHub UPM・Releases / VCC / BOOTH / Asset Store 配布の OSS）です。URP・Built-in RP・uGUI Canvas（Unity 2022.3〜Unity 6）に対応し、汎用シェーダーでの制作と専用シェーダーへの変換（ベイク）による最適化を提供します。

## リポジトリの構成

### 文書

v2 の設計は `docs/idearoom/*.idea.json` を正本とします。編集は IdeaRoom で行い、生成された Markdown は直接変更しません。
実装時は下記の文書から必要な範囲を参照します。`docs/idearoom/*.md` は同じ正本をページ単位で読むための出力です。
更新時は [手順](../tools/idearoom/README.md) に従って `node .agents/tools/idearoom/sync.mjs render` と `node .agents/tools/idearoom/sync.mjs check` を実行し、正本・生成 Markdown・[生成記録](../tools/idearoom/outputs.json) の差分を同じ PR に含めます。

- `DESIGN.md`: 設計の基準（現在有効な設計のみ）
- `docs/features.md`: 目的から導いた必要機能の一覧（新しい設計案の判定対象）
- `docs/design/`: 個別機能の詳細設計・状態遷移
- `docs/decisions/`: 判断の経緯（1 判断 1 ファイル）
- `ROADMAP.md`: Phase 計画と現在地（暫定）
- `docs/research/`: 調査記録
- `docs/development.md`: 対応環境・テスト配置・配布ビルド
- `DOCUMENTATION.md`: 旧 v1.1.1 時点の利用者向け仕様書（v2.0.0 で Web ドキュメント等へ刷新・廃止予定）
- 設計や実装を判断する時は、コードより先にこれらの文書を読みます。

### コードとパッケージ境界

- `Assets/UniVFX/Runtime/Shader/`: シェーダー本体と `HLSL/`
- `Assets/UniVFX/Runtime/Script/`: ランタイム用コンポーネント・スクリプト（`UniVFX.asmdef`）
- `Assets/UniVFX/Editor/Script/`: Material Inspector と専用シェーダー変換・移行管理（`UniVFXEditor.asmdef`）
- `Assets/UniVFX/Samples~/`: Built-in RP / URP 向けサンプル
- `Assets/UniVFX/package.json`: UPM パッケージマニフェスト（`Assets/UniVFX/` 自体が UPM 配布ルート）
- `Assets/Tests/`: 開発用自動テスト配置先（整備予定・配布パッケージ対象外）
- 個々の型や関数の契約は実装ファイルの公開宣言・ガード節とサマリコメントで表し、テストは契約や動かして確かめるべき動作に合わせて用意します（対象ディレクトリに触れた時に規約が読み込まれます）。

> **OSS 公開を前提としています。リポジトリに置くのは、フォークした第三者にも意味がある内容だけにしてください。**
> 社内の固有名詞、個人環境（ローカルパスやマシン名）、個人の運用都合（費用・契約・名義の判断）は、ファイルにもコミットメッセージにも書かないでください。参照する時は一般化した表現に変換します。
> 文書やコメントはリポジトリの標準言語で、用語は一般的な技術用語で書きます。
