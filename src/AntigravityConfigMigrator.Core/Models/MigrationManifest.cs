using System.Text.Json.Serialization;

namespace AntigravityConfigMigrator.Core.Models;

/// <summary>
/// 移行パッケージ（ZIP またはフォルダ）に含まれる manifest.json のスキーマ。
/// 将来のバージョン変更でも安全に読み込めるよう SchemaVersion を保持する。
/// </summary>
public sealed class MigrationManifest
{
    public const int CurrentSchemaVersion = 1;
    public const string ManifestFileName = "manifest.json";
    public const string PayloadDirectoryName = "payload";

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public string SourceMachineName { get; set; } = string.Empty;

    public string ToolVersion { get; set; } = "1.0.0";

    public List<ManifestItemEntry> Items { get; set; } = new();
}

/// <summary>
/// manifest.json 内の個別項目エントリ。
/// </summary>
public sealed class ManifestItemEntry
{
    public string Id { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ConfigItemCategory Category { get; set; } = ConfigItemCategory.JsonConfig;

    public bool IsDirectory { get; set; }

    public string RelativePath { get; set; } = string.Empty;

    public int FileCount { get; set; }

    public long TotalSizeBytes { get; set; }

    public DateTimeOffset LastModifiedUtc { get; set; }

    public string Description { get; set; } = string.Empty;

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public SensitivityLevel Sensitivity { get; set; } = SensitivityLevel.Normal;

    public string WarningMessage { get; set; } = string.Empty;
}
