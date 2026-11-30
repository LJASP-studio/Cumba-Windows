using Cumba.Core.Mirror;

namespace Cumba.Core.Tests;

public static class MirrorTests
{
    [Test]
    public static void TheFrontColorPreviewStreamWins()
    {
        CameraSource[] sources =
        [
            new("usb", "usb-record", IsColor: true, CameraStream.Record, IsFront: false),
            new("laptop", "laptop-ir", IsColor: false, CameraStream.Preview, IsFront: true),
            new("laptop", "laptop-record", IsColor: true, CameraStream.Record, IsFront: true),
            new("laptop", "laptop-preview", IsColor: true, CameraStream.Preview, IsFront: true),
        ];
        Expect.Equal("laptop-preview", CameraChoice.Best(sources)?.SourceId);
        Expect.Equal("usb-record", CameraChoice.Best(sources.Where(s => s.GroupId == "usb"))?.SourceId);
        Expect.Equal<CameraSource?>(null, CameraChoice.Best([new("x", "depth", false, CameraStream.Other, true)]));
    }
}
