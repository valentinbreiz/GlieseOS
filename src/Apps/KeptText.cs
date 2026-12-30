// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Apps;

/// <summary>
/// A text the system keeps for an app while it is closed: an app that ends loses its memory,
/// and finds the text when it starts again. It is the package's, so it goes with it, and is in
/// the kernel's memory, so it lasts until the device restarts.
/// </summary>
internal sealed class KeptText
{
    public string Text { get; set; } = string.Empty;
}
