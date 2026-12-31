namespace AntigravityConfigMigrator.Core.Services;

/// <summary>
/// ~/.gemini パス解決と相対パスの安全な正規化・検証を行うヘルパー。
/// パストラバーサル（.. やルート外参照）を厳格に防止する。
/// </summary>
public static class GeminiPathResolver
{
    /// <summary>
    /// 現在のユーザー環境における既定の ~/.gemini ディレクトリパスを返す。
    /// </summary>
    public static string GetDefaultGeminiRootPath()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(userProfile, ".gemini");
    }

    /// <summary>
    /// 相対パスを '/' 区切りに正規化し、安全な相対パスであることを検証する。
    /// </summary>
    public static string NormalizeRelativePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new ArgumentException("相対パスが空です。", nameof(relativePath));
        }

        var normalized = relativePath.Replace('\\', '/').Trim();
        if (normalized.StartsWith('/') || Path.IsPathRooted(normalized))
        {
            throw new InvalidOperationException($"絶対パスは許可されていません: {relativePath}");
        }

        var segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            throw new InvalidOperationException($"無効な相対パスです: {relativePath}");
        }

        foreach (var segment in segments)
        {
            if (segment == "." || segment == "..")
            {
                throw new InvalidOperationException($"親ディレクトリ参照を含むパスは許可されていません: {relativePath}");
            }

            if (segment.Contains(':'))
            {
                throw new InvalidOperationException($"ドライブ指定を含むパスは許可されていません: {relativePath}");
            }
        }

        return string.Join('/', segments);
    }

    /// <summary>
    /// ベースディレクトリと相対パスを安全に結合し、結果がベースディレクトリ配下に収まることを保証する。
    /// </summary>
    public static string ResolveSafeChildPath(string baseDirectory, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(baseDirectory))
        {
            throw new ArgumentException("ベースディレクトリが空です。", nameof(baseDirectory));
        }

        var normalizedRelative = NormalizeRelativePath(relativePath);
        var fullBase = Path.GetFullPath(baseDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var candidate = Path.GetFullPath(
            Path.Combine(fullBase, normalizedRelative.Replace('/', Path.DirectorySeparatorChar)));

        var basePrefix = fullBase + Path.DirectorySeparatorChar;
        if (!candidate.StartsWith(basePrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"パスが許可されたルートディレクトリの外を指しています: {relativePath}");
        }

        return candidate;
    }
}
