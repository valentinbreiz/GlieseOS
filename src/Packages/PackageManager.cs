// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Apps;
using GlieseOS.Apps.Interfaces;
using GlieseOS.Storage;
using GlieseOS.Timekeeping;
using GlieseOS.Wasm;

namespace GlieseOS.Packages;

/// <summary>
/// The device's packages: the ones of the kernel's image, which the device comes with, and the
/// ones installed, each a file of the device's volume (<c>/Apps/TaskManager.pkg</c>) that is
/// read when the kernel starts. It installs a package from the online repository and removes
/// one, and the shell gives a tile to each package it has.
/// <para>
/// A package is installed once it is whole: the download is the package the list tells of,
/// asks for the interfaces the list says and no other, and each of its modules is valid. One
/// that is not leaves the device as it was.
/// </para>
/// </summary>
internal sealed class PackageManager : IPackageManager
{
    /// <summary>The folder of the device's volume the installed packages are in, a file each.</summary>
    private const string Folder = "/Apps";

    /// <summary>What ends the name of a package's file.</summary>
    private const string Extension = ".pkg";

    /// <summary>
    /// What ends the name a package is written under before it takes its own: the one that
    /// was there stays until the new one is whole on the volume.
    /// </summary>
    private const string IncomingExtension = ".new";

    private const int BytesPerKilobyte = 1024;

    /// <summary>
    /// How much of an install's time its download is, and its check, in hundredths: what is
    /// left is the write. What an install's progress is made of. Measured in the PinePhone
    /// virtual machine, where the download and the validation of the modules are each about
    /// half of an install.
    /// </summary>
    private const int DownloadShare = 50;
    private const int CheckShare = 45;
    private const int Whole = 100;

    private readonly IFileStore _storage;
    private readonly PackageRepository _repository;
    private readonly IWasmEngine _engine;
    private readonly List<AppPackage> _builtIn = [];
    private readonly List<InstalledPackage> _installed = [];

    /// <summary>The repository's list, as it was read last. Empty until it is.</summary>
    private List<RepositoryEntry> _listed = [];

    /// <summary>The package whose app was asked for, until the shell takes it.</summary>
    private string? _openRequest;

    /// <summary>The file the app asked for opens, null when it was asked for without one.</summary>
    private string? _openFile;

    /// <summary>Grows each time the packages the device has change: the shell then makes its tiles again.</summary>
    public int Revision { get; private set; }

    public string RepositoryUrl => _repository.Url;

    /// <param name="builtIn">The packages of the kernel's image, in the order of their tiles.</param>
    /// <param name="storage">The device's storage, where a package is installed.</param>
    /// <param name="repository">The online repository.</param>
    /// <param name="engine">The engine the apps run in, which validates a package's modules.</param>
    public PackageManager(IReadOnlyList<AppPackage> builtIn, IFileStore storage, PackageRepository repository, IWasmEngine engine)
    {
        _builtIn.AddRange(builtIn);
        _storage = storage;
        _repository = repository;
        _engine = engine;
        ReadInstalled();
    }

    /// <summary>
    /// The packages the device has, in the order of their tiles: the ones of the kernel's image,
    /// then the installed ones by the name under their tile.
    /// </summary>
    public List<AppPackage> GetPackages()
    {
        List<AppPackage> packages = [.. _builtIn];
        for (int i = 0; i < _installed.Count; i++)
        {
            packages.Add(_installed[i].Package);
        }

        return packages;
    }

    /// <summary>The app asked for since the last call, with the file it opens, null for none.</summary>
    public OpenRequest? TakeOpenRequest()
    {
        string? name = _openRequest;
        string? file = _openFile;
        _openRequest = null;
        _openFile = null;
        AppPackage? package = name is null ? null : Find(name);
        return package is null ? null : new OpenRequest(package, file);
    }

    public PackageResult Refresh()
    {
        PackageResult result = _repository.ReadList(out List<RepositoryEntry> entries);
        if (result == PackageResult.Done)
        {
            _listed = entries;
            Report($"{_repository.Url} lists {entries.Count}");
        }

        return result;
    }

