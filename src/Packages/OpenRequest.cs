// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using GlieseOS.Apps;

namespace GlieseOS.Packages;

/// <summary>An app an app asked the system to show, with the file it asked the app to open when it asked for one.</summary>
internal sealed class OpenRequest
{
    /// <summary>The package of the app to show.</summary>
    public AppPackage Package { get; }

    /// <summary>The path of the file the app opens, on the device's volume. Null for none.</summary>
    public string? File { get; }

    public OpenRequest(AppPackage package, string? file)
    {
        Package = package;
        File = file;
    }
}
