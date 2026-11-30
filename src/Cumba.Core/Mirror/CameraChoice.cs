namespace Cumba.Core.Mirror;

/// <summary>What a camera stream is for, as Windows describes it.</summary>
public enum CameraStream
{
    Preview,
    Record,
    Other,
}

/// <summary>One video stream a camera offers.</summary>
/// <param name="IsFront">On the screen's side of the device, facing the user.</param>
public sealed record CameraSource(string GroupId, string SourceId, bool IsColor, CameraStream Stream, bool IsFront);

/// <summary>
/// Which stream the mirror shows: a color stream (not depth or infrared), the camera facing
/// the user first, and a camera's preview stream before its record stream.
/// </summary>
public static class CameraChoice
{
    public static CameraSource? Best(IEnumerable<CameraSource> sources) =>
        sources
            .Where(s => s.IsColor && s.Stream != CameraStream.Other)
            .OrderByDescending(s => s.IsFront)
            .ThenBy(s => s.Stream == CameraStream.Preview ? 0 : 1)
            .FirstOrDefault();
}
