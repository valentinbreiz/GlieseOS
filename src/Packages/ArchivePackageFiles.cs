// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using GlieseOS.Apps;
using GlieseOS.Wasm;

namespace GlieseOS.Packages;

/// <summary>
/// The files of a package that came as an archive: one downloaded, or read from the device's
/// storage. The kernel holds the archive in its memory, and reads the files from there.
/// <para>
/// No build validated its modules, and a disk can be written from outside the device: nothing
/// written beside a module is taken as proof that it was validated. The kernel validates a
/// module itself, the first time it reads it since it started, and keeps the bytes it
/// validated: those are the ones it runs, however often the app is opened.
/// </para>
/// </summary>
internal sealed class ArchivePackageFiles : IPackageFiles
{
    private const string ModuleExtension = ".wasm";

    private readonly PackageArchive _archive;
    private readonly IWasmEngine _engine;

    /// <summary>The modules validated since the kernel started, by their file's name.</summary>
    private readonly Dictionary<string, WasmModule> _validated = [];

    /// <summary>The size of the package's file, in bytes.</summary>
    public int Size => _archive.Size;

    /// <param name="archive">The package's file.</param>
    /// <param name="engine">The engine the modules will run in, which validates them.</param>
    public ArchivePackageFiles(PackageArchive archive, IWasmEngine engine)
    {
        _archive = archive;
        _engine = engine;
    }

    /// <summary>Whether the package holds a file of that name.</summary>
    public bool Contains(string file)
    {
        return _archive.Contains(file);
    }

    public byte[] ReadBytes(string file)
    {
        return _archive.Read(file);
    }

    public WasmModule ReadModule(string file)
    {
        if (_validated.TryGetValue(file, out WasmModule? module))
        {
            return module;
        }

        return Validate(file, _archive.Read(file), null);
    }

    public bool IsValidated(string file)
    {
        return _validated.ContainsKey(file);
    }

    /// <summary>
    /// Validates every module of the package, its cartridges with its code: what a package is
    /// installed after.
    /// </summary>
    /// <param name="progress">
    /// Called as the validation goes, with the bytes of the modules that are validated, then
    /// the bytes of all the package's modules. Null when nothing shows it.
    /// </param>
    /// <exception cref="WasmException">A module is not valid.</exception>
    public void ValidateModules(Action<int, int>? progress)
    {
        List<string> names = [];
        List<byte[]> modules = [];
        int total = 0;
        IReadOnlyList<string> files = _archive.Files;
        for (int i = 0; i < files.Count; i++)
        {
            if (files[i].EndsWith(ModuleExtension, StringComparison.Ordinal) && !_validated.ContainsKey(files[i]))
            {
                byte[] bytes = _archive.Read(files[i]);
                names.Add(files[i]);
                modules.Add(bytes);
                total += bytes.Length;
            }
        }

        int before = 0;
        for (int i = 0; i < modules.Count; i++)
        {
            // A module's share of the whole is its share of the bytes, and how far the
            // engine is in it, its share of that.
            int size = modules[i].Length;
            int start = before;
            Validate(names[i], modules[i], progress is null ? null : (done, all) => progress(start + (all <= 0 ? 0 : (int)((long)size * done / all)), total));
            before += size;
        }
    }

    /// <summary>Validates a module of the package, and keeps the bytes that were validated.</summary>
    /// <exception cref="WasmException">The module is not valid.</exception>
    private WasmModule Validate(string file, byte[] bytes, Action<int, int>? progress)
    {
        _engine.Validate(bytes, progress);
        WasmModule module = new(bytes, true);
        _validated[file] = module;
        return module;
    }
}
