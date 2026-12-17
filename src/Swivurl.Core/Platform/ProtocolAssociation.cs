using System.Runtime.InteropServices;

namespace Swivurl.Core.Platform;

/// <summary>
/// Whether some app handles a link scheme (zoommtg:, msteams:). Windows does not fail for a scheme nobody
/// handles: it asks the user to pick an app from the Store, so this has to be checked before opening one.
/// Packaged (Store) apps are included, which a look in HKEY_CLASSES_ROOT alone would miss.
/// </summary>
public static partial class ProtocolAssociation
{
    private const uint AssocfIsProtocol = 0x00001000;
    private const int AssocstrFriendlyAppName = 4;
    private const int ErrorNoAssociation = unchecked((int)0x80070483);

    public static bool HasHandler(string scheme)
    {
        if (string.IsNullOrWhiteSpace(scheme))
            return false;
        uint size = 0;
        int hr = AssocQueryStringW(AssocfIsProtocol, AssocstrFriendlyAppName, scheme, null, null, ref size);
        // S_FALSE (1) reports the size of an existing value. Any other failure than "no association" is
        // treated as handled, so an odd shell answer never blocks a link that would have worked.
        return hr is 0 or 1 || hr != ErrorNoAssociation;
    }

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int AssocQueryStringW(uint flags, int str, string assoc, string? extra, char[]? output, ref uint size);
}
