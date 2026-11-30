using System.Buffers.Binary;
using System.Security.Principal;
using System.Text;

namespace Cumba.Agents;

/// <summary>
/// How a hook process talks to the running app: a named pipe only this user account can open
/// (PipeOptions.CurrentUserOnly on both ends), named after the account's SID so other
/// signed-in users never share it. Each side sends length-prefixed frames: the hook sends a
/// small JSON header and the event's body, the app answers with the body to print.
/// </summary>
internal static class HookPipe
{
    public const int MaxHeader = 4096;

    /// <summary>The Mac's limit; real payloads are a few kilobytes.</summary>
    public const int MaxBody = 1_000_000;

    public static string Name { get; } = "LJASP.Cumba.Hooks." + (WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName);

    public static async Task WriteFrameAsync(Stream stream, byte[] bytes, CancellationToken cancel)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
        await stream.WriteAsync(length, cancel);
        await stream.WriteAsync(bytes, cancel);
        await stream.FlushAsync(cancel);
    }

    /// <summary>Reads one frame; null when the other side closed or the frame is too big.</summary>
    public static async Task<byte[]?> ReadFrameAsync(Stream stream, int max, CancellationToken cancel)
    {
        var length = new byte[4];
        if (!await ReadExactlyAsync(stream, length, cancel))
        {
            return null;
        }
        var count = BinaryPrimitives.ReadInt32LittleEndian(length);
        if (count < 0 || count > max)
        {
            return null;
        }
        var bytes = new byte[count];
        return await ReadExactlyAsync(stream, bytes, cancel) ? bytes : null;
    }

    private static async Task<bool> ReadExactlyAsync(Stream stream, byte[] buffer, CancellationToken cancel)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read), cancel);
            if (n == 0)
            {
                return false;
            }
            read += n;
        }
        return true;
    }

    public static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);
}