    public IReadOnlyList<PackageInfo> List()
    {
        List<PackageInfo> packages = [];
        for (int i = 0; i < _listed.Count; i++)
        {
            RepositoryEntry entry = _listed[i];
            AppPackage? builtIn = FindBuiltIn(entry.Name);
            InstalledPackage? installed = FindInstalled(entry.Name);
            AppPackage? has = builtIn ?? installed?.Package;
            packages.Add(new PackageInfo
            {
                Name = entry.Name,
                DisplayName = entry.DisplayName,
                Description = entry.Description,
                Author = entry.Author,
                Version = entry.Version,
                InstalledVersion = has?.Version ?? string.Empty,
                State = builtIn is not null ? PackageState.BuiltIn : installed is not null ? PackageState.Installed : PackageState.Available,
                Size = entry.Size,
                Uses = entry.Uses ?? has?.Interfaces ?? []
            });
        }

        // What the device has and the list does not: a package the repository no longer
        // offers, or every installed one while no list was read.
        for (int i = 0; i < _installed.Count; i++)
        {
            InstalledPackage installed = _installed[i];
            if (FindListed(installed.Package.Name) is null)
            {
                packages.Add(new PackageInfo
                {
                    Name = installed.Package.Name,
                    DisplayName = installed.Package.DisplayName,
                    Description = installed.Package.Description,
                    Author = installed.Package.Author,
                    Version = string.Empty,
                    InstalledVersion = installed.Package.Version,
                    State = PackageState.Installed,
                    Size = installed.Files.Size,
                    Uses = installed.Package.Interfaces
                });
            }
        }

        packages.Sort(static (left, right) => CompareNames(left.DisplayName, right.DisplayName));
        return packages;
    }

    public PackageResult Install(string name, Action<int>? progress)
    {
        RepositoryEntry? entry = FindListed(name);
        if (entry is null)
        {
            return PackageResult.NotFound;
        }

        if (FindBuiltIn(entry.Name) is not null)
        {
            return PackageResult.PartOfSystem;
        }

        if (_storage.State != StorageState.Ready)
        {
            return PackageResult.NoStorage;
        }

        long start = Stopwatch.GetTimestamp();
        progress?.Invoke(0);
        Action<int, int>? downloading = progress is null ? null : (received, expected) => progress(Part(0, DownloadShare, received, expected));
        PackageResult downloaded = _repository.Download(entry, downloading, out byte[] bytes);
        if (downloaded != PackageResult.Done)
        {
            return downloaded;
        }

        long downloadTime = Milliseconds(ref start);
        progress?.Invoke(DownloadShare);
        string path = FilePath.Join(Folder, $"{entry.Name}{Extension}");
        Action<int, int>? checking = progress is null ? null : (done, total) => progress(Part(DownloadShare, CheckShare, done, total));
        InstalledPackage? package = ReadPackage(path, bytes, entry, checking);
        if (package is null)
        {
            return PackageResult.Invalid;
        }

        long checkTime = Milliseconds(ref start);
        progress?.Invoke(DownloadShare + CheckShare);
        FileResult written = Write(path, bytes);
        if (written != FileResult.Done)
        {
            Report($"{entry.Name} was not written to {path}");
            return written == FileResult.NotReady ? PackageResult.NoStorage : PackageResult.Failed;
        }

        long writeTime = Milliseconds(ref start);
        progress?.Invoke(Whole);

        InstalledPackage? replaced = FindInstalled(entry.Name);
        if (replaced is not null)
        {
            _installed.Remove(replaced);
            package.Package.Kept.Text = replaced.Package.Kept.Text;
        }

        _installed.Add(package);
        _installed.Sort(static (left, right) => CompareNames(left.Package.DisplayName, right.Package.DisplayName));
        Revision++;
        Report($"{entry.Name} {package.Package.Version} installed, {bytes.Length / BytesPerKilobyte} KB in {path}: downloaded in {downloadTime} ms, checked in {checkTime} ms, written in {writeTime} ms");
        return PackageResult.Done;
    }

