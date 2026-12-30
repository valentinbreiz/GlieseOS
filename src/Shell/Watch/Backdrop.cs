using System.Drawing;
using Aura.UI.Components;
using Aura.UI.Drawing;

namespace GlieseOS.Shell.Watch;

/// <summary>
/// What is around the watch's panel on a screen larger than it, a virtual machine's for one:
/// black, and a line where the watch's glass ends. The watch itself has no such screen, and
/// no backdrop.
/// </summary>
internal sealed class Backdrop : Component
{
    private const int LineGap = 1;
    private const int LineThickness = 2;

    private static readonly Color s_line = Color.FromArgb(0xFF, 0x26, 0x33, 0x52);

    private readonly int _centerX;
    private readonly int _centerY;
    private readonly int _radius;

    /// <param name="centerX">The middle of the watch's panel on the screen.</param>
    /// <param name="radius">Half the panel's width.</param>
    public Backdrop(int width, int height, int centerX, int centerY, int radius) : base(0, 0, width, height)
    {
        _centerX = centerX;
        _centerY = centerY;
        _radius = radius;
    }

    /// <summary>The backdrop looks the same under the pointer.</summary>
    public override void Update()
    {
    }

    public override void Draw()
    {
        Clear(Color.Black);
        SoftShapes.DrawRing(GetBuffer(), _centerX, _centerY, _radius + LineGap + LineThickness, LineThickness, s_line);
    }
}
