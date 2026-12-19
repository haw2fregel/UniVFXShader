# v1 から v2 への移行

関連する設計判断　[ADR 0002](./uv2-adr0002.md)

## 5\. 互換性と v1→v2 移行設計

- **内部識別子の綴り修正**：v1 のシェーダープロパティ・キーワードに含まれる綴り誤り（`_Frenel` → `_Fresnel`、`_FRIPBOOK` → `_FLIPBOOK` 等）は v2.0.0 で修正し、Editor 内の単一の新旧対応表で管理する（経緯: 0002）。　[ADR 0002](./uv2-adr0002.md)
- **一括移行・再ベイクの保証範囲と配布サンプルの責務分離**：パッケージ同梱の配布原本 `Samples~` はリリース前に開発側で v2 形式へ更新する。利用者向け一括管理ツールは、利用者プロジェクトの `Assets/` 配下にある `.mat`（導入・編集済みサンプルコピーを含む v1 汎用・v1 専用変換済み、旧 `.shadergraph` の v1.1.1 既定値スナップショット表に基づく非上書き既定値補完と `m_Shader` / `m_Parent` 整理）および実 `.mat` を親に持つ Material Variant（親先行移行による `m_Parent` と子上書き境界の維持）を事前プレビュー付きで自動移行・再ベイクできるようにする（`[HDR]` 統一に伴う色値整合、旧 `_TimeSpeed` から「新マスター速度 = 1・直接 `Time` 項目 = `旧倍率 × 旧_TimeSpeed`・`TimeMap` 各チャンネル速度 = `旧_TimeSpeed`」への一組移行、旧物理番号 `TEXCOORD1` 等から論理 ID への移行時におけるプロジェクト内参照 `ParticleSystemRenderer` の既存 Streams 並び走査［参照先で意味が割れる・特定不能な `.mat` はプレビュー警告で旧配置維持または手動選択へ保留］、および旧 `FakeLight` Point マテリアルの原則 `Origin = Object` 初期化・旧 `_FakeLightParam`（xyz / w）と `_FakeLightParam_Data` 動的指定の引き継ぎ・`Bounds` 基準廃止による光源位置ずれ可能性のプレビュー警告と手直し案内を含む）。また旧 `.unitypackage`（v1.1.0 以前）で `Assets/UniVFX/` 内に出力された専用 `.shader` を `.meta` ごと保護してから更新する手順を移行ガイドに定める。
- **自動移行の対象外**：`AnimationClip` からの `material.*` 直接アニメーション（推奨外の使い方）、外部 C\# スクリプト内の文字列・ID 参照（`SetFloat` / `PropertyToID` / `MaterialPropertyBlock`）、および `ShaderVariantCollection` は移行保証の対象外とし、同じ新旧対応表から出力する移行ガイドで案内する（`AnimationClip` バインディングの補助変換は実装負担が小さい場合のみ検討する）。
