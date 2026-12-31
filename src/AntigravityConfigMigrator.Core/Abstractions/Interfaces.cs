using AntigravityConfigMigrator.Core.Models;

namespace AntigravityConfigMigrator.Core.Abstractions;

/// <summary>
/// ログ出力先インターフェース。
/// </summary>
public interface ILogSink
{
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? exception = null);
}

/// <summary>
/// ~/.gemini 配下の Antigravity グローバル設定をスキャンするサービス。
/// </summary>
public interface IGeminiConfigScanner
{
    Task<IReadOnlyList<MigrationItem>> ScanAsync(
        string geminiRootPath,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// 設定のエクスポート・パッケージ解析・競合検出・インポートを担うサービス。
/// </summary>
public interface IMigrationPackageService
{
    Task<OperationResult> ExportToZipAsync(
        string geminiRootPath,
        IReadOnlyList<MigrationItem> selectedItems,
        string outputZipPath,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<OperationResult> ExportToFolderAsync(
        string geminiRootPath,
        IReadOnlyList<MigrationItem> selectedItems,
        string outputFolderPath,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<PackageInspectionResult> InspectPackageAsync(
        string packagePath,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ConflictInfo>> DetectConflictsAsync(
        string targetGeminiRootPath,
        IReadOnlyList<MigrationItem> selectedItems,
        CancellationToken cancellationToken = default);

    Task<OperationResult> ImportFromPackageAsync(
        string packagePath,
        string targetGeminiRootPath,
        IReadOnlyList<MigrationItem> selectedItems,
        ConflictPolicy conflictPolicy,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// アプリケーション設定の永続化ストア。
/// </summary>
public interface IAppSettingsStore
{
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);
}
