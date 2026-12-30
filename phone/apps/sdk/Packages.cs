// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace PegasiOS.Sdk;

/// <summary>
/// The phone's packages, for a package manager: the "packages" interface. An app has it when
/// its package.xml asks, with &lt;Uses interface="packages" /&gt;; without it, the app is not
/// loaded.
/// <para>
/// A package is named by the name of its manifest. The app gives no address: the system
/// downloads from the repository it has. What goes wrong with a network or a package is the
/// answer of a request, a <see cref="PackageResult" />, and no exception.
/// </para>
/// <para>
/// <see cref="Refresh" /> and <see cref="Install" /> download, and return once they are done:
/// the phone waits. An app says what it is about to do on its screen, then does it from a
/// timer, so the phone shows the words first. While it reads the list the phone draws
/// nothing. An install takes a while: the system shows how far it is on a Button the app
/// names.
/// </para>
/// </summary>
public static class Packages
{
    /// <summary>The address of the online repository.</summary>
    public static string Repository => PackagesImports.Repository();

    /// <summary>
    /// Downloads the repository's list. The list stays as it was when it fails. The answer is
    /// <see cref="PackageResult.Done" />, <see cref="PackageResult.NoNetwork" />,
    /// <see cref="PackageResult.Unreachable" /> or <see cref="PackageResult.Invalid" />.
    /// </summary>
    public static PackageResult Refresh()
    {
        return PackagesImports.Refresh();
    }

    /// <summary>
    /// The packages, by the name under their tile: the ones of the list read last, each with
    /// what the phone has of it, then the ones on the phone the list does not have.
    /// </summary>
    public static PackageInfo[] All()
    {
        return PackagesImports.All();
    }

    /// <summary>
    /// Downloads a package of the list, checks it and puts it on the phone's storage, in place
    /// of the one of that name: it gets a tile.
    /// </summary>
    /// <param name="name">The package's name.</param>
    /// <param name="progress">
    /// A Button of the app's layout. While the phone waits, the system fills it from the left
    /// as the install goes, and it takes no tap. It is as it was once the install is over. An
    /// element that is no Button stops the app.
    /// </param>
    public static PackageResult Install(string name, Element progress)
    {
        return PackagesImports.Install(name, progress.Number);
    }

    /// <summary>Takes a package off the phone's storage: its app ends, and its tile goes.</summary>
    public static PackageResult Remove(string name)
    {
        return PackagesImports.Remove(name);
    }

    /// <summary>Shows the app of a package the phone has, once the action that asked returns.</summary>
    public static PackageResult Open(string name)
    {
        return PackagesImports.Open(name);
    }
}
