using Cosmos.Kernel.System.Input;

namespace GlieseOS.Drivers.Touch;

/// <summary>
/// Puts Cosmos's pointer where a touchscreen says the finger is. The driver kit of Cosmos
/// 3.0.105 takes an absolute position from a driver and applies its buttons only: scaling it
/// to the screen is an open item of its mouse manager. Until a release does it, the position
/// is set here, before the button is reported, so that a press lands where the finger is.
/// </summary>
internal static class PointerPlacement
{
    private static int s_left;
    private static int s_top;
    private static int s_width;
    private static int s_height;

    /// <summary>Whether the kernel said where the panel is: its screen is up.</summary>
    public static bool HasPanel => s_width > 0;

    /// <summary>Says which part of the screen the touchscreen covers: the watch's panel.</summary>
    public static void UsePanel(int left, int top, int width, int height)
    {
        s_left = left;
        s_top = top;
        s_width = width;
        s_height = height;
    }

    /// <summary>Moves the pointer to a position of the touchscreen's own range.</summary>
    /// <param name="maxX">The largest X the touchscreen reports.</param>
    /// <param name="maxY">The largest Y it reports.</param>
    public static void Place(int x, int y, int maxX, int maxY)
    {
        if (!MouseManager.IsEnabled || maxX <= 0 || maxY <= 0)
        {
            return;
        }

        // Before the kernel said where the panel is, the touchscreen covers the whole screen.
        int width = s_width > 0 ? s_width : MouseManager.ScreenWidth;
        int height = s_height > 0 ? s_height : MouseManager.ScreenHeight;
        MouseManager.SetPosition(s_left + (x * (width - 1) / maxX), s_top + (y * (height - 1) / maxY));
    }
}
