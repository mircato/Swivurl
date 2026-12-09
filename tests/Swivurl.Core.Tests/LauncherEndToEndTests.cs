using System.Diagnostics;
using Swivurl.Core.Ipc;
using Swivurl.Core.Models;
using Swivurl.Core.Storage;

namespace Swivurl.Core.Tests;

/// <summary>
/// Runs the real Swivurl.exe launcher in a separate process with its data folder redirected to a temp
/// directory. A stub executable plays the browser and records the exact argv it received.
/// </summary>
public sealed class LauncherEndToEndTests : IDisposable
{
    private readonly string _data = Directory.CreateTempSubdirectory("swivurl-e2e-").FullName;
    private readonly string _stubOut;
    private readonly BrowserEntry _stub;

    public LauncherEndToEndTests()
    {
        _stubOut = Path.Combine(_data, "stub-args.txt");
        _stub = new BrowserEntry { Id = "stub", Name = "Stub Browser", ExecutablePath = FindBuilt("tests/TestBrowserStub", "TestBrowserStub.exe") };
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
        var exe = Directory.EnumerateFiles(bin, exeName, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}publish{Path.DirectorySeparatorChar}"))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
        Assert.True(exe is not null, $"{exeName} not built under {bin}");
        return exe;
    }
}
