# モジュールと責務

関連する設計判断　[ADR 0003](./uv2-adr0003.md)

## 6\. モジュール構成と責務境界

| パス | 役割と境界 |
| --- | --- |
| Assets/UniVFX/Runtime/Shader/ | 純 HLSL 8 シェーダー（.shader）と、汎用・専用ベイク双方の唯一の計算正本となる機能別モジュール（HLSL/\*.hlsl）。パッケージ外アセットへ依存しない |
| Assets/UniVFX/Runtime/Script/ | ランタイム補助コンポーネント（UniVFX.asmdef：uGUI 用の UniVFXSetupCanvasUV、および Particle CustomData 同期・MPB 外部プロパティ入力・Mesh CustomData 注入・ParticleSystem 同期再生の単体メッシュ駆動 SingleParticle）。Mono / IL2CPP / CoreCLR で動作する最小限の標準 Unity API のみを使用する |
| Assets/UniVFX/Editor/Script/ | 機能別プロパティ・入力宣言スキーマ、Material Inspector GUI（IMGUI / ShaderGUI・Unity 公開 API ベース・Particle 本体／Trails の Vertex Streams 自動同期）、\#define 束縛＋正本 HLSL インライン展開による専用シェーダー生成器、VRChat アバター向け等のメッシュ（Pivot・静的 CustomData・拡張 Mesh.bounds 焼き込み・分割済みベースメッシュ生成）／AnimationClip ベイク補助、未ベイク検出・一括移行・再ベイク管理、ピクセル一致検査、Texture Picker・簡易素材生成、および C\# Editor Public API（UniVFXEditor.asmdef） |
| Assets/UniVFX/Samples\~/ | URP / Built-in RP 向けサンプルとスターターアセット |
| Assets/UniVFXGenerated/ | 利用者環境および開発環境での専用ベイクシェーダー既定出力先（リポジトリの配布パッケージ外） |
| Assets/Tests/ | 開発リポジトリ専用の Editor / Runtime 自動テスト・ピクセル一致検証と移行検証用フィクスチャ（配布パッケージ外） |
