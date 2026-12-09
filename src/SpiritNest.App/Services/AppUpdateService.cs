using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace SpiritNest.Services;

/// <summary>
/// Compares the running version with the latest GitHub Release.
/// Tag names look like v0.2.0. The setup exe is an attached asset.
/// </summary>
public static class AppUpdateService
{
    public const string LatestReleaseUrl =
        "https://api.github.com/repos/chenmu0619/SpiritNest/releases/latest";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    public static async Task<AppUpdateResult> CheckAsync(string currentLabel, CancellationToken ct = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUrl);
            request.Headers.TryAddWithoutValidation("User-Agent", "SpiritPerch");
            request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
            using var response = await Http.SendAsync(request, ct).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return new AppUpdateResult(AppUpdateStatus.Failed, null, null, "还没有已发布的版本。");
            if (!response.IsSuccessStatusCode)
                return new AppUpdateResult(AppUpdateStatus.Failed, null, null, "检查更新失败。");

            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            var release = await JsonSerializer.DeserializeAsync<GithubRelease>(stream, JsonOptions, ct)
                .ConfigureAwait(false);
            var versionText = string.IsNullOrWhiteSpace(release?.TagName) ? release?.Name : release.TagName;
            if (release is null || release.Draft || release.Prerelease
                || !TryParseVersion(versionText, out var latest))
                return new AppUpdateResult(AppUpdateStatus.Failed, null, null, "更新信息无法识别。");

            if (!TryParseVersion(currentLabel, out var current) || Normalize(latest) <= Normalize(current))
                return new AppUpdateResult(AppUpdateStatus.UpToDate, versionText, null, null);

            var download = SetupUrl(release);
            var notes = Notes(release.Body, versionText);
            return new AppUpdateResult(AppUpdateStatus.Available, versionText, download, notes);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new AppUpdateResult(AppUpdateStatus.Failed, null, null, "检查更新超时。");
        }
        catch (Exception)
        {
            return new AppUpdateResult(AppUpdateStatus.Failed, null, null, "检查更新失败。请检查网络后再试。");
        }
    }

    public static bool TryParseVersion(string? label, out Version version)
    {
        version = new Version(0, 0);
        if (string.IsNullOrWhiteSpace(label))
            return false;
        var token = label.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        if (token.Length > 1 && (token[0] is 'v' or 'V'))
            token = token[1..];
        return Version.TryParse(token, out version!);
    }

    private static Version Normalize(Version version) =>
        new(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0));

    private static string? SetupUrl(GithubRelease release)
    {
        var assets = release.Assets ?? [];
        var setup = assets.FirstOrDefault(asset =>
            asset.Name?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true
            && asset.Name.Contains("Setup", StringComparison.OrdinalIgnoreCase));
        var exe = setup ?? assets.FirstOrDefault(asset =>
            asset.Name?.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) == true);
        return HttpsUrl(exe?.BrowserDownloadUrl) ?? HttpsUrl(release.HtmlUrl);
    }

    private static string? Notes(string? body, string? versionText)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;
        var text = body.Trim();
        if (text.Equals(versionText?.Trim(), StringComparison.OrdinalIgnoreCase))
            return null;
        if (TryParseVersion(text, out _))
            return null;
        return text;
    }

    private static string? HttpsUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return null;
        return uri.Scheme == Uri.UriSchemeHttps ? uri.AbsoluteUri : null;
    }

    private sealed class GithubRelease
    {
        public string? TagName { get; set; }
        public string? Name { get; set; }
        public string? Body { get; set; }
        public string? HtmlUrl { get; set; }
        public bool Draft { get; set; }
        public bool Prerelease { get; set; }
        public List<GithubAsset>? Assets { get; set; }
    }

    private sealed class GithubAsset
    {
        public string? Name { get; set; }
        public string? BrowserDownloadUrl { get; set; }
    }
}

public enum AppUpdateStatus
{
    UpToDate,
    Available,
    NotConfigured,
    Failed
}

public sealed record AppUpdateResult(
    AppUpdateStatus Status,
    string? LatestVersion,
    string? DownloadUrl,
    string? Detail);
