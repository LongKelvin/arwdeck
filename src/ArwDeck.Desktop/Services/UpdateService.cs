using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ArwDeck.Services;

/// <summary>The newest published release on GitHub.</summary>
public sealed record ReleaseInfo(string Tag, string Name, string Url, bool IsNewer);

/// <summary>Asks GitHub for the latest release. Only when the user picks Help → Check for updates (never in the background).</summary>
public interface IUpdateService
{
    /// <summary>Throws on network or API errors.</summary>
    Task<ReleaseInfo> GetLatestAsync(CancellationToken ct = default);
}

public sealed class UpdateService : IUpdateService
{
    public const string Repo = "LongKelvin/arwdeck";
    public const string ReleasesUrl = $"https://github.com/{Repo}/releases";

    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ArwDeck", AppInfo.Version.ToString()));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return http;
    }

    public async Task<ReleaseInfo> GetLatestAsync(CancellationToken ct = default)
    {
        using var res = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest", ct);
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        var name = root.TryGetProperty("name", out var n) && n.GetString() is { Length: > 0 } s ? s : tag;
        var url = root.TryGetProperty("html_url", out var u) && u.GetString() is { Length: > 0 } h ? h : ReleasesUrl;
        return new ReleaseInfo(tag, name, url, ReleaseVersion.IsNewer(tag, AppInfo.Version));
    }
}
