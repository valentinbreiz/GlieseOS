namespace GlieseOS.Shell.Watch;

/// <summary>
/// The code of an app of the watch's own, a class of the kernel, where an app of the Store has a
/// WebAssembly module. About and Settings stand in for the modules GlieseOS has for them
/// (apps/&lt;Name&gt;/Program.cs there), since they are about the watch; Clock is the watch's.
/// </summary>
internal interface IWatchApp
{
    /// <summary>What the system calls once, when the app is loaded: the code fills its screen and names what answers its events.</summary>
    void Start(AppHost app);
}
