using GlieseOS.Runtime.Apps;

namespace GlieseOS.Runtime.Packages;

/// <summary>A package of the phone's storage: its manifest, its files and where its file is.</summary>
internal sealed class InstalledPackage
{
    public AppPackage Package { get; }

    public ArchivePackageFiles Files { get; }

    /// <summary>The path of the package's file on the phone's volume.</summary>
    public string Path { get; }

    public InstalledPackage(AppPackage package, ArchivePackageFiles files, string path)
    {
        Package = package;
        Files = files;
        Path = path;
    }
}
