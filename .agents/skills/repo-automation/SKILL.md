---
name: repo-automation
description: "このリポジトリの .agents 配下（Hook・Lint・ルール・設定）を変更・検証する時に開く"
---

# リポジトリ自動化（Automation）のビルドと検証

`.agents/` 配下の Hook・Lint・ルール・設定を検証する一次手順です。仕組みや拡張方法は [.agents/tools/automation/README.md](../../tools/automation/README.md) を参照してください。

## テスト

設定と hook の整合性を確認するテストです。結果は次の 2 段階で受け取ります。

1 段階目: 総評と失敗したテストの一覧だけを取得します（すべて成功なら最小出力で終わります）。

```sh
dotnet test ./.agents/tests/Automation.Tests.csproj -c Release -v q --nologo
```

2 段階目: 失敗があった時だけ、失敗したテストの詳細を取得します。

```sh
dotnet test ./.agents/tests/Automation.Tests.csproj -c Release --no-build --filter "<TestName>" --logger "console;verbosity=detailed"
```

## ビルド

Hook と Lint を担う `.agents/tools/automation/Automation.csproj` をビルドします。

```sh
dotnet build ./.agents/tools/automation/Automation.csproj -c Release -v q
```

## Lint

リポジトリ全体の整合性（必須構造・UTF-8・JSON 構文・ルール frontmatter・Markdown 相対リンク）を検証します。違反 0 件で無出力・終了コード 0 になります。

```sh
dotnet ./.agents/tools/automation/bin/Release/net10.0/Automation.dll run lint
```

## コンテキスト・パス別ルールの確認

```sh
dotnet ./.agents/tools/automation/bin/Release/net10.0/Automation.dll run context
dotnet ./.agents/tools/automation/bin/Release/net10.0/Automation.dll run rules Assets/UniVFX/Editor/Script/Foo.cs
```

`run rules <path...>` は指定パス（未作成も可）に一致するルールと `paths` パターンを表示します。コマンド本体は既読状態に触れませんが、AI ホストのシェル経由で実行した場合は外側の Hook によるコマンド文字列照合で対象ルールが既読化されることがあります。

## C# の検査と修正

`.agents/lint.json` の対象を確認します。まず `run lint` で指摘を読み、`run fix` の後で差分と残る指摘を確認します。ファイルを絞る場合は `run lint <path...>` と `run fix <path...>` に同じパスを渡します。

```sh
dotnet ./.agents/tools/automation/bin/Release/net10.0/Automation.dll run fix
git diff
dotnet ./.agents/tools/automation/bin/Release/net10.0/Automation.dll run lint
```

名前付き引数も確認する場合は `--project` に対象の `.csproj` を指定します。SDK プロジェクトでは Release を検査し、修正の保存前に Debug でも照合します。両構成で参照先が解決できるようにビルドしておきます。Unity ではエディターで生成した `.csproj` と参照用の DLL が必要です。

Automation 本体とテストはプロジェクトを分けて実行します。ファイルを絞る場合は、同じプロジェクトのコンパイル対象をまとめて指定します。

```sh
dotnet ./.agents/tools/automation/bin/Release/net10.0/Automation.dll run lint --project .agents/tools/automation/Automation.csproj
dotnet ./.agents/tools/automation/bin/Release/net10.0/Automation.dll run fix --project .agents/tools/automation/Automation.csproj
git diff
```

Automation を修正したら再ビルドして、同じ条件で再検査します。