    public PackageResult Remove(string name)
    {
        if (FindBuiltIn(name) is not null)
        {
            return PackageResult.PartOfSystem;
        }

        InstalledPackage? installed = FindInstalled(name);
        if (installed is null)
        {
            return PackageResult.NotFound;
        }

        // A file that is gone already is as good as removed.
        FileResult deleted = _storage.Delete(installed.Path);
        if (deleted is not (FileResult.Done or FileResult.NotFound))
        {
            Report($"{installed.Package.Name} was not removed from {installed.Path}");
            return deleted == FileResult.NotReady ? PackageResult.NoStorage : PackageResult.Failed;
        }

        _installed.Remove(installed);
        Revision++;
        Report($"{installed.Package.Name} removed");
        if (installed.Package.Uses(AlarmsInterface.Name) && !IsUsed(AlarmsInterface.Name))
        {
            // What rings is stopped or changed from an app, and none is left that can.
            Timekeeper.Clear();
        }

        return PackageResult.Done;
    }

    public PackageResult Open(string name)
    {
        AppPackage? package = Find(name);
        if (package is null)
        {
            return PackageResult.NotFound;
        }

        _openRequest = package.Name;
        _openFile = null;
        return PackageResult.Done;
    }

    public bool OpenFile(string path)
    {
        string name = FilePath.Name(path);
        foreach (AppPackage package in GetPackages())
        {
            if (package.Opens(name))
            {
                _openRequest = package.Name;
                _openFile = path;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Writes a package's file, in place of the one a package of that name had. The folder is
    /// made the first time. The file is written under another name first, and takes its own
    /// once it is whole: a volume that runs out of room keeps the package it had.
    /// </summary>
    private FileResult Write(string path, byte[] bytes)
    {
        FileResult result = _storage.CreateFolder(Folder);
        if (result is not (FileResult.Done or FileResult.AlreadyExists))
        {
            return result;
        }

        string incoming = $"{path}{IncomingExtension}";
        result = _storage.WriteFile(incoming, bytes);
        if (result != FileResult.Done)
        {
            return result;
        }

        result = _storage.Delete(path);
        if (result is FileResult.Done or FileResult.NotFound)
        {
            result = _storage.Rename(incoming, FilePath.Name(path));
        }

        if (result != FileResult.Done)
        {
            _storage.Delete(incoming);
        }

        return result;
    }

    /// <summary>
    /// Reads the packages of the volume's folder, when the kernel starts. One that cannot be
    /// read, or has the name of another, is left where it is and gets no tile: the log says why.
    /// </summary>
    private void ReadInstalled()
    {
        List<FileEntry> entries = [];
        if (_storage.ReadFolder(Folder, entries) != FileResult.Done)
        {
            // No volume, or one nothing was installed on.
            return;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            FileEntry entry = entries[i];
            if (entry.IsFolder || !entry.Name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string path = FilePath.Join(Folder, entry.Name);
            if (_storage.ReadFile(path, PackageRepository.MaxPackageBytes, out byte[] bytes) != FileResult.Done)
            {
                Report($"{path} was not read");
                continue;
            }

            InstalledPackage? package = ReadPackage(path, bytes, null, null);
            if (package is null)
            {
                continue;
            }

            if (Find(package.Package.Name) is not null)
            {
                Report($"{path}: the device has a package named {package.Package.Name} already");
                continue;
            }

            _installed.Add(package);
        }

        _installed.Sort(static (left, right) => CompareNames(left.Package.DisplayName, right.Package.DisplayName));
        if (_installed.Count > 0)
        {
            Report($"{_installed.Count} installed in {Folder}");
        }
    }

    /// <summary>
    /// Reads a package's file. For a download, it also checks that the package is the one the
    /// list tells of and validates its modules, which a package read from the volume has
    /// validated when its app is first opened.
    /// </summary>
    /// <param name="path">Where the file is, or will be, on the device's volume.</param>
    /// <param name="entry">What the repository's list says of the package, null for one read from the volume.</param>
    /// <param name="progress">Called as a download's modules are validated, with how much is done, then how much there is. Null when nothing shows it.</param>
    /// <returns>Null for what is not a package the device takes: the log says why.</returns>
    private InstalledPackage? ReadPackage(string path, byte[] bytes, RepositoryEntry? entry, Action<int, int>? progress)
    {
        try
        {
            ArchivePackageFiles files = new(PackageArchive.Parse(bytes), _engine);
            AppPackage package = AppPackage.Load(path, files);
            if (!files.Contains(package.Main) || !files.Contains(package.Layout))
            {
                Report($"{path}: the package does not hold the files its manifest names");
                return null;
            }

            if (entry is not null)
            {
                if (package.Name != entry.Name)
                {
                    Report($"{path}: the repository's {entry.Name} package is named {package.Name}");
                    return null;
                }

                if (entry.Uses is not null && !SameInterfaces(entry.Uses, package.Interfaces))
                {
                    Report($"{path}: the package asks for other interfaces than the repository's list says");
                    return null;
                }

                files.ValidateModules(progress);
            }

            return new InstalledPackage(package, files, path);
        }
        catch (Exception ex) when (ex is InvalidDataException or FileNotFoundException or WasmException)
        {
            // No archive, a manifest that is wrong or missing, or a module that is not valid.
            Report($"{path}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Whether a package the device has asks for that interface.</summary>
    private bool IsUsed(string name)
    {
        foreach (AppPackage package in GetPackages())
        {
            if (package.Uses(name))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether two lists name the same interfaces, in any order.</summary>
    private static bool SameInterfaces(IReadOnlyList<string> listed, IReadOnlyList<string> asked)
    {
        if (listed.Count != asked.Count)
        {
            return false;
        }

        for (int i = 0; i < asked.Count; i++)
        {
            bool found = false;
            for (int j = 0; j < listed.Count; j++)
            {
                found |= listed[j] == asked[i];
            }

            if (!found)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The package the device has under that name, built in or installed. Null for none.</summary>
    private AppPackage? Find(string name)
    {
        return FindBuiltIn(name) ?? FindInstalled(name)?.Package;
    }

    // A name is told from another without regard to case: the volume tells no two files
    // apart by their capitals alone.
    private AppPackage? FindBuiltIn(string name)
    {
        for (int i = 0; i < _builtIn.Count; i++)
        {
            if (string.Equals(_builtIn[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return _builtIn[i];
            }
        }

        return null;
    }

    private InstalledPackage? FindInstalled(string name)
    {
        for (int i = 0; i < _installed.Count; i++)
        {
            if (string.Equals(_installed[i].Package.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return _installed[i];
            }
        }

        return null;
    }

    private RepositoryEntry? FindListed(string name)
    {
        for (int i = 0; i < _listed.Count; i++)
        {
            if (string.Equals(_listed[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return _listed[i];
            }
        }

        return null;
    }

    /// <summary>How far an install is, in hundredths, when one of its parts has done so much of what it has to do.</summary>
    /// <param name="before">The hundredths of the parts before this one.</param>
    /// <param name="share">The hundredths of this part.</param>
    private static int Part(int before, int share, int done, int total)
    {
        return total <= 0 ? before : before + (int)((long)share * Math.Clamp(done, 0, total) / total);
    }

    /// <summary>The milliseconds since a time, which becomes now: the time of one part of a request, for the log.</summary>
    private static long Milliseconds(ref long start)
    {
        long now = Stopwatch.GetTimestamp();
        long milliseconds = (now - start) * 1000 / Stopwatch.Frequency;
        start = now;
        return milliseconds;
    }

    /// <summary>By name without regard to case, and two names that differ by their case alone keep one order.</summary>
    private static int CompareNames(string left, string right)
    {
        int order = string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
        return order != 0 ? order : string.CompareOrdinal(left, right);
    }

    private static void Report(string what)
    {
        Log.WriteString("[GlieseOS] packages: ");
        Log.WriteString(what);
        Log.WriteString("\n");
    }
}
