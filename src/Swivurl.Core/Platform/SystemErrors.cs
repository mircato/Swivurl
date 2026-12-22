using System.ComponentModel;

namespace Swivurl.Core.Platform;

/// <summary>
/// What went wrong, in Windows' own words and language. The launcher and the setup are built without .NET's
/// message texts (smaller files), so there an exception's Message is only a name such as
/// "ErrorStartingProcess, C:\…" when the text is .NET's.
/// </summary>
public static class SystemErrors
{
    private const int Win32Facility = unchecked((int)0x80070000);

    public static string Describe(Exception ex)
    {
        int code = ex switch
        {
            Win32Exception w => w.NativeErrorCode,
            _ when (ex.HResult & 0xFFFF0000) == (Win32Facility & 0xFFFF0000) => ex.HResult & 0xFFFF,
            _ => 0,
        };
        return code == 0 ? ex.Message : new Win32Exception(code).Message;
    }
}
