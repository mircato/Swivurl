using System.Runtime.InteropServices;
using Swivurl.Core.Launching;
using Swivurl.Core.Models;

namespace Swivurl.Core.Tests;

public partial class CommandLineTests
{
    [Theory]
    [InlineData("simple")]
    [InlineData("has space")]
    [InlineData("has \"quote\"")]
    [InlineData(@"trailing\")]
    [InlineData(@"trailing space\ ")]
    [InlineData(@"C:\Program Files\x\")]
    [InlineData(@"a\\""b")]
    [InlineData("")]
    [InlineData("https://a.com/?q=\" --evil-switch \"")]
    public void Quote_round_trips_through_windows_parsing(string value)
    {
        string[] parsed = ParseArgs("prog.exe " + CommandLine.Quote(value));
        Assert.Equal(["prog.exe", value], parsed);
    }

    [Fact]
    public void A_link_with_quotes_cannot_inject_arguments_into_a_file_rule_app()
    {
        // The old FileRouter wrapped the URL in plain quotes, so this produced extra arguments.
        var rule = new FileRule { AppPath = @"C:\app.exe", ExtraArguments = "--open" };
        string url = "https://a.com/x.pdf?\" --exec calc \"";
        var cmd = LaunchCommandBuilder.ForFileRule(rule, url);
        Assert.Equal(["app.exe", "--open", url], ParseArgs("app.exe " + cmd.Arguments));
    }

    [Fact]
    public void Browser_command_has_profile_private_and_url_in_order()
    {
        var b = new BrowserEntry { Name = "Chrome", ExecutablePath = @"C:\x\chrome.exe", Profile = "Profile 1", ExtraArguments = "--new-window" };
        var cmd = LaunchCommandBuilder.ForBrowser(b, "https://a.com/?x=1", openPrivate: true);
        Assert.Equal(["chrome.exe", "--new-window", "--profile-directory=Profile 1", "--incognito", "https://a.com/?x=1"], ParseArgs("chrome.exe " + cmd.Arguments));
    }

    [Fact]
    public void An_unknown_browser_without_a_private_switch_is_never_opened_in_a_normal_window_instead()
    {
        var browser = new Models.BrowserEntry { Name = "Odd", ExecutablePath = @"C:\x\oddbrowser.exe" };
        Assert.Throws<PrivateWindowUnknownException>(() => LaunchCommandBuilder.ForBrowser(browser, "https://a.com/", openPrivate: true));
        browser.PrivateArgument = "--private";
        Assert.Contains("--private", LaunchCommandBuilder.ForBrowser(browser, "https://a.com/", openPrivate: true).Arguments);
    }

    [Theory]
    [InlineData(@"C:\x\msedge.exe", "--inprivate")]
    [InlineData(@"C:\x\firefox.exe", "-private-window")]
    [InlineData(@"C:\x\opera.exe", "--private")]
    [InlineData(@"C:\x\research.exe", null)] // not mistaken for Arc any more, and no guessed switch
    public void Private_switch_depends_on_browser(string exe, string? expected) =>
        Assert.Equal(expected, BrowserKind.DefaultPrivateArgument(exe));

    [Fact]
    public void Firefox_profile_uses_dash_P()
    {
        var b = new BrowserEntry { ExecutablePath = @"C:\x\firefox.exe", Profile = "work" };
        Assert.Equal(["firefox.exe", "-P", "work", "https://a.com/"], ParseArgs("firefox.exe " + LaunchCommandBuilder.ForBrowser(b, "https://a.com/", false).Arguments));
    }

    [Fact]
    public void User_supplied_profile_switch_is_not_duplicated()
    {
        var b = new BrowserEntry { ExecutablePath = @"C:\x\chrome.exe", Profile = "Default", ExtraArguments = "--profile-directory=Work" };
        Assert.DoesNotContain("Default", LaunchCommandBuilder.ForBrowser(b, "https://a.com/", false).Arguments);
    }

    [Theory]
    [InlineData("--utility-cmd-prefix=calc.exe")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("not a url")]
    public void Browsers_only_ever_receive_web_links(string value)
    {
        var b = new BrowserEntry { ExecutablePath = @"C:\x\chrome.exe" };
        Assert.Throws<ArgumentException>(() => LaunchCommandBuilder.ForBrowser(b, value, false));
    }

    [Theory]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData(@"C:\Windows\System32\calc.exe")]
    [InlineData(@"\\server\share\x.exe")]
    public void External_links_cannot_be_local_files(string value) =>
        Assert.Throws<ArgumentException>(() => LaunchCommandBuilder.ForExternal(value));

    [Fact]
    public void External_protocol_goes_through_the_shell() =>
        Assert.True(LaunchCommandBuilder.ForExternal("zoommtg://zoom.us/join?confno=1").UseShellExecute);

    private static string[] ParseArgs(string commandLine)
    {
        nint argv = CommandLineToArgvW(commandLine, out int count);
        try
        {
            var result = new string[count];
            for (int i = 0; i < count; i++)
                result[i] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size))!;
            return result;
        }
        finally
        {
            LocalFree(argv);
        }
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CommandLineToArgvW(string cmdLine, out int numArgs);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint mem);
}

public class ProtocolAssociationTests
{
    [Fact]
    public void Known_schemes_have_a_handler_and_made_up_ones_do_not()
    {
        Assert.True(Swivurl.Core.Platform.ProtocolAssociation.HasHandler("https"));
        Assert.False(Swivurl.Core.Platform.ProtocolAssociation.HasHandler("swivurl-test-nothing-handles-this"));
    }

    [Theory]
    [InlineData("https://example.com/")]
    [InlineData("http://example.com/")]
    [InlineData("ms-its:c:/x.chm::/a.htm")]
    [InlineData("mhtml:file://c:/x.mht")]
    public void Web_links_and_help_viewer_schemes_are_never_handed_to_windows(string value) =>
        Assert.Throws<ArgumentException>(() => LaunchCommandBuilder.ForExternal(value));
}
