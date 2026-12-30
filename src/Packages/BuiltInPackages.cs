// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using System;
using System.Collections.Generic;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Apps;

namespace GlieseOS.Packages;

/// <summary>
/// The packages of the kernel's image: the apps the device comes with, which it keeps. Every
/// other app is installed from the online repository, by the Store, which is one of these.
/// scripts/build-apps.sh reads the list below: it puts these packages in the image, and the
/// others where they are published from.
/// </summary>
internal static class BuiltInPackages
{
    /// <summary>The folders under Resources/ of the packages, in the order of their tiles, on one line.</summary>
    private static readonly string[] s_folders = ["Apps/About", "Apps/Store", "Apps/Settings"];

    /// <summary>Reads the manifest of each package. One whose manifest cannot be read is left out, with the reason in the log.</summary>
    public static List<AppPackage> Load()
    {
        List<AppPackage> packages = [];
        foreach (string folder in s_folders)
        {
            try
            {
                packages.Add(AppPackage.Load(folder, new EmbeddedPackageFiles(folder)));
            }
            catch (Exception ex)
            {
                // A file that is not in the image, or a manifest that is wrong.
                Log.WriteString("[GlieseOS] package ");
                Log.WriteString(folder);
                Log.WriteString(": ");
                Log.WriteString(ex.Message);
                Log.WriteString("\n");
            }
        }

        return packages;
    }
}
