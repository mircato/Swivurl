using System.Diagnostics;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Models;
using Swivurl.Core.Routing;
using Swivurl.Core.Storage;

namespace Swivurl.Core.Launching;

/// <summary>Carries out a <see cref="RoutePlan"/> (or the user's choice in the picker) and records it.</summary>
public sealed class RouteExecutor(Settings settings, HistoryStore history)
{
    /// <summary>Returns false when the plan needs the picker or launching failed.</summary>
    public bool TryExecute(RoutePlan plan, string? sourceApp)
    {
        try
        {
            switch (plan.Action)
            {
                case RouteAction.OpenInBrowser when plan.Browser is not null:
                    Start(LaunchCommandBuilder.ForBrowser(plan.Browser, plan.Url, plan.OpenPrivate));
                    Record(plan.Url, sourceApp, plan.Browser.Name, plan.Rule?.Name);
                    return true;

                case RouteAction.OpenWithApp when plan.FileRule is not null:
                    Start(LaunchCommandBuilder.ForFileRule(plan.FileRule, plan.Url));
                    Record(plan.Url, sourceApp, plan.FileRule.Name, plan.FileRule.Name);
                    return true;

                case RouteAction.OpenExternal:
                    if (!Uri.TryCreate(plan.Url, UriKind.Absolute, out var link) || !Platform.ProtocolAssociation.HasHandler(link.Scheme))
                    {
                        Log.Warn("No app is installed for this kind of link");
                        return false;
                    }
                    Start(LaunchCommandBuilder.ForExternal(plan.Url));
                    Record(plan.Url, sourceApp, "Windows", plan.Rewrite?.Name);
                    return true;

                default:
                    return false;
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException or IOException)
        {
            Log.Error($"Could not carry out {plan.Action}", ex);
            return false;
        }
    }

    /// <summary>Used by the picker once the user chooses.</summary>
    public void OpenInBrowser(BrowserEntry browser, string url, bool openPrivate, string? sourceApp)
    {
        Start(LaunchCommandBuilder.ForBrowser(browser, url, openPrivate));
        Record(url, sourceApp, browser.Name, ruleName: null);
    }

    public static void Start(LaunchCommand command)
    {
        var psi = new ProcessStartInfo
        {
            FileName = command.FileName,
            Arguments = command.Arguments,
            UseShellExecute = command.UseShellExecute,
        };
        if (!command.UseShellExecute && Path.GetDirectoryName(command.FileName) is { Length: > 0 } dir)
            psi.WorkingDirectory = dir;

        try
        {
            using var _ = Process.Start(psi);
        }
        catch (System.ComponentModel.Win32Exception ex) when (command.UseShellExecute)
        {
            // .NET puts the file name, here the whole link, in the message, and callers log it.
            throw new System.ComponentModel.Win32Exception(ex.NativeErrorCode);
        }
        // A shell-opened command's FileName is the link itself (zoommtg://...&pwd=...): log only its scheme.
        Log.Info(command.UseShellExecute
            ? $"Opened a {(Uri.TryCreate(command.FileName, UriKind.Absolute, out var u) ? u.Scheme : "?")}: link"
            : $"Started {Path.GetFileName(command.FileName)}");
    }

    private void Record(string url, string? sourceApp, string target, string? ruleName)
    {
        if (!settings.History.Enabled)
            return;
        history.Append(new HistoryEntry
        {
            Time = DateTimeOffset.Now,
            Url = url,
            SourceApp = sourceApp,
            Target = target,
            RuleName = ruleName,
        }, settings.History.MaxEntries);
    }
}
