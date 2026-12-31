namespace GlieseOS.Shell;

/// <summary>
/// The device's main button, a watch's crown or a phone's power key, told apart by how long it
/// is down: a click is known once it is let go, and a hold as soon as it lasted. A button that
/// is held is not a click as well.
/// </summary>
internal sealed class MainButton
{
    /// <summary>How long the button is down for it to be held.</summary>
    public const long HoldMilliseconds = 800;

    // One that is down as the kernel starts was pressed for the firmware: it counts once it was let go.
    private bool _isTaken = true;
    private bool _wasDown;
    private long _since;

    /// <summary>True for the one pass the button was let go in, when it was not held.</summary>
    public bool IsClicked { get; private set; }

    /// <summary>True for the one pass in which the button, still down, becomes held.</summary>
    public bool IsHeld { get; private set; }

    /// <summary>Takes the button as it is now. Call it once a pass.</summary>
    /// <param name="milliseconds">The time, on a clock that only goes forward.</param>
    public void Update(bool isDown, long milliseconds)
    {
        IsClicked = !isDown && _wasDown && !_isTaken;
        if (isDown && !_wasDown)
        {
            _since = milliseconds;
        }

        IsHeld = isDown && !_isTaken && milliseconds - _since >= HoldMilliseconds;
        _isTaken = isDown && (_isTaken || IsHeld);
        _wasDown = isDown;
    }
}
