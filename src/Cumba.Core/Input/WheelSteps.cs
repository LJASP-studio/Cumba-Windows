namespace Cumba.Core.Input;

/// <summary>
/// Whole wheel notches out of wheel deltas. A mouse sends 120 a notch; a precision touchpad
/// sends many small deltas, which would otherwise each move a whole day or column. They add
/// up here first; a pause starts a new turn so a leftover doesn't carry over.
/// </summary>
public sealed class WheelSteps
{
    public const int Notch = 120;

    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(400);

    private int pending;
    private DateTimeOffset last = DateTimeOffset.MinValue;

    /// <summary>Notches completed by this delta, signed as the delta; usually 0 or ±1.</summary>
    public int Add(int delta, DateTimeOffset now)
    {
        if (now - last > Pause || now < last || Math.Sign(delta) != Math.Sign(pending))
        {
            pending = 0;
        }
        last = now;
        pending += delta;
        var steps = pending / Notch;
        pending -= steps * Notch;
        return steps;
    }
}
