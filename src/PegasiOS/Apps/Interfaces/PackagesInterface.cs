// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using Aura.UI.Touch.Layout;
using PegasiOS.Apps.Abi;
using PegasiOS.Packages;
using PegasiOS.Wasm;

namespace PegasiOS.Apps.Interfaces;

/// <summary>
/// The "packages" interface: what a package manager does. The packages an online repository
/// offers and the ones the phone has, and installing, removing or opening one. An app names a
/// package by the name of its manifest, which is checked here
/// (<see cref="AppPackage.IsName"/>): a text that is no such name is answered
/// <see cref="PackageResult.NotFound"/>, and the manager never sees it.
/// <para>
/// The app gives no address: the system downloads from the repository it has, and from
/// nowhere an app says. What goes wrong with a network or a package is the answer of a
/// request, not a mistake of the app: the app goes on.
/// </para>
/// <para>
/// An install takes a while, and the phone waits in the app's call. The app names a button
/// of its layout, which the system fills as the install goes (<see cref="InstallProgress"/>).
/// </para>
/// </summary>
internal static class PackagesInterface
{
    public const string Name = "packages";

    // A package as the world's record lays it in the app's memory: six texts (each an
    // address and a length), state, size, uses (an address and a count).
    private const int RecordSize = 64;
    private const int RecordAlignment = 4;
    private const int NameOffset = 0;
    private const int DisplayNameOffset = 8;
    private const int DescriptionOffset = 16;
    private const int AuthorOffset = 24;
    private const int VersionOffset = 32;
    private const int InstalledVersionOffset = 40;
    private const int StateOffset = 48;
    private const int SizeOffset = 52;
    private const int UsesOffset = 56;

    /// <summary>The size of a text in a list: its address, then its length.</summary>
    private const int TextSize = 2 * sizeof(int);

    /// <param name="packages">The phone's packages.</param>
    /// <param name="writer">Writes what a function returns into the app's memory.</param>
    /// <param name="element">
    /// The element the app has that number for, from the function the app called: it throws a
    /// <see cref="WasmException"/> for a number the app was never given.
    /// </param>
    /// <param name="showFrame">Puts the screen on the panel as it is now.</param>
    public static WasmImports Create(IPackageManager packages, AppWriter writer, Func<int, string, LayoutElement> element, Action showFrame)
    {
        WasmImports imports = new(AppAbi.Interface(Name));

        // repository(result): the text's address and its length are written at "result".
        imports.AddAction("repository", 1, (memory, arguments) => WriteRepository(packages, writer, arguments[0]));

        // refresh(): a result, as its place in the enum.
        imports.AddFunction("refresh", 0, (memory, arguments) => (int)packages.Refresh());

        // all(result): the list's address and its count are written at "result".
        imports.AddAction("all", 1, (memory, arguments) => WriteAll(packages, writer, arguments[0]));

        // install(name, length, progress): a result. "progress" is an element.
        imports.AddFunction("install", 3, (memory, arguments) =>
        {
            string name = AppReader.Read(memory, arguments[0], arguments[1], "packages.install");
            LayoutElement button = element(arguments[2], "packages.install");
            return (int)Install(packages, name, new InstallProgress(button, showFrame));
        });

        // remove(name, length) and open(name, length): a result.
        imports.AddFunction("remove", 2, (memory, arguments) =>
        {
            string name = AppReader.Read(memory, arguments[0], arguments[1], "packages.remove");
            return (int)(AppPackage.IsName(name) ? packages.Remove(name) : PackageResult.NotFound);
        });
        imports.AddFunction("open", 2, (memory, arguments) =>
        {
            string name = AppReader.Read(memory, arguments[0], arguments[1], "packages.open");
            return (int)(AppPackage.IsName(name) ? packages.Open(name) : PackageResult.NotFound);
        });
        return imports;
    }

    /// <summary>Installs a package, with how far the install is on a button of the app's layout.</summary>
    /// <exception cref="WasmException">The element the app named shows no progress.</exception>
    private static PackageResult Install(IPackageManager packages, string name, InstallProgress progress)
    {
        try
        {
            // Before anything is asked of the network: an element that shows no progress is
            // the app's mistake, whatever the name.
            progress.Report(0);
            return AppPackage.IsName(name) ? packages.Install(name, progress.Report) : PackageResult.NotFound;
        }
        catch (LayoutException ex)
        {
            throw new WasmException($"packages.install: {ex.Message}");
        }
        finally
        {
            progress.End();
        }
    }

    private static int WriteRepository(IPackageManager packages, AppWriter writer, int result)
    {
        writer.WriteText(result, packages.RepositoryUrl, "packages.repository");
        return 0;
    }

    private static int WriteAll(IPackageManager packages, AppWriter writer, int result)
    {
        const string Function = "packages.all";

        // The list as it is now, taken before a byte is written: the app's allocator runs
        // between two packages, and is code.
        writer.Require(result, TextSize, Function);
        IReadOnlyList<PackageInfo> all = packages.List();

        int list = writer.Allocate(RecordAlignment, all.Count * RecordSize, Function);
        for (int i = 0; i < all.Count; i++)
        {
            PackageInfo package = all[i];
            int record = list + (i * RecordSize);
            writer.WriteText(record + NameOffset, package.Name, Function);
            writer.WriteText(record + DisplayNameOffset, package.DisplayName, Function);
            writer.WriteText(record + DescriptionOffset, package.Description, Function);
            writer.WriteText(record + AuthorOffset, package.Author, Function);
            writer.WriteText(record + VersionOffset, package.Version, Function);
            writer.WriteText(record + InstalledVersionOffset, package.InstalledVersion, Function);
            writer.WriteByte(record + StateOffset, (byte)package.State, Function);
            writer.WriteInt32(record + SizeOffset, package.Size, Function);

            IReadOnlyList<string> uses = package.Uses;
            int texts = writer.Allocate(sizeof(int), uses.Count * TextSize, Function);
            for (int j = 0; j < uses.Count; j++)
            {
                writer.WriteText(texts + (j * TextSize), uses[j], Function);
            }

            writer.WriteList(record + UsesOffset, texts, uses.Count, Function);
        }

        writer.WriteList(result, list, all.Count, Function);
        return 0;
    }
}
