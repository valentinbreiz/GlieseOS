using System.Collections.Generic;
using GlieseOS.Runtime.Apps;
using GlieseOS.Runtime.Wasm;

namespace GlieseOS.Runtime.Packages;

/// <summary>
/// The files of a package of the kernel's image: a folder under Resources/. Its modules are
/// validated the first time each is read, and the bytes that were are kept.
/// </summary>
internal sealed class EmbeddedPackageFiles : IPackageFiles
{
    private readonly string _folder;
    private readonly IWasmEngine _engine;
    private readonly Dictionary<string, WasmModule> _validated = [];

    /// <param name="folder">The package's folder under Resources/ ("Apps/Store").</param>
    /// <param name="engine">The engine the modules will run in, which validates them.</param>
    public EmbeddedPackageFiles(string folder, IWasmEngine engine)
    {
        _folder = folder;
        _engine = engine;
    }

    public byte[] ReadBytes(string file)
    {
        return WatchResources.ReadBytes($"{_folder}/{file}");
    }

    public WasmModule ReadModule(string file)
    {
        if (!_validated.TryGetValue(file, out WasmModule? module))
        {
            byte[] bytes = ReadBytes(file);
            _engine.Validate(bytes);
            module = new WasmModule(bytes, true);
            _validated[file] = module;
        }

        return module;
    }

    public bool IsValidated(string file)
    {
        return _validated.ContainsKey(file);
    }
}
