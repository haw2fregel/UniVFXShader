---
description: "Assets/UniVFX 配下の実装規約。HLSL 単一正本・ピクセル一致検査・マルチ環境境界を定める"
paths:
  - "Assets/UniVFX/**"
---
# `Assets/UniVFX/` の実装を変更する時の規約

`docs/features.md` で必要な動作を、`DESIGN.md` で一方向パイプラインの順序・対応環境・モジュール境界を先に確認します。

## HLSL 単一正本と専用ベイク変換

- **HLSL 単一正本と数値安全性（C# での数式二重実装禁止）**：シェーダーの処理順序と計算式は `Runtime/Shader/HLSL/` の `.hlsl`（型付き関数＋コンパイル時 `#if` 条件と実行時 uniform 条件を区別した薄いマクロ境界）のみを正本とし、`Editor/Script/` の C# 側に計算式を文字列として二重記述しないでください。HLSL では 0 除算・ゼロ長 `normalize`・`pow` 異常値・逆順 `smoothstep` 等の `NaN` / 未定義動作を防ぎます。C# のベイク生成器は `Properties` / `CBUFFER` 宣言、真偽確定済みの UniVFX 設定のみの `#define` 束縛（Canvas `_MainTex`・`UNITY_UI_CLIP_RECT`・Stencil 等の Renderer 供給入力とベイク保護対象は保持）、正本 HLSL 群の内容ハッシュ記録、および確定無効ブロック除去・自己完結展開だけを担い、トーンマップ前 HDR float RGBA での変換前後ピクセル一致検査（非有限値検出を含む）で描画一致を確認します。
- **マルチ環境・バッチング制約の維持**：`package.json` と `.asmdef` に URP や AudioLink 等の外部パッケージ依存を追加しないでください。URP 用シェーダー（汎用版・専用ベイク出力の双方）には SubShader 先頭に `PackageRequirements`（`com.unity.render-pipelines.universal`）を指定して Built-in RP 環境でのエラーを防ぎ、URP の SRP Batcher 互換（`UnityPerMaterial` CBUFFER の全パス一致）、VRChat Single-Pass Instanced Stereo / GPU Instancing 対応、および Unity 公開 API のみでの Editor 実装を維持します。

## パッケージ配布ルートと `.meta` 管理

- **配布境界**：`Assets/UniVFX/` はそのまま Git URL UPM（`?path=/Assets/UniVFX`）等の配布対象になります。ベイク生成物（既定は `Assets/UniVFXGenerated/`）や開発用自動テスト（`Assets/Tests/`）、一時検証アセットを `Assets/UniVFX/` 内に置かないでください。
- **`.meta` と GUID の保全**：`Assets/` 配下でファイルやフォルダを追加・移動・削除する時は対応する `.meta` を必ず対で更新し、既存の公開シェーダーやスクリプトを置き換える時はマテリアル・プレハブ参照を切らさないよう GUID の引き継ぎを確認します。

## C# の契約記述

- 公開境界では実装前に宣言・公開定数・ガード節を下書きし、サマリコメントには型や引数から読める内容を繰り返さず、コードだけでは読めない前提・副作用・失敗時の保証だけを補います。
