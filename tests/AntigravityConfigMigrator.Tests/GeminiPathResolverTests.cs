using AntigravityConfigMigrator.Core.Services;

namespace AntigravityConfigMigrator.Tests;

public sealed class GeminiPathResolverTests
{
    [Fact]
    public void NormalizeRelativePath_Windows区切りをスラッシュへ正規化できる()
    {
        var result = GeminiPathResolver.NormalizeRelativePath(@"config\skills\my-skill");
        Assert.Equal("config/skills/my-skill", result);
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("config/../../evil.txt")]
    [InlineData("/etc/passwd")]
    [InlineData(@"C:\Windows\System32")]
    [InlineData("config/foo:bar")]
    public void NormalizeRelativePath_危険なパスを拒否する(string dangerousPath)
    {
        Assert.Throws<InvalidOperationException>(() =>
            GeminiPathResolver.NormalizeRelativePath(dangerousPath));
    }

    [Fact]
    public void ResolveSafeChildPath_ベースディレクトリ配下の安全な絶対パスを返す()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "GeminiPathResolverTest_" + Guid.NewGuid().ToString("N"));
        var resolved = GeminiPathResolver.ResolveSafeChildPath(tempRoot, "config/skills/demo");

        Assert.StartsWith(Path.GetFullPath(tempRoot), resolved, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(Path.Combine("config", "skills", "demo"), resolved, StringComparison.OrdinalIgnoreCase);
    }
}
