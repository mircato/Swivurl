using System.Runtime.InteropServices;

namespace Swivurl.Core.Platform;

internal static partial class NativeMethods
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct PROCESS_BASIC_INFORMATION
    {
        public nint ExitStatus;
        public nint PebBaseAddress;
        public nint AffinityMask;
        public nint BasePriority;
        public nint UniqueProcessId;
        public nint InheritedFromUniqueProcessId;
    }

    [LibraryImport("ntdll.dll")]
    internal static partial int NtQueryInformationProcess(nint processHandle, int processInformationClass,
        out PROCESS_BASIC_INFORMATION processInformation, int processInformationLength, out int returnLength);

    [LibraryImport("user32.dll")]
    internal static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    internal static partial uint GetWindowThreadProcessId(nint hWnd, out uint processId);

    [LibraryImport("shell32.dll")]
    internal static partial void SHChangeNotify(int wEventId, uint uFlags, nint dwItem1, nint dwItem2);

    internal const int SHCNE_ASSOCCHANGED = 0x08000000;
    internal const uint SHCNF_IDLIST = 0x0000;
}
