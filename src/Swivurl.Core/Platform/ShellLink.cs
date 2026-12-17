using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace Swivurl.Core.Platform;

/// <summary>Creates .lnk shortcuts through the shell's IShellLink (source-generated COM, works under Native AOT).</summary>
public static partial class ShellLink
{
    public static void Create(string linkPath, string targetPath, string? arguments = null, string? description = null, string? iconPath = null)
    {
        var clsid = new Guid("00021401-0000-0000-C000-000000000046"); // CLSID_ShellLink
        var iid = typeof(IShellLinkW).GUID;

        // Called from the installer's worker thread too, which may not have joined COM yet. S_OK and
        // S_FALSE must be balanced with CoUninitialize; RPC_E_CHANGED_MODE means the thread already has
        // another apartment, which works just as well.
        int init = CoInitializeEx(0, 0 /* COINIT_MULTITHREADED */);
        bool joined = init >= 0;
        try
        {
            CreateInitialized(clsid, iid, linkPath, targetPath, arguments, description, iconPath);
        }
        finally
        {
            if (joined)
                CoUninitialize();
        }
    }

    private static void CreateInitialized(Guid clsid, Guid iid, string linkPath, string targetPath, string? arguments, string? description, string? iconPath)
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(clsid, 0, 1 /* CLSCTX_INPROC_SERVER */, iid, out nint unknown));
        object? wrapper = null;
        try
        {
            var wrappers = new StrategyBasedComWrappers();
            wrapper = wrappers.GetOrCreateObjectForComInstance(unknown, CreateObjectFlags.UniqueInstance);
            var link = (IShellLinkW)wrapper;
            Marshal.ThrowExceptionForHR(link.SetPath(targetPath));
            Marshal.ThrowExceptionForHR(link.SetWorkingDirectory(Path.GetDirectoryName(targetPath)!));
            if (arguments is not null) Marshal.ThrowExceptionForHR(link.SetArguments(arguments));
            if (description is not null) Marshal.ThrowExceptionForHR(link.SetDescription(description));
            Marshal.ThrowExceptionForHR(link.SetIconLocation(iconPath ?? targetPath, 0));

            Directory.CreateDirectory(Path.GetDirectoryName(linkPath)!);
            var file = (IPersistFile)link;
            Marshal.ThrowExceptionForHR(file.Save(linkPath, true));
        }
        finally
        {
            // Released now, while this thread is still in COM: left to the finalizer, the release would
            // run on the GC's thread after Create has called CoUninitialize.
            (wrapper as ComObject)?.FinalRelease();
            Marshal.Release(unknown);
        }
    }

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint coInit);

    [LibraryImport("ole32.dll")]
    private static partial void CoUninitialize();

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);

    // Only the methods used are typed; the others keep their vtable slots.
    [GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    internal partial interface IShellLinkW
    {
        [PreserveSig] int GetPath(nint file, int max, nint findData, uint flags);
        [PreserveSig] int GetIDList(out nint list);
        [PreserveSig] int SetIDList(nint list);
        [PreserveSig] int GetDescription(nint name, int max);
        [PreserveSig] int SetDescription(string name);
        [PreserveSig] int GetWorkingDirectory(nint dir, int max);
        [PreserveSig] int SetWorkingDirectory(string dir);
        [PreserveSig] int GetArguments(nint args, int max);
        [PreserveSig] int SetArguments(string args);
        [PreserveSig] int GetHotkey(out ushort hotkey);
        [PreserveSig] int SetHotkey(ushort hotkey);
        [PreserveSig] int GetShowCmd(out int show);
        [PreserveSig] int SetShowCmd(int show);
        [PreserveSig] int GetIconLocation(nint path, int max, out int index);
        [PreserveSig] int SetIconLocation(string path, int index);
        [PreserveSig] int SetRelativePath(string path, uint reserved);
        [PreserveSig] int Resolve(nint hwnd, uint flags);
        [PreserveSig] int SetPath(string file);
    }

    [GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    internal partial interface IPersistFile
    {
        [PreserveSig] int GetClassID(out Guid clsid);
        [PreserveSig] int IsDirty();
        [PreserveSig] int Load(string file, uint mode);
        [PreserveSig] int Save(string file, [MarshalAs(UnmanagedType.Bool)] bool remember);
        [PreserveSig] int SaveCompleted(string file);
        [PreserveSig] int GetCurFile(out nint file);
    }
}
