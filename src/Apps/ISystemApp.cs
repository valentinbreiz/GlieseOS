namespace GlieseOS.Apps;

/// <summary>
/// The code of an app of the system's own, a class of the kernel, where a package's app has a
/// WebAssembly module. There is one, <see cref="Clock.ClockApp"/>: an app that is left ends, and
/// an alarm has to ring all the same.
/// </summary>
internal interface ISystemApp
{
    /// <summary>What the system calls once, when the app is loaded: the code fills its screen and names what answers its events.</summary>
    void Start(AppHost app);
}
