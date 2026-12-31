namespace AntigravityConfigMigrator.Core.Models;

/// <summary>
/// Antigravity 設定項目のカテゴリ種別。
/// </summary>
public enum ConfigItemCategory
{
    GlobalRule,
    Skill,
    Workflow,
    McpConfig,
    HookConfig,
    Plugin,
    JsonConfig
}

/// <summary>
/// 移行対象項目の機密度・環境依存度レベル。
/// </summary>
public enum SensitivityLevel
{
    /// <summary>通常項目（他PCへ安全にコピー可能）。</summary>
    Normal,

    /// <summary>ローカルパスや環境依存設定を含む可能性あり。</summary>
    CautionPathOrEnv,

    /// <summary>APIキーやトークン等の機密情報を含む可能性あり。</summary>
    CautionSecrets
}

/// <summary>
/// インポート時に移行先へ同名ファイル／フォルダが存在した場合の衝突解決方針。
/// </summary>
public enum ConflictPolicy
{
    /// <summary>既存ファイル／フォルダをバックアップフォルダへ退避してから上書きする。</summary>
    BackupAndOverwrite,

    /// <summary>バックアップを取らずに上書きする。</summary>
    Overwrite,

    /// <summary>既存の項目は上書きせずスキップする。</summary>
    Skip
}

/// <summary>
/// スキャンまたはパッケージ解析で検出された移行対象項目。
/// </summary>
public sealed class MigrationItem
{
    /// <summary>項目を一意に識別するID（~/.gemini からの正規化相対パス）。</summary>
    public required string Id { get; init; }

    /// <summary>GUIに表示する項目名。</summary>
    public required string DisplayName { get; init; }

    /// <summary>カテゴリ種別。</summary>
    public required ConfigItemCategory Category { get; init; }

    /// <summary>ディレクトリ単位の項目かどうか。</summary>
    public required bool IsDirectory { get; init; }

    /// <summary>~/.gemini ルートからの相対パス（常に '/' 区切り）。</summary>
    public required string RelativePath { get; init; }

    /// <summary>参照元の絶対パス（スキャン元またはパッケージ内パス）。</summary>
    public string SourceFullPath { get; init; } = string.Empty;

    /// <summary>含まれるファイル数。</summary>
    public int FileCount { get; init; }

    /// <summary>合計サイズ（バイト）。</summary>
    public long TotalSizeBytes { get; init; }

    /// <summary>最終更新日時（UTC）。</summary>
    public DateTimeOffset LastModifiedUtc { get; init; }

    /// <summary>説明文（SKILL.md の description 等）。</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>機密度・環境依存度レベル。</summary>
    public SensitivityLevel Sensitivity { get; init; } = SensitivityLevel.Normal;

    /// <summary>ユーザーへ表示する注意メッセージ。</summary>
    public string WarningMessage { get; init; } = string.Empty;

    /// <summary>初期状態でチェックONにするかどうか。</summary>
    public bool DefaultSelected { get; init; }
}

/// <summary>
/// インポート時の競合チェック結果。
/// </summary>
public sealed class ConflictInfo
{
    public required string ItemId { get; init; }
    public required string DisplayName { get; init; }
    public required string RelativePath { get; init; }
    public required string TargetFullPath { get; init; }
    public required bool ExistsAtTarget { get; init; }
}

/// <summary>
/// エクスポート／インポートの進捗通知データ。
/// </summary>
public sealed record OperationProgress(
    int Current,
    int Total,
    string CurrentItemName,
    string Message);

/// <summary>
/// エクスポート／インポートの実行結果。
/// </summary>
public sealed class OperationResult
{
    public bool Succeeded { get; init; }
    public bool WasCanceled { get; init; }
    public List<string> CopiedItems { get; } = new();
    public List<string> SkippedItems { get; } = new();
    public List<string> FailedItems { get; } = new();
    public string? OutputPath { get; init; }
    public string? BackupDirectoryPath { get; init; }
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// パッケージ読み込み（インスペクション）結果。
/// </summary>
public sealed class PackageInspectionResult
{
    public required string PackagePath { get; init; }
    public required bool IsZipArchive { get; init; }
    public required bool HasManifest { get; init; }
    public MigrationManifest? Manifest { get; init; }
    public required IReadOnlyList<MigrationItem> Items { get; init; }
}

/// <summary>
/// カテゴリの日本語表示名や並び順を提供するヘルパー。
/// </summary>
public static class ConfigCategoryMetadata
{
    public static string GetDisplayName(ConfigItemCategory category) => category switch
    {
        ConfigItemCategory.GlobalRule => "グローバルルール",
        ConfigItemCategory.Skill => "スキル (Skills)",
        ConfigItemCategory.Workflow => "ワークフロー (Workflows)",
        ConfigItemCategory.McpConfig => "MCP サーバー設定",
        ConfigItemCategory.HookConfig => "フック設定 (Hooks)",
        ConfigItemCategory.Plugin => "プラグイン (Plugins)",
        ConfigItemCategory.JsonConfig => "JSON 設定ファイル",
        _ => category.ToString()
    };

    public static int GetSortOrder(ConfigItemCategory category) => category switch
    {
        ConfigItemCategory.GlobalRule => 1,
        ConfigItemCategory.Skill => 2,
        ConfigItemCategory.Workflow => 3,
        ConfigItemCategory.McpConfig => 4,
        ConfigItemCategory.HookConfig => 5,
        ConfigItemCategory.Plugin => 6,
        ConfigItemCategory.JsonConfig => 7,
        _ => 99
    };
}
