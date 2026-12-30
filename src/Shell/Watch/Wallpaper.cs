using System;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;

namespace GlieseOS.Shell.Watch;

/// <summary>
/// The picture the face can show behind the time: GlieseOS's wallpaper, the sky around 51
/// Pegasi, cut and scaled to a watch's panel. It is embedded in the kernel at the size of the
/// larger watch's panel, 456x456, and sits in the middle of the panel.
/// <para>
/// The picture is credited to ESO/Digitized Sky Survey 2, and its license asks for the credit
/// to be shown: About's screen has it (Resources/Apps/About/About.xml).
/// </para>
/// </summary>
internal sealed class Wallpaper
{
    /// <summary>The picture's path among the files embedded in the kernel.</summary>
    private const string FileName = "51-pegasi-watch.png";

    private readonly Image _image;

    private Wallpaper(Image image)
    {
        _image = image;
    }

    /// <summary>Reads the picture from the kernel's resources.</summary>
    /// <returns>The wallpaper, or null when the picture cannot be read: the face then stays black.</returns>
    public static Wallpaper? Load()
    {
        try
        {
            Png image = new(EmbeddedFiles.ReadBytes(FileName));
            Log.WriteString($"[GlieseOS] wallpaper {image.Width}x{image.Height}\n");
            return new Wallpaper(image);
        }
        catch (Exception ex)
        {
            Log.WriteString($"[GlieseOS] wallpaper failed: {ex.Message}\n");
            return null;
        }
    }

    /// <summary>Copies the picture onto a canvas, its middle on the canvas's.</summary>
    public void Draw(Canvas target)
    {
        // The picture is opaque: its rows are copied, nothing is blended.
        target.DrawArray(_image.RawData, (target.Width - _image.Width) / 2, (target.Height - _image.Height) / 2, _image.Width, _image.Height);
    }
}
