// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.IO;
using PegasiOS.Wasm;

namespace PegasiOS.WasmValidator;

/// <summary>
/// Validates the WebAssembly modules it is given, with the engine the kernel runs modules in.
/// It answers 0 when every one is valid. A module that is not gets a line in the form MSBuild
/// reads as an error of that file, and the answer is 1.
/// </summary>
internal static class Program
{
    private static int Main(string[] files)
    {
        if (files.Length == 0)
        {
            Console.Error.WriteLine("usage: PegasiOS.WasmValidator <module.wasm>...");
            return 2;
        }

        IWasmEngine engine = WasmEngines.Create();
        int failed = 0;
        foreach (string file in files)
        {
            try
            {
                byte[] module = File.ReadAllBytes(file);
                engine.Validate(module);
                Console.WriteLine($"{file}: validated by {engine.Name}, {module.Length} bytes");
            }
            catch (Exception ex) when (ex is WasmException or IOException or UnauthorizedAccessException)
            {
                failed++;
                Console.Error.WriteLine($"{file} : error : {OneLine(ex.Message)}");
            }
        }

        return failed == 0 ? 0 : 1;
    }

    /// <summary>A message on one line: the engine's own can take several.</summary>
    private static string OneLine(string message)
    {
        return string.Join(' ', message.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
