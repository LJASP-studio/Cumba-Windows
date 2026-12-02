using System.Buffers.Binary;

namespace Cumba.Core.Welcome;

/// <summary>Pictures inside an .ico file, for showing the app icon larger than Windows' own sizes.</summary>
public static class AppIcon
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The widest picture stored as PNG (Windows keeps the 256-pixel one so); null when there's none.</summary>
    public static byte[]? LargestPng(byte[] ico)
    {
        if (ico.Length < 6 || BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(2)) != 1)
        {
            return null;
        }
        var count = BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(4));
        byte[]? best = null;
        var bestWidth = 0;
        for (var i = 0; i < count; i++)
        {
            var entry = 6 + 16 * i;
            if (entry + 16 > ico.Length)
            {
                break;
            }
            var width = ico[entry] == 0 ? 256 : ico[entry];
            var size = BinaryPrimitives.ReadUInt32LittleEndian(ico.AsSpan(entry + 8));
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(ico.AsSpan(entry + 12));
            if (offset + (ulong)size > (ulong)ico.Length || size < 8 || width <= bestWidth)
            {
                continue;
            }
            var data = ico.AsSpan((int)offset, (int)size);
            if (data[..8].SequenceEqual(PngSignature))
            {
                best = data.ToArray();
                bestWidth = width;
            }
        }
        return best;
    }
}
