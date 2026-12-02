using Cumba.Core.Welcome;

namespace Cumba.Core.Tests;

public static class RunPlaceTests
{
    private const string Temp = @"C:\Users\ada\AppData\Local\Temp\";

    [Test]
    public static void ACopyFromInsideAZipIsNoticed()
    {
        Expect.True(RunPlace.IsInsideZip(@"C:\Users\ada\AppData\Local\Temp\Temp1_Cumba-0.4.0-x64.zip\Cumba\", Temp));
        Expect.True(RunPlace.IsInsideZip(@"c:\users\ada\appdata\local\temp\Temp2_cumba.ZIP\Cumba", Temp));
        Expect.True(RunPlace.IsInsideZip(@"C:\Users\ada\AppData\Local\Temp\7zO4A1C2B3D\Cumba\", Temp));
        Expect.True(RunPlace.IsInsideZip(@"C:\Users\ada\AppData\Local\Temp\Rar$EXa1234.5678\Cumba\", Temp));
    }

    [Test]
    public static void AnExtractedFolderIsFine()
    {
        Expect.False(RunPlace.IsInsideZip(@"C:\Users\ada\Downloads\Cumba-0.4.0-x64\Cumba\", Temp));
        // A folder merely named like a zip outside Temp, and Temp's own build folders.
        Expect.False(RunPlace.IsInsideZip(@"C:\Users\ada\Desktop\Cumba.zip\Cumba\", Temp));
        Expect.False(RunPlace.IsInsideZip(@"C:\Users\ada\AppData\Local\Temp\build\Cumba\", Temp));
        Expect.False(RunPlace.IsInsideZip(@"C:\Users\ada\AppData\Local\TempOther\Temp1_Cumba.zip\", Temp));
        Expect.False(RunPlace.IsInsideZip(@"C:\Cumba\", ""));
    }
}
