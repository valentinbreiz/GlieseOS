namespace GlieseOS.Apps;

/// <summary>
/// The code of an app: what PegasiOS runs as a WebAssembly module (apps/&lt;Name&gt;/Program.cs
/// there). The watch has no engine for a module yet, so the code of each app it shows is a
/// class of the kernel that stands in for it, with sample values where the module asks the
/// system.
/// </summary>
internal interface IWatchApp
{
    /// <summary>What the system calls once, when the app is loaded: the code fills its screen and names what answers its events.</summary>
    void Start(AppHost app);
}
