using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Swivurl.Core.Diagnostics;
using Swivurl.Core.Storage;

namespace Swivurl.Core.Ipc;

/// <summary>
/// One request per connection: the launcher writes a JSON line, the app replies with a single byte.
/// CurrentUserOnly restricts both ends to the same Windows user, so another account on the machine
/// cannot inject links or impersonate the app.
/// </summary>
public static partial class PipeChannel
{
    private const byte Ack = 0x06;

    public static string PipeName => PipeNameFor(Environment.GetEnvironmentVariable(AppPaths.DataDirOverrideVariable));

    /// <summary>A redirected data folder (tests, portable installs) gets its own pipe.</summary>
    public static string PipeNameFor(string? dataDirOverride)
    {
        string name = $"Swivurl.{Environment.UserName}.{System.Diagnostics.Process.GetCurrentProcess().SessionId}";
        if (!string.IsNullOrEmpty(dataDirOverride))
            name += "." + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(dataDirOverride)), 0, 6);
        return name;
    }

    /// <summary>Returns true only when the app confirmed it received the request.</summary>
    public static bool TrySend(LaunchRequest request, int timeoutMs = 400, string? pipeName = null)
    {
        pipeName ??= PipeName;

        // Connect(timeout) keeps polling until the timeout when no server exists. WaitNamedPipe tells
        // us right away (ERROR_FILE_NOT_FOUND), so the "app not running" case costs ~nothing.
        if (!WaitNamedPipeW($@"\\.\pipe\{pipeName}", (uint)timeoutMs) && Marshal.GetLastPInvokeError() == ErrorFileNotFound)
            return false;

        try
        {
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            client.Connect(timeoutMs);
            byte[] payload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request, SwivurlCompactJsonContext.Default.LaunchRequest) + "\n");
            client.Write(payload);
            client.Flush();

            using var cts = new CancellationTokenSource(timeoutMs * 3);
            var buffer = new byte[1];
            int read = client.ReadAsync(buffer, cts.Token).AsTask().GetAwaiter().GetResult();
            return read == 1 && buffer[0] == Ack;
        }
        catch (TimeoutException)
        {
            return false; // app not running
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or UnauthorizedAccessException)
        {
            Log.Warn($"Pipe send failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>Serves requests until cancelled. <paramref name="onRequest"/> runs on a background thread.</summary>
    public static async Task ServeAsync(Action<LaunchRequest> onRequest, CancellationToken token, string? pipeName = null)
    {
        pipeName ??= PipeName;
        while (!token.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(token);

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(2000);
                string? line = await ReadLineAsync(server, timeout.Token);
                if (line is null)
                    continue;

                var request = JsonSerializer.Deserialize(line, SwivurlCompactJsonContext.Default.LaunchRequest);
                if (request is null)
                    continue;

                await server.WriteAsync(new[] { Ack }, timeout.Token);
                await server.FlushAsync(timeout.Token);
                onRequest(request);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex) when (ex is IOException or JsonException or OperationCanceledException)
            {
                Log.Warn($"Pipe request dropped: {ex.Message}");
            }
        }
    }

    private const int ErrorFileNotFound = 2;

    [LibraryImport("kernel32.dll", EntryPoint = "WaitNamedPipeW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WaitNamedPipeW(string name, uint timeout);

    private static async Task<string?> ReadLineAsync(Stream stream, CancellationToken token)
    {
        var bytes = new List<byte>(512);
        var buffer = new byte[512];
        while (bytes.Count < 64 * 1024)
        {
            int n = await stream.ReadAsync(buffer, token);
            if (n == 0)
                break;
            for (int i = 0; i < n; i++)
            {
                if (buffer[i] == (byte)'\n')
                    return Encoding.UTF8.GetString(bytes.ToArray());
                bytes.Add(buffer[i]);
            }
        }
        return bytes.Count > 0 ? Encoding.UTF8.GetString(bytes.ToArray()) : null;
    }
}
