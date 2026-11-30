using Cumba.Core.Mirror;
using Cumba.Shell;
using Microsoft.UI.Xaml.Controls;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace Cumba.Widgets.Mirror;

/// <summary>How turning the camera on went.</summary>
internal enum CameraOutcome
{
    Started,
    NoCamera,
    /// <summary>Windows' camera privacy setting is off for desktop apps (or for the device).</summary>
    Denied,
    Failed,
    /// <summary>Turned off again before it was ready.</summary>
    Cancelled,
}

/// <summary>
/// The camera preview, the way Microsoft shows it for WinUI 3: MediaCapture on the camera
/// facing the user, its frame source played by a MediaPlayer in a MediaPlayerElement. It asks
/// for shared, read-only access first, so a call that already uses the camera keeps it.
/// Stopping lets go of the camera off the UI thread, as that can block.
/// </summary>
internal sealed class CameraSession
{
    private const int AccessDenied = unchecked((int)0x80070005);

    private MediaCapture? capture;
    private MediaPlayer? player;
    private int generation;

    public async Task<CameraOutcome> StartAsync(MediaPlayerElement view)
    {
        Stop(view);
        var mine = ++generation;
        MediaCapture? next = null;
        try
        {
            var groups = await MediaFrameSourceGroup.FindAllAsync();
            var best = CameraChoice.Best(groups.SelectMany(g => g.SourceInfos.Select(i => new CameraSource(
                g.Id, i.Id, i.SourceKind == MediaFrameSourceKind.Color, StreamOf(i.MediaStreamType),
                i.DeviceInformation?.EnclosureLocation?.Panel == Windows.Devices.Enumeration.Panel.Front))));
            if (best is null)
            {
                return CameraOutcome.NoCamera;
            }
            var group = groups.First(g => g.Id == best.GroupId);
            next = await InitializeAsync(group);
            if (mine != generation)
            {
                Release(null, next);
                return CameraOutcome.Cancelled;
            }
            if (!next.FrameSources.TryGetValue(best.SourceId, out var source))
            {
                Release(null, next);
                return CameraOutcome.Failed;
            }
            var nextPlayer = new MediaPlayer
            {
                RealTimePlayback = true,
                AutoPlay = false,
                IsMuted = true,
                Source = MediaSource.CreateFromMediaFrameSource(source),
            };
            nextPlayer.MediaFailed += (_, e) => Log.Write($"mirror playback failed: {e.Error}");
            capture = next;
            player = nextPlayer;
            view.SetMediaPlayer(nextPlayer);
            nextPlayer.Play();
            Log.Write($"mirror started");
            return CameraOutcome.Started;
        }
        catch (Exception e) when (e is UnauthorizedAccessException || e.HResult == AccessDenied)
        {
            Release(null, next);
            Log.Write($"mirror denied by the camera privacy setting");
            return CameraOutcome.Denied;
        }
        catch (Exception e)
        {
            Release(null, next);
            Log.Write($"mirror failed: {e.GetType().Name} {e.HResult:X8}");
            return CameraOutcome.Failed;
        }
    }

    /// <summary>Stops the preview; the camera is let go off the UI thread.</summary>
    public void Stop(MediaPlayerElement view)
    {
        generation++;
        if (player is null && capture is null)
        {
            return;
        }
        view.SetMediaPlayer(null);
        Release(player, capture);
        player = null;
        capture = null;
        Log.Write($"mirror stopped");
    }

    /// <summary>Shared read-only access first; exclusive access when the camera offers only that.</summary>
    private static async Task<MediaCapture> InitializeAsync(MediaFrameSourceGroup group)
    {
        Exception? first = null;
        foreach (var sharing in new[] { MediaCaptureSharingMode.SharedReadOnly, MediaCaptureSharingMode.ExclusiveControl })
        {
            var next = new MediaCapture();
            try
            {
                await next.InitializeAsync(new MediaCaptureInitializationSettings
                {
                    SourceGroup = group,
                    SharingMode = sharing,
                    StreamingCaptureMode = StreamingCaptureMode.Video,
                    MemoryPreference = MediaCaptureMemoryPreference.Auto,
                });
                return next;
            }
            catch (Exception e) when (e is not UnauthorizedAccessException && e.HResult != AccessDenied)
            {
                first ??= e;
                Release(null, next);
            }
            catch
            {
                Release(null, next);
                throw;
            }
        }
        throw first ?? new InvalidOperationException("no camera mode");
    }

    private static CameraStream StreamOf(MediaStreamType type) => type switch
    {
        MediaStreamType.VideoPreview => CameraStream.Preview,
        MediaStreamType.VideoRecord => CameraStream.Record,
        _ => CameraStream.Other,
    };

    private static void Release(MediaPlayer? player, MediaCapture? capture)
    {
        if (player is null && capture is null)
        {
            return;
        }
        _ = Task.Run(() =>
        {
            try
            {
                player?.Pause();
                (player?.Source as IDisposable)?.Dispose();
                player?.Dispose();
                capture?.Dispose();
            }
            catch (Exception e)
            {
                Log.Write($"mirror release failed: {e.GetType().Name}");
            }
        });
    }
}
