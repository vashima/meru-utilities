using AtlassianAdminPortal.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AtlassianAdminPortal.Pages.Admin;

public class TokensModel : PageModel
{
    private readonly IOrgAdminClient _client;
    private readonly ILogger<TokensModel> _logger;

    public TokensModel(IOrgAdminClient client, ILogger<TokensModel> logger)
    {
        _client = client;
        _logger = logger;
    }

    [BindProperty(SupportsGet = true)]
    public string? Q { get; set; }

    public bool NotConfigured { get; private set; }
    public string? ErrorMessage { get; private set; }

    public List<ApiTokenRow> Tokens { get; private set; } = new();
    public List<ApiKeyRow> Keys { get; private set; } = new();
    public bool TokensTruncated { get; private set; }
    public bool KeysTruncated { get; private set; }
    public int? TokenCountApi { get; private set; }
    public int? KeyCountApi { get; private set; }

    public int ExpiredCount { get; private set; }
    public int ExpiringSoonCount { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!_client.IsConfigured)
        {
            NotConfigured = true;
            return;
        }

        try
        {
            var tokensTask = _client.GetUserApiTokensAsync(ct);
            var keysTask = _client.GetAdminApiKeysAsync(ct);
            var tokenCountTask = _client.GetUserApiTokenCountAsync(ct);
            var keyCountTask = _client.GetAdminApiKeyCountAsync(ct);
            await Task.WhenAll(tokensTask, keysTask, tokenCountTask, keyCountTask);

            var tokens = tokensTask.Result;
            var keys = keysTask.Result;
            TokensTruncated = tokens.Truncated;
            KeysTruncated = keys.Truncated;
            TokenCountApi = tokenCountTask.Result;
            KeyCountApi = keyCountTask.Result;

            Tokens = Sort(Filter(tokens.Items, t => $"{t.Label} {t.UserName} {t.UserEmail}"), t => t.ExpiresAt);
            Keys = Sort(Filter(keys.Items, k => $"{k.Label} {k.CreatedBy}"), k => k.ExpiresAt);

            ExpiredCount =
                Tokens.Count(t => t.Status == CredentialStatus.Expired) +
                Keys.Count(k => k.Status == CredentialStatus.Expired);
            ExpiringSoonCount =
                Tokens.Count(t => t.Status == CredentialStatus.ExpiringSoon) +
                Keys.Count(k => k.Status == CredentialStatus.ExpiringSoon);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load token/key inventory.");
            ErrorMessage = ex.Message;
        }
    }

    private List<T> Filter<T>(List<T> items, Func<T, string> haystack)
    {
        if (string.IsNullOrWhiteSpace(Q)) return items;
        return items
            .Where(i => haystack(i).Contains(Q.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private static List<T> Sort<T>(List<T> items, Func<T, DateTimeOffset?> expiry) =>
        items.OrderBy(i => expiry(i) ?? DateTimeOffset.MaxValue).ToList();
}
