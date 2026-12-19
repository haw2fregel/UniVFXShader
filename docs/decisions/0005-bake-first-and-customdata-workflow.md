# 0005　ベイクと動的制御

accepted

> 本番利用は専用シェーダーへのベイクを標準前提とし Animation 等からの動的制御は CustomData コンポーネント経由を基本とする

## 背景

従来の多機能（Uber）シェーダーでは、汎用シェーダーのまま本番ビルドへ載せる利用を想定すると、未使用機能を含めた汎用シェーダー側の実行負荷を理由に新しい表現機能（チャンネル別変位や複数サンプルを要する表現など）の採用を見送らざるを得なかった。

また、Particle System 以外のオブジェクト（`MeshRenderer` や `TrailRenderer` など）でエフェクトを制作する際、Animator / `AnimationClip` / Timeline から `material._Xxx` の個別シェーダープロパティを直接アニメーションさせると、以下の課題が生じる。

- 動かしたい機能プロパティごとに専用シェーダーベイク時の定数固定から除外する必要があり、ベイク最適化とアニメーション再利用の両立が煩雑になる。
- Unity の Animation による `material.*` 駆動は内部で `MaterialPropertyBlock`（MPB）を使用するため、`MeshRenderer` が URP の SRP Batcher から外れる。
- v1.1.1 のランタイムには uGUI Canvas 用の `UniVFXSetupCanvasUV` しか収録されておらず、`MeshRenderer` 等に対して Animation から CustomData を渡す標準コンポーネントがパッケージ内に無かった（なお `additionalVertexStreams` は `MeshRenderer` 専用の API であり、`TrailRenderer` や `LineRenderer` には頂点ストリームを外から追加する口が無い）。

## 決定

- **ベイク前提の設計（Bake-First）**：汎用シェーダーは制作・調整用と位置づけ、本番での継続利用は専用シェーダーへベイクする運用を標準前提とする。機能の採否は汎用シェーダーの負荷ではなく **専用シェーダーへベイクした後の実行負荷** を基準に判断し、汎用シェーダーの負荷を理由に機能を削らない。
- **汎用シェーダー側の制約と未ベイク検出**：汎用シェーダーに求める技術制約は、エディタでの制作中に動作すること、コンパイル時間、および 1 シェーダーあたりのテクスチャ・サンプラー数などの API 上限に収まることとする。ベイクが通常の仕上げ工程となるため、ベイクしていないマテリアルに気づける表示・検出と一括ベイク管理ツールを重視する。
- **環境別の動的制御経路と Animation 駆動向け CustomData コンポーネントの追加**：一般の Unity 開発環境で Animation 等から値を動かす場合は、マテリアルプロパティの直接アニメーションではなくコンポーネントのフィールドをアニメーションさせて CustomData としてシェーダーへ渡す運用を基本とし、Particle System・uGUI Canvas（`UniVFXSetupCanvasUV`）に加えて `MeshRenderer` 用 CustomData コンポーネントを v2.0.0 で `Assets/UniVFX/Runtime/Script/` に追加する。一方、独自ランタイムスクリプトの使用が制限される VRChat 環境では実行可能な経路を分け、PC アバターでは Particle Custom Vertex Streams またはベイク保護指定したプロパティの Animator 駆動、ワールドでは Particle / Animator / Udon（`MaterialPropertyBlock` 等）を案内する。
- **Renderer 種別ごとの受け渡し経路の整理**：頂点ストリームを追加できない `TrailRenderer` 等（元々 SRP Batcher 対象外の Dynamic Geometry）に向けて、シェーダー側に CustomData 受信用のマテリアルプロパティ（MPB 投げ込み口）を設けて同じ `Custom1` / `Custom2` 相当として扱う方式は、Phase 1 の頂点入力・CustomData 共通設計で採否と仕様を確定する。

## 採用しなかった案

- **汎用シェーダーのまま本番利用するケースを基準にして表現機能の上限を決める案**：使っていない機能や定数化できる分岐のコストを理由に表現の幅を狭めることになり、専用シェーダーベイクという UniVFX 最大の強みを生かせないため採用しない。
- <strong>非 Particle オブジェクトのアニメーション制御を </strong>**`material.*`**<strong> の個別プロパティ直接駆動だけで賄う案</strong>：ベイク時の定数除外指定が毎回必要になるうえ、`MeshRenderer` で SRP Batcher が切れる要因になるため推奨方式とはしない（既存互換および特殊用途向けのベイク除外保護のみ別途用意する）。

## 帰結

- [DESIGN.md](../../DESIGN.md) の「設計原則」「シェーダー構成と処理パイプライン」「専用シェーダー変換（ベイク）設計」「モジュール構成と責務境界」へ反映した。
- [docs/features.md](../features.md) の「シェーダー基盤・CustomData 供給・描画環境」「専用シェーダー変換・一括管理・公開 API」へ反映した。
- [ROADMAP.md](../../ROADMAP.md) の Phase 1・Phase 2 作業項目へ反映した。
