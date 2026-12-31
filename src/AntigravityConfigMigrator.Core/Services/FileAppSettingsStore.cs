using System.Text;
using System.Text.Json;
using AntigravityConfigMigrator.Core.Abstractions;
using AntigravityConfigMigrator.Core.Models;

namespace AntigravityConfigMigrator.Core.Services;

/// <summary>
/// アプリケーション設定を JSON ファイルに非同期保存・読み込みするストア。
/// 旧バージョンまたは破損した設定ファイルでも安全に既定値へフォールバックする。
/// </summary>
public sealed class FileAppSettingsStore : IAppSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _settingsFilePath;
    private readonly ILogSink? _log;

    public FileAppSettingsStore(string? settingsFilePath = null, ILogSink? log = null)
    {
        _settingsFilePath = string.IsNullOrWhiteSpace(settingsFilePath)
            ? GetDefaultSettingsFilePath()
            : settingsFilePath;
        _log = log;
    }

    public static string GetDefaultSettingsFilePath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "AntigravityConfigMigrator", "settings.json");
    }

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_settingsFilePath))
        {
            return new AppSettings();
        }

        try
        {
            await using var stream = new FileStream(
                _settingsFilePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
            var loaded = await JsonSerializer.DeserializeAsync<AppSettings>(stream, JsonOptions, cancellationToken);
            if (loaded == null)
            {
                _log?.Warn("設定ファイルの内容が空だったため既定値へフォールバックしました。");
                return new AppSettings();
            }

            // 下位互換性: 旧バージョンや未知値でも安全な状態に補正
            if (loaded.SchemaVersion <= 0)
            {
                loaded.SchemaVersion = AppSettings.CurrentSchemaVersion;
            }

            if (!Enum.IsDefined(loaded.DefaultConflictPolicy))
            {
                loaded.DefaultConflictPolicy = ConflictPolicy.BackupAndOverwrite;
            }

            return loaded;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log?.Warn($"設定ファイルの読み込みに失敗したため既定値を使用します ({_settingsFilePath}): {ex.Message}");
            return new AppSettings();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        var dir = Path.GetDirectoryName(_settingsFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(settings, JsonOptions);
        await File.WriteAllTextAsync(
            _settingsFilePath,
            json,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            cancellationToken);
    }
}
