using System.Diagnostics;
using Swivurl.Core.Ipc;
using Swivurl.Core.Models;
using Swivurl.Core.Storage;

namespace Swivurl.Core.Tests;

/// <summary>
/// Runs the real Swivurl.exe launcher in a separate process with its data folder redirected to a temp
/// directory. A stub executable plays the browser and records the exact argv it received.
/// </summary>
// Starts processes that inherit this one's environment, which UpdateCheckerTests changes.
[Collection(ProcessEnvironment.Name)]
public sealed class LauncherEndToEndTests : IDisposable
{
    private readonly string _data = Directory.CreateTempSubdirectory("swivurl-e2e-").FullName;
    private readonly string _stubOut;
    private readonly BrowserEntry _stub;

    public LauncherEndToEndTests()
    {
        _stubOut = Path.Combine(_data, "stub-args.txt");
        // The stub is no browser Swivurl knows, so it says how it opens a private window, as a user would.
        _stub = new BrowserEntry { Id = "stub", Name = "Stub Browser", ExecutablePath = FindBuilt("tests/TestBrowserStub", "TestBrowserStub.exe"), PrivateArgument = "--incognito" };
    }

    public void Dispose()
    {
        try { Directory.Delete(_data, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Matching_rule_opens_the_browser_directly_with_exact_arguments()
    {
        SaveSettings(s => s.Rules.Add(new Rule { Name = "test", UrlPattern = "example.com", TargetBrowserId = "stub", OpenPrivate = true }));

        string url = "https://example.com/path?q=\"a b\" --evil&utm_source=x";
        Assert.Equal(0, RunLauncher(url));

        string[] received = WaitForStub();
        Assert.Equal(["--incognito", "https://example.com/path?q=\"a b\" --evil"], received);

        var entry = new HistoryStore(Path.Combine(_data, "history.jsonl")).Read().Single();
        Assert.Equal("Stub Browser", entry.Target);
        Assert.Equal("test", entry.RuleName);
    }

    [Fact]
    public async Task Without_a_rule_the_link_is_handed_to_the_running_app()
    {
        SaveSettings(s => s.FallbackBrowserId = "stub");
        var received = new TaskCompletionSource<LaunchRequest>();
        using var cts = new CancellationTokenSource();

        // Same server loop the app uses, on the pipe the launcher derives from the redirected data folder.
        string pipe = PipeChannel.PipeNameFor(_data);
        _ = Task.Run(() => PipeChannel.ServeAsync(r => received.TrySetResult(r), cts.Token, pipe), TestContext.Current.CancellationToken);
        await Task.Delay(200, TestContext.Current.CancellationToken); // let the server start listening

        Assert.Equal(0, RunLauncher("https://no-rule.example/x?fbclid=1"));

        var request = await received.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal("https://no-rule.example/x", request.Url);
        Assert.Equal("swivurl.core.tests", request.SourceApp); // this test process launched it
        Assert.False(File.Exists(_stubOut), "the browser must not open when the app takes the link");
        await cts.CancelAsync();
    }

    [Fact]
    public void When_the_app_is_not_running_the_fallback_browser_opens()
    {
        SaveSettings(s => s.FallbackBrowserId = "stub");
        Assert.Equal(0, RunLauncher("https://nobody-listening.example/"));
        Assert.Equal(["https://nobody-listening.example/"], WaitForStub());
    }

    [Fact]
    public async Task A_link_started_through_cmd_is_credited_to_the_app_behind_it()
    {
        var received = new TaskCompletionSource<LaunchRequest>();
        using var cts = new CancellationTokenSource();
        string pipe = PipeChannel.PipeNameFor(_data);
        _ = Task.Run(() => PipeChannel.ServeAsync(r => received.TrySetResult(r), cts.Token, pipe), TestContext.Current.CancellationToken);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        SaveSettings(_ => { });

        // Like an app that opens links with "cmd /c start": cmd is skipped, this test process is the source.
        var psi = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true };
        psi.ArgumentList.Add("/d");
        psi.ArgumentList.Add("/c");
        psi.ArgumentList.Add(FindBuilt("src/Swivurl.Launcher", "Swivurl.exe"));
        psi.ArgumentList.Add("https://via-cmd.example/");
        psi.Environment[AppPaths.DataDirOverrideVariable] = _data;
        psi.Environment["SWIVURL_NO_DIALOGS"] = "1";
        using (var p = Process.Start(psi)!)
            Assert.True(p.WaitForExit(15_000));

        var request = await received.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal("swivurl.core.tests", request.SourceApp);
        await cts.CancelAsync();
    }

    [Fact]
    public void A_rule_browser_that_fails_falls_back_to_another_browser()
    {
        SaveSettings(s =>
        {
            s.Browsers.Insert(0, new BrowserEntry { Id = "gone", Name = "Gone", ExecutablePath = Path.Combine(_data, "missing.exe") });
            s.FallbackBrowserId = "gone"; // the fallback is the same broken browser: it must not be tried twice
            s.Rules.Add(new Rule { Name = "to gone", UrlPattern = "example.com", TargetBrowserId = "gone" });
        });
        Assert.Equal(0, RunLauncher("https://example.com/"));
        Assert.Equal(["https://example.com/"], WaitForStub());
    }

    [Fact]
    public void A_rewrite_to_an_app_that_is_not_installed_opens_the_web_link_instead()
    {
        SaveSettings(s =>
        {
            s.RewriteRules.Add(new RewriteRule { Name = "to nowhere", Pattern = "^https://meet\\.example/(.*)$", Replacement = "swivurl-test-nothing-handles-this://$1" });
            s.Rules.Add(new Rule { Name = "meet", UrlPattern = "meet.example", TargetBrowserId = "stub" });
        });
        Assert.Equal(0, RunLauncher("https://meet.example/room?pwd=secret"));
        Assert.Equal(["https://meet.example/room?pwd=secret"], WaitForStub());
        Assert.DoesNotContain("secret", ReadLog());
    }

    [Fact]
    public void The_log_never_contains_the_link()
    {
        SaveSettings(s =>
        {
            s.Rules.Add(new Rule { Name = "test", UrlPattern = "example.com", TargetBrowserId = "stub" });
            s.History.Enabled = false;
        });
        Assert.Equal(0, RunLauncher("https://example.com/private/token-abc123?utm_source=x&key=sekrit"));
        WaitForStub();
        string log = ReadLog();
        Assert.DoesNotContain("token-abc123", log);
        Assert.DoesNotContain("sekrit", log);
    }

    [Fact]
    public async Task Links_sent_back_to_back_all_reach_the_app()
    {
        string pipe = PipeChannel.PipeNameFor(_data + "-burst");
        var received = new System.Collections.Concurrent.ConcurrentBag<string>();
        using var cts = new CancellationTokenSource();
        _ = Task.Run(() => PipeChannel.ServeAsync(r =>
        {
            Thread.Sleep(50); // the app is busy with each one for a moment
            received.Add(r.Url!);
            return true;
        }, cts.Token, pipe), TestContext.Current.CancellationToken);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        // Each sender gets its own thread, like separate launcher processes. TrySend blocks while it waits,
        // and 20 of them on the thread pool starved the pipe's own handlers on small CI machines.
        var sends = Enumerable.Range(0, 20)
            .Select(i => Task.Factory.StartNew(
                () => PipeChannel.TrySend(new LaunchRequest { Url = $"https://e.example/{i}" }, 2000, pipe),
                TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default))
            .ToArray();
        bool[] acked = await Task.WhenAll(sends);

        Assert.All(acked, Assert.True);
        Assert.Equal(20, received.Count);
        await cts.CancelAsync();
    }

    [Fact]
    public async Task A_request_the_app_does_not_accept_is_not_acknowledged()
    {
        string pipe = PipeChannel.PipeNameFor(_data + "-refuse");
        using var cts = new CancellationTokenSource();
        _ = Task.Run(() => PipeChannel.ServeAsync(_ => false, cts.Token, pipe), TestContext.Current.CancellationToken);
        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.False(PipeChannel.TrySend(new LaunchRequest { Url = "https://e.example/" }, 400, pipe));
        await cts.CancelAsync();
    }

    [Theory]
    [InlineData("--utility-cmd-prefix=calc.exe")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    public void Non_web_arguments_never_reach_a_browser(string evil)
    {
        SaveSettings(s =>
        {
            s.FallbackBrowserId = "stub";
            s.Rules.Add(new Rule { Name = "catch-all", TargetBrowserId = "stub" });
        });
        Assert.Equal(1, RunLauncher(evil));
        Thread.Sleep(300);
        Assert.False(File.Exists(_stubOut));
    }

    // ---- helpers ----

    private void SaveSettings(Action<Settings> configure)
    {
        var s = new Settings { Browsers = [_stub] };
        configure(s);
        new SettingsStore(Path.Combine(_data, "settings.json")).Save(s);
    }

    private int RunLauncher(string arg)
    {
        var psi = new ProcessStartInfo(FindBuilt("src/Swivurl.Launcher", "Swivurl.exe")) { UseShellExecute = false };
        psi.ArgumentList.Add(arg);
        psi.Environment[AppPaths.DataDirOverrideVariable] = _data;
        psi.Environment["SWIVURL_NO_DIALOGS"] = "1";
        psi.Environment["SWIVURL_STUB_OUT"] = _stubOut;
        using var p = Process.Start(psi)!;
        Assert.True(p.WaitForExit(15_000), "launcher did not exit");
        return p.ExitCode;
    }

    private string[] WaitForStub()
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < TimeSpan.FromSeconds(10))
        {
            try
            {
                if (File.Exists(_stubOut))
                    return File.ReadAllLines(_stubOut);
            }
            catch (IOException) { }
            Thread.Sleep(50);
        }
        Assert.Fail("The stub browser was never started.\n" + ReadLog());
        return [];
    }

    private string ReadLog()
    {
        string log = Path.Combine(_data, "logs", "swivurl.log");
        return File.Exists(log) ? File.ReadAllText(log) : "(no log)";
    }

    internal static string FindBuilt(string projectDir, string exeName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Swivurl.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);

        string bin = Path.Combine(dir.FullName, projectDir, "bin");
        char sep = Path.DirectorySeparatorChar;
        // The build of the same configuration as these tests (a stale Release copy must not be tested
        // after a Debug build), newest first; another configuration only if that one was never built.
        string configuration = AppContext.BaseDirectory.Contains($"{sep}Release{sep}") ? "Release" : "Debug";
        var exe = Directory.EnumerateFiles(bin, exeName, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}publish{sep}"))
            .OrderByDescending(f => f.Contains($"{sep}{configuration}{sep}"))
            .ThenByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
        Assert.True(exe is not null, $"{exeName} not built under {bin}");
        return exe;
    }
}
