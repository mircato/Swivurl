using System.Text.Json;
using Microsoft.Win32;
using Swivurl.Core.Models;
using Swivurl.Core.Platform;
using Swivurl.Core.Storage;

namespace Swivurl.Core.Tests;

public sealed class StartupAndTransferTests : IDisposable
{
    // A throwaway key, so the real Run key is never touched.
    private readonly string _testKey = @"Software\SwivurlTests-" + Guid.NewGuid().ToString("N");

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_testKey, throwOnMissingSubKey: false);

    [Fact]
    public void Startup_entry_is_written_with_tray_flag_and_removed()
    {
        var reg = new StartupRegistration(Registry.CurrentUser, _testKey, _testKey + @"\Approved");
        const string app = @"C:\Apps\Swivurl\Swivurl.App.exe";

        Assert.False(reg.IsEnabled(app));
        reg.Set(true, app);
        Assert.True(reg.IsEnabled(app));
        using (var key = Registry.CurrentUser.OpenSubKey(_testKey))
            Assert.Equal($"\"{app}\" --tray", key!.GetValue(StartupRegistration.ValueName));

        Assert.False(reg.IsEnabled(@"D:\elsewhere\Swivurl.App.exe")); // a moved install counts as not enabled
        reg.Set(false, app);
        reg.Set(false, app); // idempotent
        Assert.False(reg.IsEnabled(app));
    }

    [Fact]
    public void Startup_turned_off_in_Task_Manager_is_seen_and_cleared_when_turned_on_again()
    {
        string approved = _testKey + @"\Approved";
        var reg = new StartupRegistration(Registry.CurrentUser, _testKey, approved);
        const string app = @"C:\Apps\Swivurl\Swivurl.App.exe";
        reg.Set(true, app);
        Assert.False(reg.IsDisabledByUser());

        using (var key = Registry.CurrentUser.CreateSubKey(approved))
            key.SetValue(StartupRegistration.ValueName, new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
        Assert.True(reg.IsDisabledByUser());

        reg.Set(true, app);
        Assert.False(reg.IsDisabledByUser());
    }

    [Fact]
    public void Exported_settings_import_back()
    {
        var s = new Settings();
        s.Rules.Add(new Rule { Name = "r", UrlPattern = "a.com" });
        var back = SettingsStore.ParseExported(SettingsStore.Serialize(s));
        Assert.Equal("a.com", back.Rules.Single().UrlPattern);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "schemaVersion": 999 }""")]
    public void Bad_or_future_files_are_rejected(string json) =>
        Assert.ThrowsAny<JsonException>(() => SettingsStore.ParseExported(json));
}
