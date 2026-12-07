# ROADMAP（UniVFXShader）

現在どの Phase にいて、次に何をするかを確認するための暫定計画です。

- Phase 0 進行中（v2.0.0 準備）

> **ここにあるのは暫定の計画であり、確定した設計ではありません。**
> Phase の内容・順序・完了条件は、作業を進める中で見えた状況に合わせて変更して構いません。確定した判断は `docs/decisions/` に、現在有効な設計は `DESIGN.md` に記載します。

## Phase 0: v2.0.0 準備と設計土台の整備 :進行中

- [x] `v2.0.0` ブランチ作成と AI 作業用テンプレートの取り込み
- [ ] `DESIGN.md`・`docs/features.md`・未決定事項の整理

## Phase 1: 純 HLSL 化・VRChat 土台

- [ ] VFXGraph 撤去と `com.unity.shadergraph` 依存の整理
- [ ] 全 8 シェーダーの純 HLSL 化と VRChat（SPS-I）対応
- [ ] 基本品質の改善（`[HDR]` 統一、Canvas 途中原点 BendUV の根本解決 等）

## Phase 2: Editor UX・一括移行と再ベイク

- [ ] 複数マテリアル選択編集・Inspector 共通化
- [ ] 一括移行・ベイク・戻し・再ベイクツールの整備
- [ ] 既存機能の操作性向上と Inspector 内プレビュー・簡易素材生成の検討

## Phase 3: 表現拡張（採用範囲は別途確定）

- [ ] GradationMap・Texture2DArray・FlowMap・AudioLink 等の設計と実装

## Phase 4: 配布整備・ドキュメント・実機検証

- [ ] VCC（VPM）・BOOTH・UPM 配布整備とサンプル刷新
- [ ] 日英ドキュメント更新、移行・実機・性能検証
