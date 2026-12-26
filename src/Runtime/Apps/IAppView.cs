using GlieseOS.Layout;

namespace GlieseOS.Runtime.Apps;

/// <summary>
/// What an app's code reaches of its own screen: the elements of its layout that have an id.
/// The app draws nothing: the system draws the layout, and the code changes what the elements
/// show.
/// </summary>
internal interface IAppView
{
    /// <summary>The element with that id in the layout, null when there is none.</summary>
    WatchElement? Find(string id);

    /// <summary>
    /// Leaves the app's screen for the one it was opened from, once the app's code has
    /// returned, and the app ends, as it does when Back leaves its main page.
    /// </summary>
    void Leave();
}
