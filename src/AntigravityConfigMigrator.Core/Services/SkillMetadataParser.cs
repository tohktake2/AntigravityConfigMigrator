using System.Text;
using System.Text.Json;

namespace AntigravityConfigMigrator.Core.Services;

/// <summary>
/// SKILL.md の YAML frontmatter や plugin.json から説明文・表示名を安全に抽出するパーサー。
/// </summary>
public static class SkillMetadataParser
{
    /// <summary>
    /// SKILL.md のフロントマターから name / description を抽出する。
    /// </summary>
    public static (string? Name, string? Description) ParseSkillMarkdown(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return (null, null);
        }

        var lines = content.Replace("\r\n", "\n").Split('\n');
        if (lines.Length < 3 || lines[0].Trim() != "---")
        {
            return (null, null);
        }

        string? name = null;
        string? description = null;

        for (int i = 1; i < lines.Length; i++)
        {
            var line = lines[i];
            if (line.Trim() == "---")
            {
                break;
            }

            if (TryParseScalarField(line, "name:", out var parsedName))
            {
                name = TrimQuotes(parsedName);
                continue;
            }

            if (TryParseScalarField(line, "description:", out var parsedDesc))
            {
                var trimmed = parsedDesc.Trim();
                if (trimmed is ">" or ">-" or "|" or "|-")
                {
                    // 複数行ブロックのインデントされた続きを連結する
                    var sb = new StringBuilder();
                    int j = i + 1;
                    while (j < lines.Length)
                    {
                        var nextLine = lines[j];
                        if (nextLine.Trim() == "---")
                        {
                            break;
                        }

                        if (!string.IsNullOrWhiteSpace(nextLine) && !char.IsWhiteSpace(nextLine[0]))
                        {
                            break;
                        }

                        var part = nextLine.Trim();
                        if (part.Length > 0)
                        {
                            if (sb.Length > 0)
                            {
                                sb.Append(' ');
                            }

                            sb.Append(part);
                        }

                        j++;
                    }

                    description = sb.ToString();
                    i = j - 1;
                }
                else
                {
                    description = TrimQuotes(trimmed);
                }
            }
        }

        return (name, description);
    }

    /// <summary>
    /// plugin.json から name / description を抽出する。
    /// </summary>
    public static (string? Name, string? Description) ParsePluginJson(string jsonContent)
    {
        if (string.IsNullOrWhiteSpace(jsonContent))
        {
            return (null, null);
        }

        try
        {
            using var doc = JsonDocument.Parse(jsonContent);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return (null, null);
            }

            string? name = null;
            string? description = null;

            if (doc.RootElement.TryGetProperty("name", out var nameProp) &&
                nameProp.ValueKind == JsonValueKind.String)
            {
                name = nameProp.GetString();
            }

            if (doc.RootElement.TryGetProperty("description", out var descProp) &&
                descProp.ValueKind == JsonValueKind.String)
            {
                description = descProp.GetString();
            }

            return (name, description);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static bool TryParseScalarField(string line, string keyPrefix, out string value)
    {
        if (line.StartsWith(keyPrefix, StringComparison.OrdinalIgnoreCase))
        {
            value = line.Substring(keyPrefix.Length).Trim();
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static string TrimQuotes(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length >= 2 &&
            ((trimmed.StartsWith('"') && trimmed.EndsWith('"')) ||
             (trimmed.StartsWith('\'') && trimmed.EndsWith('\''))))
        {
            return trimmed[1..^1];
        }

        return trimmed;
    }
}
