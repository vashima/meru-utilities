namespace AtlassianAdminPortal.Services;

/// <summary>
/// Minimal Atlassian Document Format builder. Jira REST v3 requires issue
/// descriptions in ADF rather than plain text.
/// </summary>
public static class Adf
{
    /// <summary>Plain text -> ADF doc: blank-line-separated blocks become paragraphs.</summary>
    public static object? FromPlainText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var paragraphs = text
            .Replace("\r\n", "\n")
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(block => block.Trim())
            .Where(block => block.Length > 0)
            .Select(block => new
            {
                type = "paragraph",
                content = new object[]
                {
                    new { type = "text", text = block.Replace('\n', ' ') }
                }
            })
            .Cast<object>()
            .ToList();

        if (paragraphs.Count == 0) return null;

        return new
        {
            type = "doc",
            version = 1,
            content = paragraphs
        };
    }
}
