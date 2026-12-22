using System.ComponentModel;
using Swivurl.Core.Platform;

namespace Swivurl.Core.Tests;

public class SystemErrorsTests
{
    private const int AccessDenied = 5, DiskFull = 112;

    [Fact]
    public void A_failed_start_is_described_by_Windows() =>
        Assert.Equal(new Win32Exception(AccessDenied).Message, SystemErrors.Describe(new Win32Exception(AccessDenied, "ErrorStartingProcess, C:\\x.exe")));

    [Fact]
    public void A_file_error_is_described_by_Windows() =>
        Assert.Equal(new Win32Exception(DiskFull).Message, SystemErrors.Describe(new IOException("IO_DiskFull_Path", unchecked((int)0x80070000) | DiskFull)));

    [Fact]
    public void An_error_without_a_Windows_code_keeps_its_own_text() =>
        Assert.Equal("The installer is damaged.", SystemErrors.Describe(new InvalidDataException("The installer is damaged.")));
}
