using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Microsoft.Win32;

namespace Swivurl.Core.Platform;

/// <summary>
/// The name and logo Windows writes above Swivurl's notifications. Without this, Windows makes them up from
/// the program file the first time a notification is shown and never looks again: "Swivurl.App", with
/// whichever logo that version had.
/// </summary>
public static partial class NotificationIdentity
{
    public const string Id = "mircato.Swivurl";
    public const string KeyPath = @"Software\Classes\AppUserModelId\" + Id;

    /// <summary>Tells Windows the name and logo. Done at every start, so that an update's new logo is taken.</summary>
    public static void Register(RegistryKey root, string logoPath)
    {
        using var key = root.CreateSubKey(KeyPath);
        key.SetValue("DisplayName", "Swivurl");
        key.SetValue("IconUri", logoPath);
    }

    public static void Unregister(RegistryKey root) => root.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);

    /// <summary>
    /// Gives the identity to the window that owns the tray icon, and only to it: on the whole process it would
    /// also separate Swivurl's windows from a shortcut the user pinned to the taskbar.
    /// Call it before the icon is added.
    /// </summary>
    public static void ApplyTo(nint window)
    {
        Marshal.ThrowExceptionForHR(SHGetPropertyStoreForWindow(window, typeof(IPropertyStore).GUID, out var store));
        nint text = Marshal.StringToCoTaskMemUni(Id);
        try
        {
            var key = new PropertyKey { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 }; // PKEY_AppUserModel_ID
            var value = new PropVariant { Type = 31 /* VT_LPWSTR */, Pointer = text };
            Marshal.ThrowExceptionForHR(store.SetValue(key, value)); // the store keeps its own copy of the text
            Marshal.ThrowExceptionForHR(store.Commit());
        }
        finally
        {
            Marshal.FreeCoTaskMem(text);
        }
    }

    [LibraryImport("shell32.dll")]
    private static partial int SHGetPropertyStoreForWindow(nint window, in Guid iid, out IPropertyStore store);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct PropertyKey { public Guid Format; public uint Id; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PropVariant { public ushort Type, Reserved1, Reserved2, Reserved3; public nint Pointer, Rest; }

    [GeneratedComInterface]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    internal partial interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(in PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(in PropertyKey key, in PropVariant value);
        [PreserveSig] int Commit();
    }
}
