using AntigravityConfigMigrator.Core.Abstractions;
using AntigravityConfigMigrator.Core.Models;

namespace AntigravityConfigMigrator.Core.Services;

/// <summary>
/// ~/.gemini 配下の Antigravity グローバル設定（ルール・スキル・ワークフロー・MCP・フック・プラグイン・JSON設定）を検出するスキャナー。
/// 会話履歴や認証キャッシュ等のプライベート領域は意図的に除外する。
/// </summary>
public sealed class GeminiConfigScanner : IGeminiConfigScanner
{
    private readonly ILogSink? _log;

    public GeminiConfigScanner(ILogSink? log = null)
    {
        _log = log;
    }

    public Task<IReadOnlyList<MigrationItem>> ScanAsync(
        string geminiRootPath,
        CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<MigrationItem>>(() => ScanInternal(geminiRootPath, cancellationToken), cancellationToken);
    }

    private IReadOnlyList<MigrationItem> ScanInternal(string geminiRootPath, CancellationToken ct)
    {
        var items = new List<MigrationItem>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(geminiRootPath) || !Directory.Exists(geminiRootPath))
        {
            _log?.Warn($"スキャン対象のルートディレクトリが存在しません: {geminiRootPath}");
            return items;
        }

        // 1. グローバルルール（単一ファイル）
        TryAddSingleFile(
            geminiRootPath, "GEMINI.md", "GEMINI.md (ルート直下)",
            ConfigItemCategory.GlobalRule,
            "全プロジェクト共通のグローバルルール定義ファイル",
            SensitivityLevel.Normal, string.Empty, defaultSelected: true, items, seenIds);

        TryAddSingleFile(
            geminiRootPath, "AGENTS.md", "AGENTS.md (ルート直下)",
            ConfigItemCategory.GlobalRule,
            "全プロジェクト共通のエージェントルール定義ファイル",
            SensitivityLevel.Normal, string.Empty, defaultSelected: true, items, seenIds);

        TryAddSingleFile(
            geminiRootPath, "config/GEMINI.md", "config/GEMINI.md",
            ConfigItemCategory.GlobalRule,
            "グローバル設定ディレクトリ内のルール定義ファイル",
            SensitivityLevel.Normal, string.Empty, defaultSelected: true, items, seenIds);

        TryAddSingleFile(
            geminiRootPath, "config/AGENTS.md", "config/AGENTS.md",
            ConfigItemCategory.GlobalRule,
            "グローバル設定ディレクトリ内のエージェントルール定義ファイル",
            SensitivityLevel.Normal, string.Empty, defaultSelected: true, items, seenIds);

        // config/rules 配下のルールファイル・ディレクトリ
        ScanChildren(
            geminiRootPath, "config/rules", ConfigItemCategory.GlobalRule,
            "グローバルルール", SensitivityLevel.Normal, string.Empty,
            defaultSelected: true, parseMetadata: false, items, seenIds, ct);

        // 2. スキル（config/skills/<name>/）
        ScanChildren(
            geminiRootPath, "config/skills", ConfigItemCategory.Skill,
            "カスタムスキル", SensitivityLevel.Normal, string.Empty,
            defaultSelected: true, parseMetadata: true, items, seenIds, ct);

        // 3. ワークフロー（config/workflows/ およびレガシー antigravity/global_workflows/）
        ScanChildren(
            geminiRootPath, "config/workflows", ConfigItemCategory.Workflow,
            "グローバルワークフロー", SensitivityLevel.Normal, string.Empty,
            defaultSelected: true, parseMetadata: false, items, seenIds, ct);

        ScanChildren(
            geminiRootPath, "antigravity/global_workflows", ConfigItemCategory.Workflow,
            "グローバルワークフロー (レガシー配置)", SensitivityLevel.Normal, string.Empty,
            defaultSelected: true, parseMetadata: false, items, seenIds, ct);

        // 4. MCP サーバー設定（環境依存パス・APIキー等を含む可能性あり）
        TryAddSingleFile(
            geminiRootPath, "config/mcp_config.json", "config/mcp_config.json",
            ConfigItemCategory.McpConfig,
            "グローバル MCP サーバー接続設定",
            SensitivityLevel.CautionSecrets,
            "APIキー・環境変数・ローカル絶対パスが含まれる可能性があります。内容を確認のうえ移行してください。",
            defaultSelected: false, items, seenIds);

        TryAddSingleFile(
            geminiRootPath, "antigravity/mcp_config.json", "antigravity/mcp_config.json",
            ConfigItemCategory.McpConfig,
            "Antigravity MCP サーバー接続設定",
            SensitivityLevel.CautionSecrets,
            "APIキー・環境変数・ローカル絶対パスが含まれる可能性があります。内容を確認のうえ移行してください。",
            defaultSelected: false, items, seenIds);

