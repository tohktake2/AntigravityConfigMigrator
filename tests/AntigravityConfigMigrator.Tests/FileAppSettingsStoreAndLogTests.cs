using AntigravityConfigMigrator.Core.Models;
using AntigravityConfigMigrator.Core.Services;

namespace AntigravityConfigMigrator.Tests;

public sealed class FileAppSettingsStoreAndLogTests : IDisposable
{
    private readonly string _tempDir;

    public FileAppSettingsStoreAndLogTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "SettingsLogTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task 設定の保存と読み込みが往復できる()
    {
        var path = Path.Combine(_tempDir, "settings.json");
        var store = new FileAppSettingsStore(path);

        var original = new AppSettings
        {
            LastExportPath = @"D:\Backup\ag.zip",
            LastImportPath = @"D:\Backup\ag.zip",
            DefaultExportAsZip = false,
            DefaultConflictPolicy = ConflictPolicy.Skip,
            CustomGeminiRootPath = @"C:\Custom\.gemini"
        };

        await store.SaveAsync(original);
        var loaded = await store.LoadAsync();

        Assert.Equal(original.LastExportPath, loaded.LastExportPath);
        Assert.Equal(original.DefaultExportAsZip, loaded.DefaultExportAsZip);
        Assert.Equal(ConflictPolicy.Skip, loaded.DefaultConflictPolicy);
        Assert.Equal(original.CustomGeminiRootPath, loaded.CustomGeminiRootPath);
    }

    [Fact]
    public async Task 破損または旧バージョン設定ファイルでも安全にフォールバックする()
    {
        var brokenPath = Path.Combine(_tempDir, "broken.json");
        File.WriteAllText(brokenPath, "{ broken json !!!");
        var brokenStore = new FileAppSettingsStore(brokenPath);
        var fallback = await brokenStore.LoadAsync();
        Assert.Equal(ConflictPolicy.BackupAndOverwrite, fallback.DefaultConflictPolicy);

        var legacyPath = Path.Combine(_tempDir, "legacy.json");
        File.WriteAllText(legacyPath, """{"LastExportPath":"C:\\old.zip","UnknownFutureField":123}""");
        var legacyStore = new FileAppSettingsStore(legacyPath);
        var loadedLegacy = await legacyStore.LoadAsync();
        Assert.Equal(@"C:\old.zip", loadedLegacy.LastExportPath);
        Assert.Equal(AppSettings.CurrentSchemaVersion, loadedLegacy.SchemaVersion);
    }

    [Fact]
    public async Task FileLogSink_非同期キューでログをファイル出力し購読者にも通知する()
    {
        var received = new List<string>();
        var logDir = Path.Combine(_tempDir, "logs");
        string logFilePath;

        await using (var sink = new FileLogSink(logDir, line => received.Add(line)))
        {
            logFilePath = sink.LogFilePath;
            sink.Info("テスト情報");
            sink.Warn("テスト警告");
            sink.Error("テストエラー", new InvalidOperationException("詳細"));
        }

        Assert.Equal(3, received.Count);
        Assert.True(File.Exists(logFilePath));
        var content = File.ReadAllText(logFilePath);
        Assert.Contains("テスト情報", content);
        Assert.Contains("テスト警告", content);
        Assert.Contains("InvalidOperationException: 詳細", content);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
