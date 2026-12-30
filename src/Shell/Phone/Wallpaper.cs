// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.IO;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Graphics;

namespace GlieseOS.Shell.Phone;

/// <summary>
/// The picture behind the home screen: the sky around 51 Pegasi, the star the system is named
/// after. It is embedded in the kernel at the size of the phone's panel and sits centered on
/// the panel, so a component shows the part of it that lies under itself.
/// <para>
/// The picture is credited to ESO/Digitized Sky Survey 2, and its license asks for the credit
/// to be shown: the About app's screen has it (apps/About/About.xml).
/// </para>
/// </summary>
internal sealed class Wallpaper
{
    /// <summary>The picture's path among the files embedded in the kernel.</summary>
    private const string FileName = "51-pegasi.png";

    private readonly Image _image;

    /// <summary>Where the picture's left edge is on the panel.</summary>
    private readonly int _left;

    /// <summary>Where the picture's top edge is on the panel.</summary>
    private readonly int _top;

    private Wallpaper(Image image, int panelWidth, int panelHeight)
    {
        _image = image;
        _left = (panelWidth - image.Width) / 2;
        _top = (panelHeight - image.Height) / 2;
    }

    /// <summary>Reads the picture from the kernel's resources.</summary>
    /// <returns>
    /// The wallpaper, or null when the picture cannot be read: the home screen then keeps its
    /// plain background.
    /// </returns>
    public static Wallpaper? Load(int panelWidth, int panelHeight)
    {
        try
        {
            using Stream stream = EmbeddedFiles.Open(FileName);
            Png image = new(stream);

            Log.WriteString("[GlieseOS] wallpaper ");
            Log.WriteNumber(image.Width);
            Log.WriteString("x");
            Log.WriteNumber(image.Height);
            Log.WriteString("\n");

            return new Wallpaper(image, panelWidth, panelHeight);
        }
        catch (Exception ex)
        {
            Log.WriteString("[GlieseOS] wallpaper failed: ");
            Log.WriteString(ex.Message);
            Log.WriteString("\n");
            return null;
        }
    }

    /// <summary>Copies onto a component's canvas the part of the picture that lies under it.</summary>
    /// <param name="target">The canvas of the component.</param>
    /// <param name="panelX">Where the canvas's left edge is on the panel.</param>
    /// <param name="panelY">Where the canvas's top edge is on the panel.</param>
    public void DrawUnder(Canvas target, int panelX, int panelY)
    {
        // The picture is opaque: its rows are copied, nothing is blended.
        target.DrawArray(_image.RawData, _left - panelX, _top - panelY, _image.Width, _image.Height);
    }
}
