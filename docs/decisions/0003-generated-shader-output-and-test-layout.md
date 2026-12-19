# 0003　出力先とテストの分離

accepted

> 専用シェーダーの既定出力先を Assets/UniVFXGenerated とし開発テストをパッケージ外へ分離する

## 背景

UPM（Git URL `?path=/Assets/UniVFX`）や VCC（VPM）で導入した場合、`Packages/` 配下は読み取り専用となるため、専用ベイクシェーダーの出力先は利用者プロジェクトの `Assets/` 配下に置く必要がある。出力先の候補として、`Assets/UniVFX/Generated`（パッケージ名フォルダ配下）、Material と同じフォルダ、および `Assets/UniVFXGenerated`（パッケージ本体フォルダの隣）を比較した。また、このリポジトリは `Assets/UniVFX/` 自体を UPM サブフォルダ配布ルートとして公開しているため、開発用テストコードの配置場所も配布物への混入有無に影響する。

## 決定

- 専用シェーダーの既定出力先は、v1.1.1 で導入したパッケージ外の共通フォルダ `Assets/UniVFXGenerated`（カテゴリ別サブフォルダ配下）を継続採用し、利用者が `Assets/` 配下の任意の出力先フォルダへ変更できる仕組みを維持する。
- 再ベイク時は出力先 `.shader` の既存 `.meta`（GUID）を維持して上書き更新する。上書き防止判定では親子ツリー合算ベイクの対象である同一 Variant ツリー内の子孫参照と無関係な別マテリアルの参照を区別し、無関係なマテリアルから参照されている場合や手書きシェーダーが存在する場合は上書きを回避する一方、親子 Variant ツリーは一単位として子の上書きを維持したまま再ベイク・汎用復帰できるようにする。なお、v1.1.0 以前の `.unitypackage` 導入環境では旧 `Assets/UniVFX/` 配下に専用シェーダーが出力されているため、Releases / BOOTH 等の更新手順ではフォルダ全体の削除を避け、旧ベイク出力を `.meta`（GUID）ごと先に保護・退避してから旧配布ファイルを整理・移行する順序を定める。
- リポジトリ内の Unity Editor 自動テストはパッケージ配布ルート外の `Assets/Tests/` に配置し、UPM / VCC / `.unitypackage` / Asset Store のいずれの配布物にも開発用テストや移行テスト用 v1 フィクスチャが混入しない構成とする。

## 採用しなかった案

- <strong>既定出力先を </strong>**`Assets/UniVFX/Generated`**<strong> にする案</strong>`.unitypackage` や Asset Store で `Assets/UniVFX/` に本体を導入した利用者が、アップデートや VPM 乗り換え時に `Assets/UniVFX/` フォルダごと削除して入れ直すと、ベイク済み専用シェーダーと `.meta`（GUID）まで消失してマテリアル参照が壊れる。また開発リポジトリでも UPM 配布対象フォルダ（`Assets/UniVFX/`）の内部に生成物が混ざるため採用しない。
- **既定出力先を Material と同じフォルダにする案**：エフェクト用マテリアルフォルダに生成 `.shader` が多数散在してアセット管理が煩雑になりやすく、一括再ベイクや不要シェーダー整理の見通しも悪くなるため既定値としては採用しない（任意の出力先指定で対応する）。
- <strong>開発用テストを </strong>**`Assets/UniVFX/Tests/`**<strong> に置く案</strong>：`?path=/Assets/UniVFX` の Git URL UPM 導入時に利用者環境へテストフォルダと旧版フィクスチャが配布され、配布パッケージの肥大化や除外漏れの要因になるため採用しない。

## 帰結

- [DESIGN.md](../../DESIGN.md) の「専用シェーダー変換（ベイク）設計」および「モジュール構成とパッケージ境界」へ反映した。
- [docs/development.md](../development.md) と [.agents/rules/tests.md](../../.agents/rules/tests.md) のテスト配置パスへ反映した。
