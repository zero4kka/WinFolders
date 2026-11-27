using System.Net.Http;
using System.Text.Json;

namespace WinFolders.Services;

public readonly record struct UpdateCheckResult(bool Success, bool UpdateAvailable, string LatestVersion, string ReleaseUrl, string? ErrorMessage = null);

/// <summary>
/// Checks the latest public WinFolders release via GitHub Releases API.
/// </summary>
public static class UpdateCheckerService
{
    public const string CurrentVersion = "1.2.0";
    private const string LatestReleaseApi = "https://api.github.com/repos/zero4kka/WinFolders/releases/latest";
    private const string FallbackReleasesUrl = "https://github.com/zero4kka/WinFolders/releases/latest";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(6)
    };

    static UpdateCheckerService()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd($"WinFolders/{CurrentVersion}");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public static bool IsNewerVersion(string currentVersion, string candidateTag)
    {
        string cleanCurrent = currentVersion.Trim().TrimStart('v', 'V');
        string cleanCandidate = candidateTag.Trim().TrimStart('v', 'V');

        int dashC = cleanCurrent.IndexOf('-');
        if (dashC > 0) cleanCurrent = cleanCurrent[..dashC];
        int dashN = cleanCandidate.IndexOf('-');
        if (dashN > 0) cleanCandidate = cleanCandidate[..dashN];

        if (Version.TryParse(cleanCurrent, out var cur) && Version.TryParse(cleanCandidate, out var next))
        {
            return next > cur;
        }
        return false;
    }

    public static async Task<UpdateCheckResult> CheckForUpdatesAsync()
    {
        try
        {
            using var resp = await Http.GetAsync(LatestReleaseApi);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(false, false, CurrentVersion, FallbackReleasesUrl, $"HTTP {(int)resp.StatusCode}");
            }

            string json = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? CurrentVersion) : CurrentVersion;
            string url = root.TryGetProperty("html_url", out var urlEl) ? (urlEl.GetString() ?? FallbackReleasesUrl) : FallbackReleasesUrl;
            bool isNewer = IsNewerVersion(CurrentVersion, tag);

            return new UpdateCheckResult(true, isNewer, tag.TrimStart('v', 'V'), url);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, false, CurrentVersion, FallbackReleasesUrl, ex.Message);
        }
    }
}
