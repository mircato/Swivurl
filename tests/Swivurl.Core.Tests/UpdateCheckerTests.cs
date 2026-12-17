using System.Net;
using System.Security.Cryptography;
using Swivurl.Core.Updates;

namespace Swivurl.Core.Tests;

// Sets a process-wide environment variable: no other test (or launcher it starts) may run meanwhile.
[Collection(ProcessEnvironment.Name)]
public class UpdateCheckerTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    private static readonly Version Current = new(2, 0, 0);

    private static GitHubRelease Release(string tag, params string[] assets) => new()
    {
        TagName = tag,
        HtmlUrl = "https://github.com/o/r/releases/tag/" + tag,
        Assets = [.. assets.Select(a => new GitHubAsset { Name = a, BrowserDownloadUrl = "https://github.com/o/r/releases/download/" + tag + "/" + a, Size = 10, Digest = "sha256:" + new string('a', 64) })],
    };

    [Theory]
    [InlineData("v2.1.0", "2.1.0")]
    [InlineData("2.1", "2.1.0")]
    [InlineData("V3", "3.0.0")]
    [InlineData("v2.1.0-beta.1", "2.1.0")]
    [InlineData("release", null)]
    [InlineData("", null)]
    public void Tags_parse_to_versions(string tag, string? expected) =>
        Assert.Equal(expected is null ? null : Version.Parse(expected), UpdateChecker.ParseVersion(tag));

    [Fact]
    public void A_newer_release_picks_the_setup_for_the_architecture()
    {
        var release = Release("v2.1.0", "SwivurlSetup-2.1.0-arm64.exe", "SwivurlSetup-2.1.0-x64.exe", "notes.txt");
        var x64 = UpdateChecker.Pick(release, Current, "x64");
        var arm = UpdateChecker.Pick(release, Current, "arm64");
        Assert.Equal("SwivurlSetup-2.1.0-x64.exe", x64!.SetupName);
        Assert.Equal(new Version(2, 1, 0), x64.Version);
        Assert.Equal("SwivurlSetup-2.1.0-arm64.exe", arm!.SetupName);
    }

    [Fact]
    public void Same_older_draft_and_prerelease_versions_are_not_offered()
    {
        Assert.Null(UpdateChecker.Pick(Release("v2.0.0", "SwivurlSetup-2.0.0-x64.exe"), Current, "x64"));
        Assert.Null(UpdateChecker.Pick(Release("v1.9.0", "SwivurlSetup-1.9.0-x64.exe"), Current, "x64"));
        var draft = Release("v2.1.0", "SwivurlSetup-2.1.0-x64.exe"); draft.Draft = true;
        var pre = Release("v2.1.0", "SwivurlSetup-2.1.0-x64.exe"); pre.Prerelease = true;
        Assert.Null(UpdateChecker.Pick(draft, Current, "x64"));
        Assert.Null(UpdateChecker.Pick(pre, Current, "x64"));
    }

    [Fact]
    public void A_release_without_a_setup_or_with_a_plain_http_link_is_not_offered()
    {
        Assert.Null(UpdateChecker.Pick(Release("v2.1.0", "SwivurlSetup-2.1.0-arm64.exe"), Current, "x64"));
        var http = Release("v2.1.0", "SwivurlSetup-2.1.0-x64.exe");
        http.Assets[0].BrowserDownloadUrl = "http://example.com/SwivurlSetup-2.1.0-x64.exe";
        Assert.Null(UpdateChecker.Pick(http, Current, "x64"));
    }

    [Fact]
    public void The_digest_becomes_the_expected_checksum()
    {
        var release = Release("v2.1.0", "SwivurlSetup-2.1.0-x64.exe");
        string sha = string.Concat(Enumerable.Repeat("ABC1", 16));
        release.Assets[0].Digest = "sha256:" + sha;
        Assert.Equal(sha, UpdateChecker.Pick(release, Current, "x64")!.Sha256);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("sha256:abc")]
    [InlineData("md5:0123456789abcdef0123456789abcdef")]
    public void A_setup_without_a_usable_checksum_is_never_offered(string? digest)
    {
        var release = Release("v2.1.0", "SwivurlSetup-2.1.0-x64.exe");
        release.Assets[0].Digest = digest;
        Assert.Null(UpdateChecker.Pick(release, Current, "x64"));
    }

    [Fact]
    public async Task The_feed_is_read_from_GitHub_json()
    {
        const string json = """
            {"tag_name":"v2.2.0","html_url":"https://github.com/o/r/releases/tag/v2.2.0","body":"Fixes","draft":false,"prerelease":false,
             "assets":[{"name":"SwivurlSetup-2.2.0-x64.exe","browser_download_url":"https://github.com/o/r/releases/download/v2.2.0/SwivurlSetup-2.2.0-x64.exe","size":123,"digest":"sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"},
                       {"name":"SwivurlSetup-2.2.0-arm64.exe","browser_download_url":"https://github.com/o/r/releases/download/v2.2.0/SwivurlSetup-2.2.0-arm64.exe","size":124,"digest":"sha256:bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"}]}
            """;
        Environment.SetEnvironmentVariable(UpdateChecker.FeedVariable, "https://api.github.com/repos/o/r/releases/latest");
        try
        {
            using var checker = new UpdateChecker(Current, new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) }));
            var update = await checker.CheckAsync(TestContext.Current.CancellationToken);
            Assert.NotNull(update);
            Assert.Equal(new Version(2, 2, 0), update.Version);
            Assert.Equal("Fixes", update.Notes);
            Assert.Equal(UpdateChecker.Architecture == "arm64" ? 124 : 123, update.Size);
        }
        finally
        {
            Environment.SetEnvironmentVariable(UpdateChecker.FeedVariable, null);
        }
    }

    [Fact]
    public async Task An_unchanged_feed_is_answered_from_the_kept_copy()
    {
        const string json = """
            {"tag_name":"v2.2.0","assets":[
              {"name":"SwivurlSetup-2.2.0-x64.exe","browser_download_url":"https://github.com/o/r/releases/download/v2.2.0/SwivurlSetup-2.2.0-x64.exe","size":123,"digest":"sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"},
              {"name":"SwivurlSetup-2.2.0-arm64.exe","browser_download_url":"https://github.com/o/r/releases/download/v2.2.0/SwivurlSetup-2.2.0-arm64.exe","size":124,"digest":"sha256:bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"}]}
            """;
        string dir = Path.Combine(Path.GetTempPath(), "swivurl-feed-" + Guid.NewGuid().ToString("N"));
        string cache = Path.Combine(dir, "update-feed.json");
        var asked = new List<string?>();
        HttpResponseMessage Respond(HttpRequestMessage request)
        {
            string? sent = request.Headers.IfNoneMatch.FirstOrDefault()?.ToString();
            asked.Add(sent);
            if (sent == "\"v1\"")
                return new HttpResponseMessage(HttpStatusCode.NotModified);
            var ok = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) };
            ok.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"v1\"");
            return ok;
        }

        Environment.SetEnvironmentVariable(UpdateChecker.FeedVariable, "https://api.github.com/repos/o/r/releases/latest");
        try
        {
            using var checker = new UpdateChecker(Current, new FakeHandler(Respond)) { FeedCachePath = cache };
            var first = await checker.CheckAsync(TestContext.Current.CancellationToken);
            var second = await checker.CheckAsync(TestContext.Current.CancellationToken);
            Assert.Equal([null, "\"v1\""], asked);
            Assert.NotNull(first);
            Assert.NotNull(second);
            Assert.Equal(first.Version, second.Version);
            Assert.Equal(first.DownloadUrl, second.DownloadUrl);
        }
        finally
        {
            Environment.SetEnvironmentVariable(UpdateChecker.FeedVariable, null);
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task A_kept_copy_from_another_feed_is_not_used()
    {
        string dir = Path.Combine(Path.GetTempPath(), "swivurl-feed-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string cache = Path.Combine(dir, "update-feed.json");
        File.WriteAllText(cache, """{"feed":"https://other.example/latest","e_tag":"\"v1\"","body":"{}"}""");
        string? sent = "unset";
        Environment.SetEnvironmentVariable(UpdateChecker.FeedVariable, "https://api.github.com/repos/o/r/releases/latest");
        try
        {
            using var checker = new UpdateChecker(Current, new FakeHandler(r =>
            {
                sent = r.Headers.IfNoneMatch.FirstOrDefault()?.ToString();
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            })) { FeedCachePath = cache };
            await checker.CheckAsync(TestContext.Current.CancellationToken);
            Assert.Null(sent);
        }
        finally
        {
            Environment.SetEnvironmentVariable(UpdateChecker.FeedVariable, null);
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task No_release_yet_means_up_to_date()
    {
        Environment.SetEnvironmentVariable(UpdateChecker.FeedVariable, "https://api.github.com/repos/o/r/releases/latest");
        try
        {
            using var checker = new UpdateChecker(Current, new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
            Assert.Null(await checker.CheckAsync(TestContext.Current.CancellationToken));
        }
        finally
        {
            Environment.SetEnvironmentVariable(UpdateChecker.FeedVariable, null);
        }
    }

    [Fact]
    public async Task A_download_is_kept_only_when_size_and_checksum_match()
    {
        byte[] payload = [1, 2, 3, 4, 5];
        string sha = Convert.ToHexStringLower(SHA256.HashData(payload));
        string dir = Path.Combine(Path.GetTempPath(), "swivurl-update-test-" + Guid.NewGuid().ToString("N"));
        using var checker = new UpdateChecker(Current, new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) }));
        var ct = TestContext.Current.CancellationToken;
        try
        {
            var good = new UpdateInfo(new Version(2, 1, 0), "", "", "SwivurlSetup-2.1.0-x64.exe", "https://h/s.exe", payload.Length, sha);
            string path = await checker.DownloadAsync(good, null, ct, dir);
            Assert.Equal(payload, File.ReadAllBytes(path));

            var badHash = good with { Sha256 = new string('0', 64) };
            await Assert.ThrowsAsync<InvalidDataException>(() => checker.DownloadAsync(badHash, null, ct, dir));
            var badSize = good with { Size = 99 };
            await Assert.ThrowsAsync<InvalidDataException>(() => checker.DownloadAsync(badSize, null, ct, dir));
            var noChecksum = good with { Sha256 = null };
            await Assert.ThrowsAsync<InvalidDataException>(() => checker.DownloadAsync(noChecksum, null, ct, dir));
            Assert.Empty(Directory.GetFiles(dir)); // the failed attempts left nothing, and the earlier file was replaced
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task A_download_larger_than_published_is_stopped()
    {
        byte[] payload = new byte[200_000];
        string dir = Path.Combine(Path.GetTempPath(), "swivurl-update-test-" + Guid.NewGuid().ToString("N"));
        using var checker = new UpdateChecker(Current, new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) }));
        try
        {
            var update = new UpdateInfo(new Version(2, 1, 0), "", "", "SwivurlSetup-2.1.0-x64.exe", "https://h/s.exe", 1000, new string('a', 64));
            var ex = await Assert.ThrowsAsync<InvalidDataException>(() => checker.DownloadAsync(update, null, TestContext.Current.CancellationToken, dir));
            Assert.Contains("larger", ex.Message);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private sealed class StalledStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task A_stalled_download_gives_up()
    {
        string dir = Path.Combine(Path.GetTempPath(), "swivurl-update-test-" + Guid.NewGuid().ToString("N"));
        using var checker = new UpdateChecker(Current, new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StalledStream()) }))
        {
            StallTimeout = TimeSpan.FromMilliseconds(300),
        };
        try
        {
            var update = new UpdateInfo(new Version(2, 1, 0), "", "", "SwivurlSetup-2.1.0-x64.exe", "https://h/s.exe", 1000, new string('a', 64));
            var ex = await Assert.ThrowsAsync<InvalidDataException>(() => checker.DownloadAsync(update, null, TestContext.Current.CancellationToken, dir));
            Assert.Contains("stopped responding", ex.Message);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
