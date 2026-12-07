---
description: "Skill ディレクトリ（.agents/skills/）の規約。配置と frontmatter の形式を定める"
paths:
  - ".agents/skills/**"
---
# Skill の書き方 `.agents/skills/`

このリポジトリで実行する一次手順を Skill として配置するディレクトリです。Claude Code、Codex、および Antigravity はここを直接読み込みます（設定方法はルートの `README.md` を参照してください）。

## 書き方

- 1 ディレクトリにつき 1 つの Skill を置き、`<skill名>/SKILL.md` の構成にします。
- `.agents/skills/` 直下のすべてのディレクトリに `SKILL.md` を配置します。
- frontmatter には `name` と `description` を書きます。`description` には「どのような場面で開くか」の条件を書きます。
- 本文にはそのまま実行できる手順だけを書きます。背景や詳しい解説は `docs/` 側に置き、ここからリンクして参照します。
