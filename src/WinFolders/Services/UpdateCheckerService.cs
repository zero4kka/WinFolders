using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace WinFolders.Services;

public readonly record struct UpdateAssetInfo(
    string Name,
    string DownloadUrl,
    long SizeBytes,
    string? Sha256Digest = null);

public readonly record struct UpdateCheckResult(
    bool Success,
    bool UpdateAvailable,
    string LatestVersion,
    string ReleaseUrl,
    string? ErrorMessage = null,
    string ReleaseNotes = "",
    UpdateAssetInfo? BestAsset = null);

public readonly record struct UpdateDownloadProgress(
    long BytesDownloaded,
    long TotalBytes,
    double Percent,
    string StatusText);

/// <summary>
/// Checks GitHub Releases API, picks the optimal installer asset (light vs self-contained),
/// downloads with live progress + cancellation, and verifies SHA-256 integrity before self-updating.
/// </summary>
public static class UpdateCheckerService
{
    public const string CurrentVersion = "1.3.2";
    private const string LatestReleaseApi = "https://api.github.com/repos/zero4kka/WinFolders/releases/latest";
    private const string FallbackReleasesUrl = "https://github.com/zero4kka/WinFolders/releases/latest";

    private static readonly HttpClient ApiHttp = CreateClient(TimeSpan.FromSeconds(10));
    private static readonly HttpClient DownloadHttp = CreateClient(TimeSpan.FromMinutes(15));

    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"WinFolders/{CurrentVersion}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static bool IsRunningSelfContained()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                // Self-contained single-file exe is ~70 MB; light/framework-dependent exe is < 1 MB.
                return new FileInfo(exePath).Length >= 10 * 1024 * 1024;
            }
        }
        catch { }
        return true;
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

    public static UpdateAssetInfo? SelectBestAsset(IReadOnlyList<UpdateAssetInfo> assets, bool preferSelfContained)
    {
        if (assets.Count == 0) return null;

        UpdateAssetInfo? light = null;
        UpdateAssetInfo? full = null;
        UpdateAssetInfo? anyExe = null;

        foreach (var asset in assets)
        {
            if (string.IsNullOrWhiteSpace(asset.DownloadUrl) ||
                !asset.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            anyExe ??= asset;

            if (asset.Name.Contains("light", StringComparison.OrdinalIgnoreCase))
            {
                light = asset;
            }
            else if (asset.Name.Equals("WinFoldersSetup.exe", StringComparison.OrdinalIgnoreCase) ||
                     asset.Name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
            {
                full = asset;
            }
        }

        if (preferSelfContained)
        {
            return full ?? light ?? anyExe;
        }

        return light ?? full ?? anyExe;
    }

    public static UpdateCheckResult ParseReleaseJson(string json, string currentVersion, bool preferSelfContained)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        string tag = root.TryGetProperty("tag_name", out var tagEl)
            ? (tagEl.GetString() ?? currentVersion)
            : currentVersion;

        string url = root.TryGetProperty("html_url", out var urlEl)
            ? (urlEl.GetString() ?? FallbackReleasesUrl)
            : FallbackReleasesUrl;

        string rawBody = root.TryGetProperty("body", out var bodyEl)
            ? (bodyEl.GetString() ?? string.Empty)
            : string.Empty;

        var assets = new List<UpdateAssetInfo>();
        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in assetsEl.EnumerateArray())
            {
                string name = item.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? string.Empty) : string.Empty;
                string dlUrl = item.TryGetProperty("browser_download_url", out var uEl) ? (uEl.GetString() ?? string.Empty) : string.Empty;
                long size = item.TryGetProperty("size", out var sEl) && sEl.TryGetInt64(out long s) ? s : 0;
                string? digest = item.TryGetProperty("digest", out var dEl) ? dEl.GetString() : null;

                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(dlUrl))
                {
                    assets.Add(new UpdateAssetInfo(name, dlUrl, size, digest));
                }
            }
        }

        bool isNewer = IsNewerVersion(currentVersion, tag);
        var bestAsset = SelectBestAsset(assets, preferSelfContained);
        string notes = CleanReleaseNotes(rawBody);

        return new UpdateCheckResult(
            Success: true,
            UpdateAvailable: isNewer,
            LatestVersion: tag.Trim().TrimStart('v', 'V'),
            ReleaseUrl: url,
            ErrorMessage: null,
            ReleaseNotes: notes,
            BestAsset: bestAsset);
    }

    public static string CleanReleaseNotes(string rawMarkdown)
    {
        if (string.IsNullOrWhiteSpace(rawMarkdown)) return string.Empty;

        var sb = new StringBuilder();
        var lines = rawMarkdown.Replace("\r\n", "\n").Split('\n');

        foreach (string rawLine in lines)
        {
            string line = rawLine.Trim();
            if (string.IsNullOrEmpty(line)) continue;
            if (line.StartsWith("[![", StringComparison.Ordinal)) continue;
            if (line.StartsWith("<p", StringComparison.OrdinalIgnoreCase)) continue;
            if (line.StartsWith("---", StringComparison.Ordinal)) continue;

            // Stop before the "What to download" section — irrelevant inside the auto-updater dialog
            if (line.StartsWith("### Что скачать", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("### Downloads", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("## Downloads", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            if (line.StartsWith("### ", StringComparison.Ordinal) || line.StartsWith("## ", StringComparison.Ordinal))
            {
                string heading = line.TrimStart('#', ' ');
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine(heading);
                continue;
            }

            // Clean basic markdown emphasis/code ticks for crisp plain-text display
            string clean = line.Replace("**", "").Replace("`", "");
            clean = Regex.Replace(clean, @"\[([^\]]+)\]\([^\)]+\)", "$1");
            if (clean.StartsWith("- ", StringComparison.Ordinal))
            {
                clean = "• " + clean[2..];
            }
            sb.AppendLine(clean);
        }

        return sb.ToString().Trim();
    }

    public static async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await ApiHttp.GetAsync(LatestReleaseApi, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(false, false, CurrentVersion, FallbackReleasesUrl, $"HTTP {(int)resp.StatusCode}");
            }

            string json = await resp.Content.ReadAsStringAsync(ct);
            return ParseReleaseJson(json, CurrentVersion, IsRunningSelfContained());
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, false, CurrentVersion, FallbackReleasesUrl, ex.Message);
        }
    }

    public static async Task<string> DownloadUpdateAsync(
        UpdateAssetInfo asset,
        string targetVersion,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        string updateDir = Path.Combine(Path.GetTempPath(), "WinFolders-Update");
        Directory.CreateDirectory(updateDir);

        string safeVersion = Regex.Replace(targetVersion, @"[^0-9A-Za-z._-]", "");
        if (string.IsNullOrWhiteSpace(safeVersion)) safeVersion = "latest";
        string destPath = Path.Combine(updateDir, $"WinFoldersUpdate-{safeVersion}.exe");
        string partPath = destPath + ".part";

        try
        {
            if (File.Exists(partPath)) File.Delete(partPath);
            if (File.Exists(destPath)) File.Delete(destPath);

            progress?.Report(new UpdateDownloadProgress(
                0,
                asset.SizeBytes,
                0,
                LocalizationService.T("Подключение к GitHub...", "Connecting to GitHub...")));

            using var resp = await DownloadHttp.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();

            long totalBytes = resp.Content.Headers.ContentLength ?? asset.SizeBytes;

            await using (var remoteStream = await resp.Content.ReadAsStreamAsync(ct))
            await using (var localStream = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                byte[] buffer = new byte[81920];
                long downloaded = 0;
                long lastReportTick = 0;

                while (true)
                {
                    int read = await remoteStream.ReadAsync(buffer, ct);
                    if (read == 0) break;

                    await localStream.WriteAsync(buffer.AsMemory(0, read), ct);
                    downloaded += read;

                    long now = Environment.TickCount64;
                    if (now - lastReportTick >= 80 || (totalBytes > 0 && downloaded >= totalBytes))
                    {
                        lastReportTick = now;
                        double pct = totalBytes > 0 ? Math.Clamp(downloaded * 100.0 / totalBytes, 0, 100) : 0;
                        string status = totalBytes > 0
                            ? LocalizationService.T(
                                $"Скачивание: {FormatSize(downloaded)} из {FormatSize(totalBytes)}",
                                $"Downloading: {FormatSize(downloaded)} of {FormatSize(totalBytes)}")
                            : LocalizationService.T(
                                $"Скачивание: {FormatSize(downloaded)}",
                                $"Downloading: {FormatSize(downloaded)}");

                        progress?.Report(new UpdateDownloadProgress(downloaded, totalBytes, pct, status));
                    }
                }
            }

            // Basic PE executable sanity check (MZ header + > 100 KB)
            var fileInfo = new FileInfo(partPath);
            if (!fileInfo.Exists || fileInfo.Length < 100 * 1024)
            {
                throw new InvalidDataException(LocalizationService.T(
                    "Скачанный файл повреждён или неполный.",
                    "Downloaded file is corrupted or incomplete."));
            }

            byte[] header = new byte[2];
            using (var fs = File.OpenRead(partPath))
            {
                if (fs.Read(header, 0, 2) < 2 || header[0] != (byte)'M' || header[1] != (byte)'Z')
                {
                    throw new InvalidDataException(LocalizationService.T(
                        "Скачанный файл не является исполняемым файлом Windows.",
                        "Downloaded file is not a valid Windows executable."));
                }
            }

            // Verify SHA-256 digest when provided by GitHub Releases API
            if (!string.IsNullOrWhiteSpace(asset.Sha256Digest))
            {
                progress?.Report(new UpdateDownloadProgress(
                    fileInfo.Length,
                    fileInfo.Length,
                    99,
                    LocalizationService.T("Проверка целостности файла (SHA-256)...", "Verifying file integrity (SHA-256)...")));

                bool ok = await VerifySha256Async(partPath, asset.Sha256Digest, ct);
                if (!ok)
                {
                    throw new InvalidDataException(LocalizationService.T(
                        "Контрольная сумма SHA-256 не совпала. Обновление отменено.",
                        "SHA-256 checksum mismatch. Update aborted."));
                }
            }

            File.Move(partPath, destPath, overwrite: true);

            progress?.Report(new UpdateDownloadProgress(
                fileInfo.Length,
                fileInfo.Length,
                100,
                LocalizationService.T("Готово к перезапуску...", "Ready to restart...")));

            return destPath;
        }
        catch
        {
            try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
            try { if (File.Exists(destPath)) File.Delete(destPath); } catch { }
            throw;
        }
    }

    public static async Task<bool> VerifySha256Async(string filePath, string expectedDigest, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(expectedDigest)) return true;

        string expectedHex = expectedDigest.Trim();
        if (expectedHex.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
        {
            expectedHex = expectedHex["sha256:".Length..].Trim();
        }

        await using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        byte[] hash = await SHA256.HashDataAsync(fs, ct);
        string actualHex = Convert.ToHexString(hash);
        return string.Equals(actualHex, expectedHex, StringComparison.OrdinalIgnoreCase);
    }

    public static string FormatSize(long bytes)
    {
        if (bytes <= 0) return LocalizationService.T("0 КБ", "0 KB");
        double mb = bytes / (1024.0 * 1024.0);
        if (mb >= 1.0) return LocalizationService.T($"{mb:F1} МБ", $"{mb:F1} MB");
        double kb = bytes / 1024.0;
        return LocalizationService.T($"{kb:F0} КБ", $"{kb:F0} KB");
    }
}
