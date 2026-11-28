namespace Cumba.Core.Notch;

/// <summary>
/// Follows a sideways two-finger swipe on the touchpad (wheel messages), so the tab pages can
/// move with the fingers, as on the Mac. Windows sends no begin or end for wheel scrolling,
/// so the window ends a gesture after a short quiet time and calls <see cref="End"/>. Mostly
/// vertical scrolling never counts.
/// </summary>
public sealed class TabSwipeTracker
{
    /// <summary>How far the fingers travel, in DIPs, before letting go moves to the next tab.</summary>
    public const double Threshold = 50;

    /// <summary>Movement before deciding whether the gesture is sideways or vertical.</summary>
    public const double Slop = 6;

    /// <summary>DIPs per wheel unit; one notch of a wheel (120) is 48 DIPs.</summary>
    public const double DipsPerWheelUnit = 0.4;

    private double travelX;
    private double travelY;
    private bool isVertical;

    public bool IsDragging { get; private set; }

    /// <summary>
    /// Adds a movement of the fingers, positive to the right and down. Returns how far they
    /// have moved sideways since the gesture began, once it counts as a sideways drag.
    /// </summary>
    public double? Move(double fingerDx, double fingerDy)
    {
        if (isVertical)
        {
            return null;
        }
        travelX += fingerDx;
        travelY += fingerDy;
        if (!IsDragging)
        {
            if (Math.Max(Math.Abs(travelX), Math.Abs(travelY)) < Slop)
            {
                return null;
            }
            if (Math.Abs(travelX) <= Math.Abs(travelY) * 1.5)
            {
                isVertical = true;
                return null;
            }
            IsDragging = true;
        }
        return travelX;
    }

    /// <summary>The gesture ended. Returns the sideways travel if it was a drag.</summary>
    public double? End()
    {
        var result = IsDragging ? travelX : (double?)null;
        travelX = 0;
        travelY = 0;
        IsDragging = false;
        isVertical = false;
        return result;
    }

    /// <summary>
    /// Where letting go leads: +1 for the next tab when the fingers moved left, -1 for the
    /// previous one, null to stay.
    /// </summary>
    public static int? Step(double travel)
    {
        if (Math.Abs(travel) < Threshold)
        {
            return null;
        }
        return travel < 0 ? 1 : -1;
    }

    /// <summary>
    /// Finger movement for a wheel message. A positive horizontal wheel delta scrolls the view
    /// right, which the fingers do by moving left; a positive vertical one scrolls up.
    /// </summary>
    public static (double Dx, double Dy) FingerDelta(int wheelDelta, bool isHorizontal) =>
        isHorizontal ? (-wheelDelta * DipsPerWheelUnit, 0) : (0, wheelDelta * DipsPerWheelUnit);
}
