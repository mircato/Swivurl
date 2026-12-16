using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Storage;

namespace Swivurl.Core.Updates;

/// <summary>A newer release that has a setup for this machine's architecture.</summary>
public sealed record UpdateInfo(Version Version, string PageUrl, string Notes, string SetupName, string DownloadUrl, long Size, string? Sha256);

/// <summary>
/// Looks for a newer release in a GitHub "latest release" feed and downloads its setup.
/// Only the feed and the setup file are fetched; nothing about the user is sent beyond the
/// request itself. The setup is then run with <c>--update</c>, which installs quietly and starts
/// Swivurl again.
/// </summary>
public sealed class UpdateChecker : IDisposable
{
    /// <summary>The project's latest GitHub release (drafts and pre-releases are never returned here).</summary>
    public const string DefaultFeed = "https://api.github.com/repos/mircato/Swivurl/releases/latest";

    /// <summary>Overrides the feed, for testing against a local server.</summary>
    public const string FeedVariable = "SWIVURL_UPDATE_FEED";

    public static string? FeedUrl =>
        Environment.GetEnvironmentVariable(FeedVariable) is { Length: > 0 } custom ? custom
        : DefaultFeed.Length > 0 ? DefaultFeed : null;

    public static bool IsAvailable => FeedUrl is not null;

    /// <summary>"x64" or "arm64": the suffix of the setup file this machine needs.</summary>
    public static string Architecture => RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "arm64" : "x64";

    private readonly HttpClient _http;
    private readonly Version _current;

    public UpdateChecker(Version current, HttpMessageHandler? handler = null)
    {
        _current = current;
        _http = new HttpClient(handler ?? new SocketsHttpHandler { UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(10) })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"Swivurl/{current}");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    /// <summary>The newer release, or null when this is the latest. Throws on network or feed errors.</summary>
    public async Task<UpdateInfo?> CheckAsync(CancellationToken cancellationToken = default)
    {
        string feed = FeedUrl ?? throw new InvalidOperationException("No update feed is configured.");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(30));
        using var response = await _http.GetAsync(feed, cts.Token).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null; // GitHub's answer while the repository has no release yet
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
        var release = await JsonSerializer.DeserializeAsync(body, UpdateJsonContext.Default.GitHubRelease, cts.Token).ConfigureAwait(false);
        if (release is null)
            return null;
        // An ARM64 machine takes the x64 setup (it runs emulated) until a release ships an ARM64 one.
        return Pick(release, _current, Architecture) ?? (Architecture == "x64" ? null : Pick(release, _current, "x64"));
    }

    /// <summary>Chooses the setup to install from a release, or null if it is not newer or has none for <paramref name="arch"/>.</summary>
    public static UpdateInfo? Pick(GitHubRelease release, Version current, string arch)
    {
        if (release.Draft || release.Prerelease || ParseVersion(release.TagName) is not { } version || version <= current)
            return null;

        string suffix = $"-{arch}.exe";
        var asset = release.Assets.FirstOrDefault(a =>
            a.Name.StartsWith("SwivurlSetup", StringComparison.OrdinalIgnoreCase) &&
            a.Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(a.BrowserDownloadUrl, UriKind.Absolute, out var uri) && IsAllowed(uri));
        if (asset is null)
            return null;

        string? sha = asset.Digest is { } d && d.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? d[7..] : null;
        return new UpdateInfo(version, release.HtmlUrl ?? "", release.Body ?? "", asset.Name, asset.BrowserDownloadUrl, asset.Size, sha);
    }

    /// <summary>"v2.1.0" or "2.1" → a version with unset parts as zero.</summary>
    public static Version? ParseVersion(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return null;
        string text = tag.Trim().TrimStart('v', 'V');
        int cut = text.IndexOfAny(['-', '+']);
        if (cut >= 0)
            text = text[..cut];
        if (!Version.TryParse(text.Contains('.') ? text : text + ".0", out var v))
            return null;
        return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
    }

    /// <summary>Setups come over https only; plain http is allowed for a local test server.</summary>
    private static bool IsAllowed(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);

    /// <summary>
    /// Downloads the setup into the local data folder and checks its size and, when the feed gives one,
    /// its SHA-256. Returns the file's path.
    /// </summary>
    public async Task<string> DownloadAsync(UpdateInfo update, IProgress<double>? progress = null, CancellationToken cancellationToken = default, string? directory = null)
    {
        string dir = directory ?? Path.Combine(AppPaths.LocalDir, "updates");
        Directory.CreateDirectory(dir);
        foreach (var old in Directory.EnumerateFiles(dir))
        {
            try { File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        string target = Path.Combine(dir, Path.GetFileName(update.SetupName));
        string partial = target + ".part";

        using var response = await _http.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        long total = response.Content.Headers.ContentLength ?? update.Size;

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long received = 0;
        await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        await using (var file = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                sha.AppendData(buffer, 0, read);
                received += read;
                if (total > 0)
                    progress?.Report((double)received / total);
            }
        }

        string actual = Convert.ToHexStringLower(sha.GetHashAndReset());
        if (update.Size > 0 && received != update.Size)
            throw Fail($"The download is incomplete ({received} of {update.Size} bytes).");
        if (update.Sha256 is { } expected && !expected.Equals(actual, StringComparison.OrdinalIgnoreCase))
            throw Fail("The download does not match the published checksum.");

        File.Move(partial, target, overwrite: true);
        Log.Info($"Downloaded update {update.Version} ({received} bytes, sha256 {actual})");
        return target;

        InvalidDataException Fail(string message)
        {
            try { File.Delete(partial); } catch (IOException) { }
            return new InvalidDataException(message);
        }
    }

    public void Dispose() => _http.Dispose();
}

/// <summary>The parts of GitHub's release JSON that updates use.</summary>
public sealed class GitHubRelease
{
    public string? TagName { get; set; }
    public string? HtmlUrl { get; set; }
    public string? Body { get; set; }
    public bool Draft { get; set; }
    public bool Prerelease { get; set; }
    public List<GitHubAsset> Assets { get; set; } = [];
}

public sealed class GitHubAsset
{
    public string Name { get; set; } = "";
    public string BrowserDownloadUrl { get; set; } = "";
    public long Size { get; set; }

    /// <summary>"sha256:…", present on assets uploaded since GitHub started publishing digests.</summary>
    public string? Digest { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(GitHubRelease))]
internal sealed partial class UpdateJsonContext : JsonSerializerContext;