        // 5. フック設定
        TryAddSingleFile(
            geminiRootPath, "config/hooks.json", "config/hooks.json",
            ConfigItemCategory.HookConfig,
            "エージェントのライフサイクルフック定義",
            SensitivityLevel.CautionPathOrEnv,
            "ローカルスクリプトやコマンドパスが含まれる場合があります。移行先PCでのパス整合を確認してください。",
            defaultSelected: false, items, seenIds);

        // 6. プラグイン（config/plugins/<name>/）
        ScanChildren(
            geminiRootPath, "config/plugins", ConfigItemCategory.Plugin,
            "インストール済みプラグイン",
            SensitivityLevel.CautionPathOrEnv,
            "プラグイン本体はサイズが大きい場合や、別途サインイン・MCP設定が必要な場合があります。",
            defaultSelected: false, parseMetadata: true, items, seenIds, ct);

        // 7. JSON 設定ファイル群
        TryAddSingleFile(
            geminiRootPath, "config/skills.json", "config/skills.json",
            ConfigItemCategory.JsonConfig,
            "外部スキルディレクトリの登録設定",
            SensitivityLevel.CautionPathOrEnv,
            "ローカルディレクトリパスが記述されている場合、移行先PCの環境に合わせて修正が必要です。",
            defaultSelected: false, items, seenIds);

        TryAddSingleFile(
            geminiRootPath, "config/plugins.json", "config/plugins.json",
            ConfigItemCategory.JsonConfig,
            "外部プラグインディレクトリの登録設定",
            SensitivityLevel.CautionPathOrEnv,
            "ローカルディレクトリパスが記述されている場合、移行先PCの環境に合わせて修正が必要です。",
            defaultSelected: false, items, seenIds);

        TryAddSingleFile(
            geminiRootPath, "config/rules.json", "config/rules.json",
            ConfigItemCategory.JsonConfig,
            "ルール参照設定ファイル",
            SensitivityLevel.CautionPathOrEnv,
            "ローカルパスが含まれる場合は移行先PCに合わせて調整してください。",
            defaultSelected: false, items, seenIds);

        TryAddSingleFile(
            geminiRootPath, "config/config.json", "config/config.json",
            ConfigItemCategory.JsonConfig,
            "グローバル全体設定（プラグイン有効/無効など）",
            SensitivityLevel.CautionSecrets,
            "端末固有設定やアカウント関連設定が含まれる場合があります。",
            defaultSelected: false, items, seenIds);

        items.Sort((a, b) =>
        {
            var catCmp = ConfigCategoryMetadata.GetSortOrder(a.Category)
                .CompareTo(ConfigCategoryMetadata.GetSortOrder(b.Category));
            if (catCmp != 0)
            {
                return catCmp;
            }

            return StringComparer.OrdinalIgnoreCase.Compare(a.DisplayName, b.DisplayName);
        });

