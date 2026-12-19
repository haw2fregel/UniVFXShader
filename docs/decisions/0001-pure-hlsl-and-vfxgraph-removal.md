# 0001　純 HLSL への移行

accepted

> 全 8 シェーダーを純 HLSL 化し Shader Graph 依存と VFXGraph 対応を撤去する

## 背景

v1.1.1 時点では、uGUI Canvas 用 2 種（`UniVFXCanvas.shader`・`UniVFXBRPCanvas.shader`）が手書きの `.shader` である一方、残りの 6 種（URP 3 種・Built-in RP 3 種）と `UniVFXGraph` は `.shadergraph` で構成されており、`package.json` が `com.unity.shadergraph` に依存している。

VRChat（Built-in RP / Single-Pass Instanced Stereo）への対応、GPU Instancing および Particle System の Mesh Procedural Instancing の制御、汎用シェーダーの不要なキーワードバリアントや無条件サンプリングの削減、そして専用ベイク版との描画一致を進めるうえで、Shader Graph が生成するコード構造とパッケージ依存が制約になっていた。また VFXGraph 用サブグラフ群（`HLSL/VFXGraph/`）は本体シェーダーや専用シェーダー変換との共通維持コストが高く、利用形態も異なる。

## 決定

- URP 4 種（Transparent / Opaque / Cutout / Canvas）と Built-in RP 4 種（BRPTransparent / BRPOpaque / BRPCutout / BRPCanvas）の全 8 シェーダーを純 HLSL（`.shader` ＋ `Runtime/Shader/HLSL/*.hlsl`）で構成する。
- `UniVFXGraph.shadergraph` と `Runtime/Shader/HLSL/VFXGraph/` を撤去し、`Assets/UniVFX/package.json` から `com.unity.shadergraph` 依存を外す（VFXGraph 利用者は v1 系のタグ固定で継続利用する）。
- 単一パッケージを Built-in RP 環境（URP パッケージ未導入の VRChat プロジェクト等）へ導入した際に URP 用シェーダーが `#include` 解決失敗でエラーにならないよう、URP 用シェーダー（汎用・専用ベイク出力の双方）には ShaderLab の `PackageRequirements` で `com.unity.render-pipelines.universal` を指定する。`package.json` と `.asmdef` には URP 依存を追加しない。
- 旧 `.shadergraph` 6 種を `.shader` へ置き換える際は、対応する `.meta` の GUID を新 `.shader.meta` へ引き継ぐ。ただし Shader Graph 由来の既存 `.mat` は同一 GUID 内のサブアセット `fileID`（`m_Shader` および Graph 内サブマテリアルを指す `m_Parent`）を保持して変更分のみをシリアライズしており、サブマテリアルを持たない単一 `.shader`（`fileID: 4800000`）とは構造が異なる。そのため、旧 `.shadergraph` 削除前に 6 種のサブマテリアル既定値を抽出した v1.1.1 既定値スナップショット表を Editor 移行ツール内に保持し、一括移行ツールでは `m_Parent` の参照先に応じて ①旧 `.shadergraph` サブマテリアルを指す通常 `.mat` はスナップショット表で非上書き既定値を補完して新 `.shader`（`fileID: 4800000`）かつ `m_Parent: {fileID: 0}` の独立マテリアルへ変換し、②別の実 `.mat` アセット（`fileID: 2100000`）を指す Material Variant は親から順に移行して `m_Parent` 参照と子の上書き境界を維持する。

## 採用しなかった案

- **Shader Graph を維持したまま VRChat 対応と機能拡張を行う案**：Built-in RP プロジェクトへ不要な Shader Graph パッケージ導入を強いるうえ、SPS-I・Procedural Instancing・Pass 構成・バリアント削減を細かく制御できず、専用ベイクシェーダー（手書き ShaderLab 出力）との実装二重管理が解消しないため採用しない。
- **VFXGraph 対応を v2.0.0 でも並行維持する案**：Material ベースの制作・専用シェーダーベイクという製品の中心体験と構造が異なり、全機能拡張のたびに二重実装が発生するため採用しない。
- <strong>旧 </strong>**`.shadergraph`**<strong> を削除して新規 GUID で </strong>**`.shader`**<strong> を作成する案</strong>：パッケージ更新時点で既存マテリアルがすべてエラーシェーダーへ落ち、`material.shader` から元のシェーダー種別を判定できなくなるため採用しない。

## 帰結

- [DESIGN.md](../../DESIGN.md) の「シェーダー構成とパイプライン」「対応環境とパッケージ境界」へ反映した。
- [docs/features.md](../features.md) の「純 HLSL ベースの 8 シェーダー構成」および「作らないと決めたもの」へ反映した。
- [ROADMAP.md](../../ROADMAP.md) の Phase 1 作業項目へ反映した。
