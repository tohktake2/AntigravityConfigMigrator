using AntigravityConfigMigrator.Core.Models;
using AntigravityConfigMigrator.Core.Services;

namespace AntigravityConfigMigrator.Tests;

public sealed class GeminiConfigScannerTests : IDisposable
{
    private readonly string _tempRoot;

    public GeminiConfigScannerTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "GeminiScannerTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public async Task ScanAsync_各カテゴリの設定を正しく分類しプライベート領域を除外する()
    {
        // グローバルルール
        File.WriteAllText(Path.Combine(_tempRoot, "GEMINI.md"), "# Global Rule");
        Directory.CreateDirectory(Path.Combine(_tempRoot, "config", "rules"));
        File.WriteAllText(Path.Combine(_tempRoot, "config", "rules", "coding.md"), "# Coding");

        // スキル
        var skillDir = Path.Combine(_tempRoot, "config", "skills", "dev-helper");
        Directory.CreateDirectory(Path.Combine(skillDir, "scripts"));
        File.WriteAllText(Path.Combine(skillDir, "SKILL.md"), """
            ---
            name: dev-helper
            description: 開発補助スキル
            ---
            """);
        File.WriteAllText(Path.Combine(skillDir, "scripts", "run.ps1"), "Write-Host ok");

        // MCP / Hooks / Plugin / JSON
        File.WriteAllText(Path.Combine(_tempRoot, "config", "mcp_config.json"), "{}");
        File.WriteAllText(Path.Combine(_tempRoot, "config", "hooks.json"), "{}");
        var pluginDir = Path.Combine(_tempRoot, "config", "plugins", "my-plugin");
        Directory.CreateDirectory(pluginDir);
        File.WriteAllText(Path.Combine(pluginDir, "plugin.json"), """{"name":"my-plugin","description":"desc"}""");
        File.WriteAllText(Path.Combine(_tempRoot, "config", "config.json"), "{}");

        // 除外すべきプライベート領域（会話履歴・brain等）
        var brainDir = Path.Combine(_tempRoot, "antigravity", "brain", "conv-1");
        Directory.CreateDirectory(brainDir);
        File.WriteAllText(Path.Combine(brainDir, "secret.txt"), "private");

        var scanner = new GeminiConfigScanner();
        var items = await scanner.ScanAsync(_tempRoot);

        Assert.Contains(items, x => x.RelativePath == "GEMINI.md" && x.Category == ConfigItemCategory.GlobalRule && x.DefaultSelected);
        Assert.Contains(items, x => x.RelativePath == "config/rules/coding.md" && x.Category == ConfigItemCategory.GlobalRule);
        var skill = Assert.Single(items, x => x.Category == ConfigItemCategory.Skill);
        Assert.Equal("dev-helper", skill.DisplayName);
        Assert.Equal("開発補助スキル", skill.Description);
        Assert.Equal(2, skill.FileCount);
        Assert.True(skill.DefaultSelected);

        var mcp = Assert.Single(items, x => x.Category == ConfigItemCategory.McpConfig);
        Assert.Equal(SensitivityLevel.CautionSecrets, mcp.Sensitivity);
        Assert.False(mcp.DefaultSelected);

        Assert.Contains(items, x => x.Category == ConfigItemCategory.HookConfig && !x.DefaultSelected);
        Assert.Contains(items, x => x.Category == ConfigItemCategory.Plugin && x.DisplayName == "my-plugin" && !x.DefaultSelected);
        Assert.Contains(items, x => x.Category == ConfigItemCategory.JsonConfig && x.RelativePath == "config/config.json");

        // brain配下が含まれないこと
        Assert.DoesNotContain(items, x => x.RelativePath.Contains("brain", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ScanAsync_存在しないディレクトリでは空リストを返す()
    {
        var scanner = new GeminiConfigScanner();
        var items = await scanner.ScanAsync(Path.Combine(_tempRoot, "non-existent"));
        Assert.Empty(items);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }
}
