using AntigravityConfigMigrator.Core.Services;

namespace AntigravityConfigMigrator.Tests;

public sealed class SkillMetadataParserTests
{
    [Fact]
    public void ParseSkillMarkdown_複数行descriptionを正しく抽出できる()
    {
        const string markdown = """
            ---
            name: sample-skill
            description: >-
              最初の行の説明。
              二行目の説明。
            ---

            # 本文
            """;

        var (name, desc) = SkillMetadataParser.ParseSkillMarkdown(markdown);

        Assert.Equal("sample-skill", name);
        Assert.Equal("最初の行の説明。 二行目の説明。", desc);
    }

    [Fact]
    public void ParseSkillMarkdown_単一行とクォートを正しく抽出できる()
    {
        const string markdown = """
            ---
            name: "quoted-skill"
            description: 'シンプルなスキル説明'
            ---
            """;

        var (name, desc) = SkillMetadataParser.ParseSkillMarkdown(markdown);

        Assert.Equal("quoted-skill", name);
        Assert.Equal("シンプルなスキル説明", desc);
    }

    [Fact]
    public void ParsePluginJson_正常JSONと破損JSONを安全に処理できる()
    {
        var (name, desc) = SkillMetadataParser.ParsePluginJson(
            """{"name": "my-plugin", "description": "テストプラグイン"}""");
        Assert.Equal("my-plugin", name);
        Assert.Equal("テストプラグイン", desc);

        var (badName, badDesc) = SkillMetadataParser.ParsePluginJson("{ invalid json");
        Assert.Null(badName);
        Assert.Null(badDesc);
    }
}
