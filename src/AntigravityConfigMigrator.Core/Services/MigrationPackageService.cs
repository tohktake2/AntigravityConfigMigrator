using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AntigravityConfigMigrator.Core.Abstractions;
using AntigravityConfigMigrator.Core.Models;

namespace AntigravityConfigMigrator.Core.Services;

/// <summary>
/// Antigravity 設定パッケージ（ZIP またはフォルダ）のエクスポート・インスペクション・競合検出・インポートを行うサービス。
/// </summary>
public sealed class MigrationPackageService : IMigrationPackageService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly IGeminiConfigScanner _scanner;
    private readonly ILogSink? _log;

    public MigrationPackageService(IGeminiConfigScanner scanner, ILogSink? log = null)
    {
        _scanner = scanner;
        _log = log;
    }

    public Task<OperationResult> ExportToZipAsync(
        string geminiRootPath,
        IReadOnlyList<MigrationItem> selectedItems,
        string outputZipPath,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(
            () => ExportToZipInternal(geminiRootPath, selectedItems, outputZipPath, progress, cancellationToken),
            cancellationToken);
    }

    public Task<OperationResult> ExportToFolderAsync(
        string geminiRootPath,
        IReadOnlyList<MigrationItem> selectedItems,
        string outputFolderPath,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(
            () => ExportToFolderInternal(geminiRootPath, selectedItems, outputFolderPath, progress, cancellationToken),
            cancellationToken);
    }

    public Task<PackageInspectionResult> InspectPackageAsync(
        string packagePath,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(
            () => InspectPackageInternal(packagePath, cancellationToken),
            cancellationToken);
    }

    public Task<IReadOnlyList<ConflictInfo>> DetectConflictsAsync(
        string targetGeminiRootPath,
        IReadOnlyList<MigrationItem> selectedItems,
        CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<ConflictInfo>>(() =>
        {
            var list = new List<ConflictInfo>();
            foreach (var item in selectedItems)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var targetPath = GeminiPathResolver.ResolveSafeChildPath(targetGeminiRootPath, item.RelativePath);
                var exists = item.IsDirectory ? Directory.Exists(targetPath) : File.Exists(targetPath);
                list.Add(new ConflictInfo
                {
                    ItemId = item.Id,
                    DisplayName = item.DisplayName,
                    RelativePath = item.RelativePath,
                    TargetFullPath = targetPath,
                    ExistsAtTarget = exists
                });
            }

            return list;
        }, cancellationToken);
    }

    public Task<OperationResult> ImportFromPackageAsync(
        string packagePath,
        string targetGeminiRootPath,
        IReadOnlyList<MigrationItem> selectedItems,
        ConflictPolicy conflictPolicy,
        IProgress<OperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(
            () => ImportFromPackageInternal(
                packagePath, targetGeminiRootPath, selectedItems, conflictPolicy, progress, cancellationToken),
            cancellationToken);
    }

    private OperationResult ExportToZipInternal(
        string geminiRootPath,
        IReadOnlyList<MigrationItem> selectedItems,
        string outputZipPath,
        IProgress<OperationProgress>? progress,
        CancellationToken ct)
    {
        if (selectedItems.Count == 0)
        {
            return new OperationResult
            {
                Succeeded = false,
                ErrorMessage = "エクスポート対象が1件も選択されていません。"
            };
        }

        var parentDir = Path.GetDirectoryName(Path.GetFullPath(outputZipPath));
        if (!string.IsNullOrEmpty(parentDir))
        {
            Directory.CreateDirectory(parentDir);
        }

        var tempZipPath = outputZipPath + ".tmp";
        var result = new OperationResult { Succeeded = true, OutputPath = outputZipPath };
        var manifest = CreateManifest(selectedItems);

        try
        {
            if (File.Exists(tempZipPath))
            {
                File.Delete(tempZipPath);
            }

            using (var archive = ZipFile.Open(tempZipPath, ZipArchiveMode.Create))
            {
                for (int i = 0; i < selectedItems.Count; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    var item = selectedItems[i];
                    progress?.Report(new OperationProgress(
                        i + 1, selectedItems.Count, item.DisplayName,
                        $"ZIPへ追加中: {item.DisplayName}"));

                    var sourcePath = GeminiPathResolver.ResolveSafeChildPath(geminiRootPath, item.RelativePath);
                    var normalizedRel = GeminiPathResolver.NormalizeRelativePath(item.RelativePath);

                    if (item.IsDirectory)
                    {
                        if (!Directory.Exists(sourcePath))
                        {
                            result.SkippedItems.Add(item.RelativePath);
                            _log?.Warn($"対象ディレクトリが見つからないためスキップ: {sourcePath}");
                            continue;
                        }

                        var files = Directory.GetFiles(sourcePath, "*", SearchOption.AllDirectories);
                        foreach (var file in files)
                        {
                            ct.ThrowIfCancellationRequested();
                            var subRel = Path.GetRelativePath(sourcePath, file).Replace('\\', '/');
                            var entryPath = $"{MigrationManifest.PayloadDirectoryName}/{normalizedRel}/{subRel}";
                            archive.CreateEntryFromFile(file, entryPath, CompressionLevel.Optimal);
                        }

                        result.CopiedItems.Add(item.RelativePath);
                        _log?.Info($"ZIP追加完了 (フォルダ): {item.RelativePath} ({files.Length} ファイル)");
                    }
                    else
                    {
                        if (!File.Exists(sourcePath))
                        {
                            result.SkippedItems.Add(item.RelativePath);
                            _log?.Warn($"対象ファイルが見つからないためスキップ: {sourcePath}");
                            continue;
                        }

                        var entryPath = $"{MigrationManifest.PayloadDirectoryName}/{normalizedRel}";
                        archive.CreateEntryFromFile(sourcePath, entryPath, CompressionLevel.Optimal);
                        result.CopiedItems.Add(item.RelativePath);
                        _log?.Info($"ZIP追加完了 (ファイル): {item.RelativePath}");
                    }
                }

                // manifest.json を書き込む
                var manifestEntry = archive.CreateEntry(MigrationManifest.ManifestFileName, CompressionLevel.Optimal);
                using var stream = manifestEntry.Open();
                using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                writer.Write(JsonSerializer.Serialize(manifest, JsonOptions));
            }

            File.Move(tempZipPath, outputZipPath, overwrite: true);
            _log?.Info($"ZIPエクスポート完了: {outputZipPath} (成功: {result.CopiedItems.Count}, スキップ: {result.SkippedItems.Count})");
            return result;
        }
        catch (OperationCanceledException)
        {
            TryDeleteFileQuietly(tempZipPath);
            _log?.Warn("ZIPエクスポートがユーザーによりキャンセルされました。");
            return new OperationResult { Succeeded = false, WasCanceled = true, ErrorMessage = "操作がキャンセルされました。" };
        }
        catch (Exception ex)
        {
            TryDeleteFileQuietly(tempZipPath);
            _log?.Error($"ZIPエクスポート中にエラーが発生しました: {outputZipPath}", ex);
            return new OperationResult { Succeeded = false, ErrorMessage = ex.Message };
        }
    }

    private OperationResult ExportToFolderInternal(
        string geminiRootPath,
        IReadOnlyList<MigrationItem> selectedItems,
        string outputFolderPath,
        IProgress<OperationProgress>? progress,
        CancellationToken ct)
    {
        if (selectedItems.Count == 0)
        {
            return new OperationResult
            {
                Succeeded = false,
                ErrorMessage = "エクスポート対象が1件も選択されていません。"
            };
        }

        var result = new OperationResult { Succeeded = true, OutputPath = outputFolderPath };
        var manifest = CreateManifest(selectedItems);

        try
        {
            Directory.CreateDirectory(outputFolderPath);
            var payloadRoot = Path.Combine(outputFolderPath, MigrationManifest.PayloadDirectoryName);
            Directory.CreateDirectory(payloadRoot);

            for (int i = 0; i < selectedItems.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var item = selectedItems[i];
                progress?.Report(new OperationProgress(
                    i + 1, selectedItems.Count, item.DisplayName,
                    $"フォルダへコピー中: {item.DisplayName}"));

                var sourcePath = GeminiPathResolver.ResolveSafeChildPath(geminiRootPath, item.RelativePath);
                var destPath = GeminiPathResolver.ResolveSafeChildPath(payloadRoot, item.RelativePath);

                if (item.IsDirectory)
                {
                    if (!Directory.Exists(sourcePath))
                    {
                        result.SkippedItems.Add(item.RelativePath);
                        _log?.Warn($"対象ディレクトリが見つからないためスキップ: {sourcePath}");
                        continue;
                    }

                    if (Directory.Exists(destPath))
                    {
                        Directory.Delete(destPath, recursive: true);
                    }

                    CopyDirectoryRecursive(sourcePath, destPath, ct);
                    result.CopiedItems.Add(item.RelativePath);
                    _log?.Info($"フォルダ出力完了 (フォルダ): {item.RelativePath}");
                }
                else
                {
                    if (!File.Exists(sourcePath))
                    {
                        result.SkippedItems.Add(item.RelativePath);
                        _log?.Warn($"対象ファイルが見つからないためスキップ: {sourcePath}");
                        continue;
                    }

                    var destDir = Path.GetDirectoryName(destPath);
                    if (!string.IsNullOrEmpty(destDir))
                    {
                        Directory.CreateDirectory(destDir);
                    }

                    File.Copy(sourcePath, destPath, overwrite: true);
                    result.CopiedItems.Add(item.RelativePath);
                    _log?.Info($"フォルダ出力完了 (ファイル): {item.RelativePath}");
                }
            }

            var manifestPath = Path.Combine(outputFolderPath, MigrationManifest.ManifestFileName);
            var json = JsonSerializer.Serialize(manifest, JsonOptions);
            File.WriteAllText(manifestPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            _log?.Info($"フォルダエクスポート完了: {outputFolderPath} (成功: {result.CopiedItems.Count}, スキップ: {result.SkippedItems.Count})");
            return result;
        }
        catch (OperationCanceledException)
        {
            _log?.Warn("フォルダエクスポートがユーザーによりキャンセルされました。");
            return new OperationResult { Succeeded = false, WasCanceled = true, ErrorMessage = "操作がキャンセルされました。" };
        }
        catch (Exception ex)
        {
            _log?.Error($"フォルダエクスポート中にエラーが発生しました: {outputFolderPath}", ex);
            return new OperationResult { Succeeded = false, ErrorMessage = ex.Message };
        }
    }

    private PackageInspectionResult InspectPackageInternal(string packagePath, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(packagePath))
        {
            throw new ArgumentException("パッケージパスが指定されていません。", nameof(packagePath));
        }

        if (File.Exists(packagePath) &&
            packagePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return InspectZipPackage(packagePath, ct);
        }

        if (Directory.Exists(packagePath))
        {
            return InspectFolderPackage(packagePath, ct);
        }

        throw new FileNotFoundException($"指定されたパッケージが見つかりません: {packagePath}", packagePath);
    }

    private PackageInspectionResult InspectZipPackage(string zipPath, CancellationToken ct)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        var manifestEntry = archive.GetEntry(MigrationManifest.ManifestFileName);
        if (manifestEntry != null)
        {
            using var stream = manifestEntry.Open();
            var manifest = JsonSerializer.Deserialize<MigrationManifest>(stream, JsonOptions);
            if (manifest != null)
            {
                var items = ConvertManifestToItems(manifest, zipPath);
                _log?.Info($"ZIPパッケージ読み込み完了 (manifest.json): {items.Count} 件");
                return new PackageInspectionResult
                {
                    PackagePath = zipPath,
                    IsZipArchive = true,
                    HasManifest = true,
                    Manifest = manifest,
                    Items = items
                };
            }
        }

        // manifest.json が存在しないZIPは一時展開してスキャナーでフォールバック検出
        var tempDir = CreateTempDirectory();
        try
        {
            ExtractZipSafely(archive, tempDir, ct);
            var payloadRoot = Directory.Exists(Path.Combine(tempDir, MigrationManifest.PayloadDirectoryName))
                ? Path.Combine(tempDir, MigrationManifest.PayloadDirectoryName)
                : tempDir;

            var scanned = _scanner.ScanAsync(payloadRoot, ct).GetAwaiter().GetResult();
            _log?.Info($"ZIPパッケージ読み込み完了 (フォールバックスキャン): {scanned.Count} 件");
            return new PackageInspectionResult
            {
                PackagePath = zipPath,
                IsZipArchive = true,
                HasManifest = false,
                Manifest = null,
                Items = scanned
            };
        }
        finally
        {
            TryDeleteDirectoryQuietly(tempDir);
        }
    }

    private PackageInspectionResult InspectFolderPackage(string folderPath, CancellationToken ct)
    {
        var manifestPath = Path.Combine(folderPath, MigrationManifest.ManifestFileName);
        if (File.Exists(manifestPath))
        {
            var json = File.ReadAllText(manifestPath);
            var manifest = JsonSerializer.Deserialize<MigrationManifest>(json, JsonOptions);
            if (manifest != null)
            {
                var payloadRoot = Path.Combine(folderPath, MigrationManifest.PayloadDirectoryName);
                var items = ConvertManifestToItems(manifest, payloadRoot);
                _log?.Info($"フォルダパッケージ読み込み完了 (manifest.json): {items.Count} 件");
                return new PackageInspectionResult
                {
                    PackagePath = folderPath,
                    IsZipArchive = false,
                    HasManifest = true,
                    Manifest = manifest,
                    Items = items
                };
            }
        }

        // manifest.json が無いフォルダは payload/ または直下をスキャン
        var scanRoot = Directory.Exists(Path.Combine(folderPath, MigrationManifest.PayloadDirectoryName))
            ? Path.Combine(folderPath, MigrationManifest.PayloadDirectoryName)
            : folderPath;

        var scanned = _scanner.ScanAsync(scanRoot, ct).GetAwaiter().GetResult();
        _log?.Info($"フォルダパッケージ読み込み完了 (フォールバックスキャン): {scanned.Count} 件");
        return new PackageInspectionResult
        {
            PackagePath = folderPath,
            IsZipArchive = false,
            HasManifest = false,
            Manifest = null,
            Items = scanned
        };
    }

    private OperationResult ImportFromPackageInternal(
        string packagePath,
        string targetGeminiRootPath,
        IReadOnlyList<MigrationItem> selectedItems,
        ConflictPolicy conflictPolicy,
        IProgress<OperationProgress>? progress,
        CancellationToken ct)
    {
        if (selectedItems.Count == 0)
        {
            return new OperationResult
            {
                Succeeded = false,
                ErrorMessage = "インポート対象が1件も選択されていません。"
            };
        }

        Directory.CreateDirectory(targetGeminiRootPath);

        string? tempExtractDir = null;
        string payloadRoot;

        try
        {
            if (File.Exists(packagePath) &&
                packagePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                tempExtractDir = CreateTempDirectory();
                using var archive = ZipFile.OpenRead(packagePath);
                ExtractZipSafely(archive, tempExtractDir, ct);
                payloadRoot = Directory.Exists(Path.Combine(tempExtractDir, MigrationManifest.PayloadDirectoryName))
                    ? Path.Combine(tempExtractDir, MigrationManifest.PayloadDirectoryName)
                    : tempExtractDir;
            }
            else if (Directory.Exists(packagePath))
            {
                payloadRoot = Directory.Exists(Path.Combine(packagePath, MigrationManifest.PayloadDirectoryName))
                    ? Path.Combine(packagePath, MigrationManifest.PayloadDirectoryName)
                    : packagePath;
            }
            else
            {
                return new OperationResult
                {
                    Succeeded = false,
                    ErrorMessage = $"インポート元パッケージが見つかりません: {packagePath}"
                };
            }

            string? backupRoot = null;
            var copied = new List<string>();
            var skipped = new List<string>();
            var failed = new List<string>();

            for (int i = 0; i < selectedItems.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var item = selectedItems[i];
                progress?.Report(new OperationProgress(
                    i + 1, selectedItems.Count, item.DisplayName,
                    $"インポート中: {item.DisplayName}"));

                try
                {
                    var normalizedRel = GeminiPathResolver.NormalizeRelativePath(item.RelativePath);
                    var srcPath = GeminiPathResolver.ResolveSafeChildPath(payloadRoot, normalizedRel);
                    var dstPath = GeminiPathResolver.ResolveSafeChildPath(targetGeminiRootPath, normalizedRel);

                    bool srcExists = item.IsDirectory ? Directory.Exists(srcPath) : File.Exists(srcPath);
                    if (!srcExists)
                    {
                        skipped.Add(normalizedRel);
                        _log?.Warn($"パッケージ内に実体が見つからないためスキップ: {normalizedRel}");
                        continue;
                    }

                    bool dstExists = item.IsDirectory ? Directory.Exists(dstPath) : File.Exists(dstPath);
                    if (dstExists)
                    {
                        if (conflictPolicy == ConflictPolicy.Skip)
                        {
                            skipped.Add(normalizedRel);
                            _log?.Info($"既存項目をスキップ: {normalizedRel}");
                            continue;
                        }

                        if (conflictPolicy == ConflictPolicy.BackupAndOverwrite)
                        {
                            backupRoot ??= Path.Combine(
                                targetGeminiRootPath,
                                "_migration_backups",
                                $"backup_{DateTime.Now:yyyyMMdd_HHmmss}");

                            var backupDst = GeminiPathResolver.ResolveSafeChildPath(backupRoot, normalizedRel);
                            if (item.IsDirectory)
                            {
                                CopyDirectoryRecursive(dstPath, backupDst, ct);
                            }
                            else
                            {
                                var backupParent = Path.GetDirectoryName(backupDst);
                                if (!string.IsNullOrEmpty(backupParent))
                                {
                                    Directory.CreateDirectory(backupParent);
                                }

                                File.Copy(dstPath, backupDst, overwrite: true);
                            }

                            _log?.Info($"既存項目をバックアップしました: {normalizedRel} -> {backupDst}");
                        }
                    }

                    if (item.IsDirectory)
                    {
                        if (Directory.Exists(dstPath))
                        {
                            Directory.Delete(dstPath, recursive: true);
                        }

                        CopyDirectoryRecursive(srcPath, dstPath, ct);
                    }
                    else
                    {
                        var dstParent = Path.GetDirectoryName(dstPath);
                        if (!string.IsNullOrEmpty(dstParent))
                        {
                            Directory.CreateDirectory(dstParent);
                        }

                        File.Copy(srcPath, dstPath, overwrite: true);
                    }

                    copied.Add(normalizedRel);
                    _log?.Info($"インポート完了: {normalizedRel}");
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    failed.Add(item.RelativePath);
                    _log?.Error($"インポート失敗 ({item.RelativePath}): {ex.Message}", ex);
                }
            }

            var result = new OperationResult
            {
                Succeeded = failed.Count == 0,
                OutputPath = targetGeminiRootPath,
                BackupDirectoryPath = backupRoot,
                ErrorMessage = failed.Count > 0 ? $"{failed.Count} 件の項目のインポートに失敗しました。" : null
            };
            result.CopiedItems.AddRange(copied);
            result.SkippedItems.AddRange(skipped);
            result.FailedItems.AddRange(failed);

            _log?.Info($"インポート終了: 成功={copied.Count}, スキップ={skipped.Count}, 失敗={failed.Count}");
            return result;
        }
        catch (OperationCanceledException)
        {
            _log?.Warn("インポートがユーザーによりキャンセルされました。");
            return new OperationResult { Succeeded = false, WasCanceled = true, ErrorMessage = "操作がキャンセルされました。" };
        }
        catch (Exception ex)
        {
            _log?.Error($"インポート中に予期しないエラーが発生しました: {ex.Message}", ex);
            return new OperationResult { Succeeded = false, ErrorMessage = ex.Message };
        }
        finally
        {
            if (tempExtractDir != null)
            {
                TryDeleteDirectoryQuietly(tempExtractDir);
            }
        }
    }

    private static MigrationManifest CreateManifest(IReadOnlyList<MigrationItem> items)
    {
        var manifest = new MigrationManifest
        {
            SchemaVersion = MigrationManifest.CurrentSchemaVersion,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            SourceMachineName = Environment.MachineName,
            ToolVersion = "1.0.0"
        };

        foreach (var item in items)
        {
            manifest.Items.Add(new ManifestItemEntry
            {
                Id = item.Id,
                DisplayName = item.DisplayName,
                Category = item.Category,
                IsDirectory = item.IsDirectory,
                RelativePath = GeminiPathResolver.NormalizeRelativePath(item.RelativePath),
                FileCount = item.FileCount,
                TotalSizeBytes = item.TotalSizeBytes,
                LastModifiedUtc = item.LastModifiedUtc,
                Description = item.Description,
                Sensitivity = item.Sensitivity,
                WarningMessage = item.WarningMessage
            });
        }

        return manifest;
    }

    private static IReadOnlyList<MigrationItem> ConvertManifestToItems(
        MigrationManifest manifest,
        string sourceBase)
    {
        var list = new List<MigrationItem>();
        foreach (var entry in manifest.Items)
        {
            var normalizedRel = GeminiPathResolver.NormalizeRelativePath(entry.RelativePath);
            list.Add(new MigrationItem
            {
                Id = string.IsNullOrWhiteSpace(entry.Id) ? normalizedRel : entry.Id,
                DisplayName = string.IsNullOrWhiteSpace(entry.DisplayName) ? normalizedRel : entry.DisplayName,
                Category = entry.Category,
                IsDirectory = entry.IsDirectory,
                RelativePath = normalizedRel,
                SourceFullPath = sourceBase,
                FileCount = entry.FileCount,
                TotalSizeBytes = entry.TotalSizeBytes,
                LastModifiedUtc = entry.LastModifiedUtc,
                Description = entry.Description ?? string.Empty,
                Sensitivity = entry.Sensitivity,
                WarningMessage = entry.WarningMessage ?? string.Empty,
                DefaultSelected = true
            });
        }

        return list;
    }

    private static void ExtractZipSafely(ZipArchive archive, string destinationDir, CancellationToken ct)
    {
        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();

            // ディレクトリエントリはスキップ（ファイル作成時に親ディレクトリを作る）
            if (string.IsNullOrEmpty(entry.Name) && entry.FullName.EndsWith('/'))
            {
                continue;
            }

            var safePath = GeminiPathResolver.ResolveSafeChildPath(destinationDir, entry.FullName);
            var parent = Path.GetDirectoryName(safePath);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            entry.ExtractToFile(safePath, overwrite: true);
        }
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destDir, CancellationToken ct)
    {
        Directory.CreateDirectory(destDir);

        foreach (var file in Directory.EnumerateFiles(sourceDir))
        {
            ct.ThrowIfCancellationRequested();
            var destFile = Path.Combine(destDir, Path.GetFileName(file));
            File.Copy(file, destFile, overwrite: true);
        }

        foreach (var subDir in Directory.EnumerateDirectories(sourceDir))
        {
            ct.ThrowIfCancellationRequested();
            var destSubDir = Path.Combine(destDir, Path.GetFileName(subDir));
            CopyDirectoryRecursive(subDir, destSubDir, ct);
        }
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(
            Path.GetTempPath(),
            "AntigravityConfigMigrator_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void TryDeleteFileQuietly(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // 一時ファイル掃除時の例外は後続処理を阻害しない
        }
    }

    private static void TryDeleteDirectoryQuietly(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // 一時ディレクトリ掃除時の例外は後続処理を阻害しない
        }
    }
}
