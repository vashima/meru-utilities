using System.Text.Json;

namespace AtlassianAdminPortal.Services;

/// <summary>
/// Append-only audit log for sandbox refresh initiations.
/// Atlassian exposes no public REST API for sandbox refresh (checked against the
/// Cloud Admin changelog, July 2026), so the portal records WHO initiated WHAT and
/// WHEN, optionally raises a tracking Jira issue, and deep-links the admin to
/// admin.atlassian.com to execute. If Atlassian ships an API, wire it up here.
/// </summary>
public class SandboxAuditService
{
    private static readonly SemaphoreSlim FileLock = new(1, 1);
    private readonly string _filePath;
    private readonly ILogger<SandboxAuditService> _logger;

    public SandboxAuditService(IWebHostEnvironment environment, ILogger<SandboxAuditService> logger)
    {
        var dataDir = Path.Combine(environment.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dataDir);
        _filePath = Path.Combine(dataDir, "sandbox-audit.jsonl");
        _logger = logger;
    }

    public async Task RecordAsync(SandboxAuditEntry entry, CancellationToken ct = default)
    {
        var line = JsonSerializer.Serialize(entry) + Environment.NewLine;
        await FileLock.WaitAsync(ct);
        try
        {
            await File.AppendAllTextAsync(_filePath, line, ct);
        }
        finally
        {
            FileLock.Release();
        }
    }

    public async Task<List<SandboxAuditEntry>> GetRecentAsync(int count, CancellationToken ct = default)
    {
        var entries = new List<SandboxAuditEntry>();
        if (!File.Exists(_filePath)) return entries;

        string[] lines;
        await FileLock.WaitAsync(ct);
        try
        {
            lines = await File.ReadAllLinesAsync(_filePath, ct);
        }
        finally
        {
            FileLock.Release();
        }

        foreach (var line in lines.Reverse())
        {
            if (entries.Count >= count) break;
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                var entry = JsonSerializer.Deserialize<SandboxAuditEntry>(line);
                if (entry is not null) entries.Add(entry);
            }
            catch (JsonException ex)
            {
                _logger.LogDebug(ex, "Skipping malformed audit line.");
            }
        }
        return entries;
    }
}