        _log?.Info($"スキャン完了: {items.Count} 件の移行可能項目を検出 ({geminiRootPath})");
        return items;
    }

    private void TryAddSingleFile(
        string geminiRootPath,
        string relativePath,
        string displayName,
        ConfigItemCategory category,
        string description,
        SensitivityLevel sensitivity,
        string warningMessage,
        bool defaultSelected,
        List<MigrationItem> items,
        HashSet<string> seenIds)
    {
        var normalized = GeminiPathResolver.NormalizeRelativePath(relativePath);
        if (seenIds.Contains(normalized))
        {
            return;
        }

        var fullPath = GeminiPathResolver.ResolveSafeChildPath(geminiRootPath, normalized);
        if (!File.Exists(fullPath))
        {
            return;
        }

        try
        {
            var fi = new FileInfo(fullPath);
            items.Add(new MigrationItem
            {
                Id = normalized,
                DisplayName = displayName,
                Category = category,
                IsDirectory = false,
                RelativePath = normalized,
                SourceFullPath = fullPath,
                FileCount = 1,
                TotalSizeBytes = fi.Length,
                LastModifiedUtc = fi.LastWriteTimeUtc,
                Description = description,
                Sensitivity = sensitivity,
                WarningMessage = warningMessage,
                DefaultSelected = defaultSelected
            });
            seenIds.Add(normalized);
        }
        catch (Exception ex)
        {
            _log?.Warn($"ファイル情報の取得をスキップしました ({fullPath}): {ex.Message}");
        }
    }

    private void ScanChildren(
        string geminiRootPath,
        string containerRelativePath,
        ConfigItemCategory category,
        string defaultDescription,
        SensitivityLevel sensitivity,
        string warningMessage,
        bool defaultSelected,
        bool parseMetadata,
        List<MigrationItem> items,
        HashSet<string> seenIds,
        CancellationToken ct)
    {
        var containerFullPath = GeminiPathResolver.ResolveSafeChildPath(geminiRootPath, containerRelativePath);
        if (!Directory.Exists(containerFullPath))
        {
            return;
        }

        // サブディレクトリを走査
        foreach (var dirPath in Directory.EnumerateDirectories(containerFullPath))
        {
            ct.ThrowIfCancellationRequested();

            var dirName = Path.GetFileName(dirPath);
            if (string.IsNullOrEmpty(dirName) || dirName.StartsWith('.'))
            {
                continue;
            }

            var relPath = GeminiPathResolver.NormalizeRelativePath($"{containerRelativePath}/{dirName}");
            if (seenIds.Contains(relPath))
            {
                continue;
            }

            var (fileCount, totalBytes, latestUtc) = MeasureDirectory(dirPath, ct);
            var displayName = dirName;
            var description = defaultDescription;

            if (parseMetadata)
            {
                TryPopulateDirectoryMetadata(dirPath, category, ref displayName, ref description);
            }

            items.Add(new MigrationItem
            {
                Id = relPath,
                DisplayName = displayName,
                Category = category,
                IsDirectory = true,
                RelativePath = relPath,
                SourceFullPath = dirPath,
                FileCount = fileCount,
                TotalSizeBytes = totalBytes,
                LastModifiedUtc = latestUtc,
                Description = description,
                Sensitivity = sensitivity,
                WarningMessage = warningMessage,
                DefaultSelected = defaultSelected
            });
            seenIds.Add(relPath);
        }

        // コンテナ直下のファイルも対象（rules/*.md や workflows/*.md 等）
        foreach (var filePath in Directory.EnumerateFiles(containerFullPath))
        {
            ct.ThrowIfCancellationRequested();

            var fileName = Path.GetFileName(filePath);
            if (string.IsNullOrEmpty(fileName) || fileName.StartsWith('.'))
            {
                continue;
            }

            var relPath = GeminiPathResolver.NormalizeRelativePath($"{containerRelativePath}/{fileName}");
            if (seenIds.Contains(relPath))
            {
                continue;
            }

            try
            {
                var fi = new FileInfo(filePath);
                items.Add(new MigrationItem
                {
                    Id = relPath,
                    DisplayName = fileName,
                    Category = category,
                    IsDirectory = false,
                    RelativePath = relPath,
                    SourceFullPath = filePath,
                    FileCount = 1,
                    TotalSizeBytes = fi.Length,
                    LastModifiedUtc = fi.LastWriteTimeUtc,
                    Description = defaultDescription,
                    Sensitivity = sensitivity,
                    WarningMessage = warningMessage,
                    DefaultSelected = defaultSelected
                });
                seenIds.Add(relPath);
            }
            catch (Exception ex)
            {
                _log?.Warn($"ファイル情報の取得をスキップしました ({filePath}): {ex.Message}");
            }
        }
    }

    private void TryPopulateDirectoryMetadata(
        string dirPath,
        ConfigItemCategory category,
        ref string displayName,
        ref string description)
    {
        try
        {
            if (category == ConfigItemCategory.Skill)
            {
                var skillMdPath = Path.Combine(dirPath, "SKILL.md");
                if (File.Exists(skillMdPath))
                {
                    var content = File.ReadAllText(skillMdPath);
                    var (name, desc) = SkillMetadataParser.ParseSkillMarkdown(content);
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        displayName = name;
                    }

                    if (!string.IsNullOrWhiteSpace(desc))
                    {
                        description = desc;
                    }
                }
            }
            else if (category == ConfigItemCategory.Plugin)
            {
                var pluginJsonPath = Path.Combine(dirPath, "plugin.json");
                if (File.Exists(pluginJsonPath))
                {
                    var content = File.ReadAllText(pluginJsonPath);
                    var (name, desc) = SkillMetadataParser.ParsePluginJson(content);
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        displayName = name;
                    }

                    if (!string.IsNullOrWhiteSpace(desc))
                    {
                        description = desc;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _log?.Warn($"メタデータの読み取りに失敗しました ({dirPath}): {ex.Message}");
        }
    }

    private (int FileCount, long TotalBytes, DateTimeOffset LatestUtc) MeasureDirectory(
        string dirPath,
        CancellationToken ct)
    {
        int count = 0;
        long bytes = 0;
        DateTimeOffset latest = Directory.GetLastWriteTimeUtc(dirPath);

        try
        {
            foreach (var file in Directory.EnumerateFiles(dirPath, "*", SearchOption.AllDirectories))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var fi = new FileInfo(file);
                    count++;
                    bytes += fi.Length;
                    if (fi.LastWriteTimeUtc > latest)
                    {
                        latest = fi.LastWriteTimeUtc;
                    }
                }
                catch (Exception ex)
                {
                    _log?.Warn($"配下ファイル計測をスキップしました ({file}): {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            _log?.Warn($"ディレクトリ走査をスキップしました ({dirPath}): {ex.Message}");
        }

        return (count, bytes, latest);
    }
}
