using System.Text.Json.Serialization;

namespace AntigravityConfigMigrator.Core.Models;

/// <summary>
/// GUIアプリケーションのユーザー設定（JSON永続化対象）。
/// 旧バージョン設定ファイルの読み込み時も安全にフォールバックする。
/// </summary>
public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>前回のエクスポート先パス。</summary>
    public string LastExportPath { get; set; } = string.Empty;

    /// <summary>前回のインポート元パッケージパス。</summary>
    public string LastImportPath { get; set; } = string.Empty;

    /// <summary>エクスポート形式の既定値（true: ZIP, false: フォルダ）。</summary>
    public bool DefaultExportAsZip { get; set; } = true;

    /// <summary>インポート時の既定の衝突解決方針。</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ConflictPolicy DefaultConflictPolicy { get; set; } = ConflictPolicy.BackupAndOverwrite;

    /// <summary>任意の .gemini ルートパス上書き（空文字または null の場合は既定の ~/.gemini）。</summary>
    public string? CustomGeminiRootPath { get; set; }
}
