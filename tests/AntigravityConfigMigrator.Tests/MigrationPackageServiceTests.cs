using System.IO.Compression;
using AntigravityConfigMigrator.Core.Models;
using AntigravityConfigMigrator.Core.Services;

namespace AntigravityConfigMigrator.Tests;

public sealed class MigrationPackageServiceTests : IDisposable
{
    private readonly string _workDir;
    private readonly string _sourceGemini;
    private readonly string _targetGemini;
    private readonly GeminiConfigScanner _scanner;
    private readonly MigrationPackageService _service;

    public MigrationPackageServiceTests()
    {
        _workDir = Path.Combine(Path.GetTempPath(), "MigrationPkgTest_" + Guid.NewGuid().ToString("N"));
        _sourceGemini = Path.Combine(_workDir, "source_gemini");
        _targetGemini = Path.Combine(_workDir, "target_gemini");
        Directory.CreateDirectory(_sourceGemini);
        Directory.CreateDirectory(_targetGemini);

        _scanner = new GeminiConfigScanner();
        _service = new MigrationPackageService(_scanner);
        SeedSourceGemini();
    }

    private void SeedSourceGemini()
    {
        File.WriteAllText(Path.Combine(_sourceGemini, "GEMINI.md"), "# New Global Rule");

        var skillA = Path.Combine(_sourceGemini, "config", "skills", "skill-a");
        Directory.CreateDirectory(Path.Combine(skillA, "scripts"));
        File.WriteAllText(Path.Combine(skillA, "SKILL.md"), "---\nname: skill-a\ndescription: A\n---");
        File.WriteAllText(Path.Combine(skillA, "scripts", "a.txt"), "script-a");

        var skillB = Path.Combine(_sourceGemini, "config", "skills", "skill-b");
        Directory.CreateDirectory(skillB);
        File.WriteAllText(Path.Combine(skillB, "SKILL.md"), "---\nname: skill-b\ndescription: B\n---");
    }

    [Fact]
    public async Task Zipエクスポートと選択インポートが正しく往復できる()
    {
        var scanned = await _scanner.ScanAsync(_sourceGemini);
        var zipPath = Path.Combine(_workDir, "export.zip");

        var exportResult = await _service.ExportToZipAsync(_sourceGemini, scanned, zipPath);
        Assert.True(exportResult.Succeeded);
        Assert.True(File.Exists(zipPath));
        Assert.Equal(3, exportResult.CopiedItems.Count);

        var inspected = await _service.InspectPackageAsync(zipPath);
        Assert.True(inspected.IsZipArchive);
        Assert.True(inspected.HasManifest);
        Assert.Equal(3, inspected.Items.Count);

        // skill-a と GEMINI.md のみ選択してインポート（skill-b は除外）
        var toImport = inspected.Items
            .Where(x => x.RelativePath is "GEMINI.md" or "config/skills/skill-a")
            .ToList();

        var importResult = await _service.ImportFromPackageAsync(
            zipPath, _targetGemini, toImport, ConflictPolicy.BackupAndOverwrite);

        Assert.True(importResult.Succeeded);
        Assert.Equal(2, importResult.CopiedItems.Count);
        Assert.Equal("# New Global Rule", File.ReadAllText(Path.Combine(_targetGemini, "GEMINI.md")));
        Assert.True(File.Exists(Path.Combine(_targetGemini, "config", "skills", "skill-a", "scripts", "a.txt")));
        Assert.False(Directory.Exists(Path.Combine(_targetGemini, "config", "skills", "skill-b")));
    }

    [Fact]
    public async Task フォルダエクスポートと競合ポリシーBackupAndOverwriteとSkipが正しく動作する()
    {
        var scanned = await _scanner.ScanAsync(_sourceGemini);
        var exportFolder = Path.Combine(_workDir, "export_folder");

        var exportResult = await _service.ExportToFolderAsync(_sourceGemini, scanned, exportFolder);
        Assert.True(exportResult.Succeeded);

        // 移行先に既存ファイルを作成
        File.WriteAllText(Path.Combine(_targetGemini, "GEMINI.md"), "# Old Rule");

        var inspected = await _service.InspectPackageAsync(exportFolder);
        var ruleOnly = inspected.Items.Where(x => x.RelativePath == "GEMINI.md").ToList();

        // 競合検出の確認
        var conflicts = await _service.DetectConflictsAsync(_targetGemini, ruleOnly);
        Assert.Single(conflicts);
        Assert.True(conflicts[0].ExistsAtTarget);

        // まず Skip で上書きされないことを確認
        var skipResult = await _service.ImportFromPackageAsync(
            exportFolder, _targetGemini, ruleOnly, ConflictPolicy.Skip);
        Assert.True(skipResult.Succeeded);
        Assert.Single(skipResult.SkippedItems);
        Assert.Equal("# Old Rule", File.ReadAllText(Path.Combine(_targetGemini, "GEMINI.md")));

        // 次に BackupAndOverwrite でバックアップ作成＆上書きされることを確認
        var overwriteResult = await _service.ImportFromPackageAsync(
            exportFolder, _targetGemini, ruleOnly, ConflictPolicy.BackupAndOverwrite);
        Assert.True(overwriteResult.Succeeded);
        Assert.False(string.IsNullOrEmpty(overwriteResult.BackupDirectoryPath));
        Assert.Equal("# New Global Rule", File.ReadAllText(Path.Combine(_targetGemini, "GEMINI.md")));
        Assert.Equal("# Old Rule", File.ReadAllText(Path.Combine(overwriteResult.BackupDirectoryPath!, "GEMINI.md")));
    }

    [Fact]
    public async Task ZipSlipを含む不正なZIPのインポートを拒否する()
    {
        var maliciousZip = Path.Combine(_workDir, "malicious.zip");
        using (var archive = ZipFile.Open(maliciousZip, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("../../evil.txt");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("evil");
        }

        var dummyItem = new MigrationItem
        {
            Id = "GEMINI.md",
            DisplayName = "GEMINI.md",
            Category = ConfigItemCategory.GlobalRule,
            IsDirectory = false,
            RelativePath = "GEMINI.md"
        };

        var result = await _service.ImportFromPackageAsync(
            maliciousZip, _targetGemini, new[] { dummyItem }, ConflictPolicy.Overwrite);

        Assert.False(result.Succeeded);
        Assert.NotNull(result.ErrorMessage);
    }

    [Fact]
    public async Task Manifestが無いフォルダでもフォールバックスキャンで読み込める()
    {
        var inspected = await _service.InspectPackageAsync(_sourceGemini);
        Assert.False(inspected.HasManifest);
        Assert.Equal(3, inspected.Items.Count);
    }

    public void Dispose()
    {
        if (Directory.Exists(_workDir))
        {
            Directory.Delete(_workDir, recursive: true);
        }
    }
}
