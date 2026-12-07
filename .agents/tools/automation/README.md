# Automation（Hook / Lint）

リポジトリ内の AI 用 Hook（`SessionStart` / パス別ルール注入）と Lint を担う .NET 10 ツールです。外部 NuGet パッケージには依存しません。

## 前提

- .NET 10 SDK が必要です。リポジトリルートで `dotnet --version` が `10.` 系になることを確認してください（`global.json` で古い SDK に固定されている場合は調整します）。
- 通常の実行コマンドは [.agents/skills/repo-automation/SKILL.md](../../skills/repo-automation/SKILL.md) にまとめています。

## 仕組みと拡張

- 普段編集するのは `.agents/context/`、`.agents/rules/`、`.agents/skills/` です。
- ホストからのイベントは `hook --host`、手動実行と CI は `run` で受け付けます。
- セッション開始後に `Automation` のソースを変更した場合は、`Automation.csproj` を Release ビルドし直してください。
- Lint ルールを追加するには `.agents/tools/automation/Lint/Rules/` に `ILintRule` の具象クラスを置きます（登録一覧の編集は不要）。
  - `QuickAndFull`: 編集時と CLI の両方で実行
  - `FullOnly`: CLI で実行
- CI では全体 Lint を毎回実行し、Automation テストは本体・テスト・関連設定・テストワークフローが変更された場合だけ実行します。
