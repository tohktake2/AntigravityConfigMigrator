# Antigravity 設定移行ツール (`AntigravityConfigMigrator`)

Windows 間で Antigravity のグローバルルール・スキル・各種カスタマイズ設定を **GUI 上で項目選択しながら安全にエクスポート／インポート** できるツールです。

## 主な機能

- **カテゴリ別チェックボックスツリーによる選択コピー**
  - **グローバルルール** (`GEMINI.md`, `AGENTS.md`, `config/GEMINI.md`, `config/AGENTS.md`, `config/rules/*`) ※初期選択 ON
  - **スキル** (`config/skills/<name>/`) — `SKILL.md` から名称・説明文を自動抽出しプレビュー表示 ※初期選択 ON
  - **ワークフロー** (`config/workflows/*`, `antigravity/global_workflows/*`) ※初期選択 ON
  - **MCP サーバー設定** (`config/mcp_config.json`, `antigravity/mcp_config.json`) ※機密注意ラベル付き・初期選択 OFF
  - **フック設定** (`config/hooks.json`) ※環境依存注意ラベル付き・初期選択 OFF
  - **プラグイン** (`config/plugins/<name>/`) ※環境依存注意ラベル付き・初期選択 OFF
  - **JSON 設定ファイル** (`config/skills.json`, `plugins.json`, `rules.json`, `config.json`) ※注意ラベル付き・初期選択 OFF
- **プライベート領域の自動除外**
  - 会話履歴・アーティファクト (`antigravity/brain/` 等)・キャッシュ類は対象外とし、設定ファイルのみを安全に扱います。
- **ZIP / フォルダ両対応のエクスポート＆インポート**
  - 出力パッケージには `manifest.json` を同梱し、移行先PCでも項目一覧・作成元PC・作成日時を確認しながら選択復元できます。
  - 移行先に同名ファイル／フォルダがある場合は **「既存あり」バッジ** で表示し、衝突時の動作（**既存をバックアップして上書き** / **既存をスキップ** / **そのまま上書き**）を選択できます。
  - バックアップ選択時は `<target .gemini>/_migration_backups/backup_yyyyMMdd_HHmmss/` へ自動退避してから上書きします。
- **単一 EXE 配布対応**
  - `.NET` ランタイム同梱の自己完結型単一 EXE (`publish/AntigravityConfigMigrator.exe`) として発行できるため、移行先PCへそのまま持ち運んで実行できます。

## 使い方

### 1. 移行元 PC でエクスポート
1. `AntigravityConfigMigrator.exe` を起動します（自動的に `%USERPROFILE%\.gemini` がスキャンされます）。
2. **「エクスポート（他PCへ持ち出し）」** タブでコピーしたい項目にチェックを入れます。
   - 「推奨（ルール・スキル）」「すべて選択」「すべて解除」「絞り込み」ボタンも利用できます。
3. 出力形式（ZIP またはフォルダ）と出力先を指定し、**「エクスポート実行」** をクリックします。

### 2. 移行先 PC でインポート
1. 移行先 PC で `AntigravityConfigMigrator.exe` を起動し、**「インポート（他PCから復元）」** タブを開きます。
2. **「ZIPを選択...」** または **「フォルダを選択...」** から移行パッケージを読み込みます。
3. 復元したい項目をチェックし、衝突時の動作を選んで **「インポート実行」** をクリックします。

## 開発・ビルド・発行手順

```powershell
# ビルド
dotnet build AntigravityConfigMigrator.slnx

# 単体テスト実行
dotnet test tests/AntigravityConfigMigrator.Tests/AntigravityConfigMigrator.Tests.csproj

# 単独 EXE 発行 (publish/AntigravityConfigMigrator.exe)
.\publish.ps1
```

## 検証の境界

- **単体テストで自動検証済み**: スキャン・分類・プライベート領域除外、`SKILL.md`/`plugin.json` メタデータ抽出、パストラバーサル／Zip Slip 防止、ZIP／フォルダのエクスポート＆選択インポート往復、競合ポリシー3種（バックアップ上書き・スキップ・上書き）、設定ファイルの旧バージョン／破損時フォールバック、非同期ファイルログ出力。
- **実機 GUI で確認が必要な項目**: 実際のウィンドウ描画・DPI スケーリング、ファイル／フォルダ選択ダイアログの操作感、実際の `~/.gemini` 環境でのエクスポート＆インポート動作。
