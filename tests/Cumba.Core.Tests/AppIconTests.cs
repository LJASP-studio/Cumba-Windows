using Cumba.Core.Welcome;

namespace Cumba.Core.Tests;

public static class AppIconTests
{
    [Test]
    public static void TheLargestPngPictureIsFound()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
        byte[] bitmap = [40, 0, 0, 0, 9, 9, 9, 9];
        // An .ico with a 32-pixel bitmap and a 256-pixel PNG (width 0 means 256).
        var ico = new List<byte> { 0, 0, 1, 0, 2, 0 };
        ico.AddRange(Entry(32, bitmap.Length, 6 + 32));
        ico.AddRange(Entry(0, png.Length, 6 + 32 + bitmap.Length));
        ico.AddRange(bitmap);
        ico.AddRange(png);
        Expect.SequenceEqual(png, AppIcon.LargestPng([.. ico])!);
        Expect.Equal<byte[]?>(null, AppIcon.LargestPng([0, 0, 2, 0, 0, 0]));
        // An entry pointing past the end is skipped, not read.
        var broken = new List<byte> { 0, 0, 1, 0, 1, 0 };
        broken.AddRange(Entry(0, 100, 22));
        Expect.Equal<byte[]?>(null, AppIcon.LargestPng([.. broken]));
    }

    private static byte[] Entry(byte width, int size, int offset)
    {
        var entry = new byte[16];
        entry[0] = width;
        entry[1] = width;
        BitConverter.GetBytes(size).CopyTo(entry, 8);
        BitConverter.GetBytes(offset).CopyTo(entry, 12);
        return entry;
    }
}
