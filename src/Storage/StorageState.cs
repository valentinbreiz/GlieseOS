// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Storage;

/// <summary>
/// What the device's storage is ready for, as the "storage" interface tells an app. The order
/// is the one of the interface's enum: a state crosses to an app as its place here.
/// </summary>
internal enum StorageState
{
    /// <summary>A volume is mounted: its folders and its files can be read and changed.</summary>
    Ready,

    /// <summary>The kernel found no disk.</summary>
    NoDisk,

    /// <summary>The disk holds no partition and nothing but zeros where one would say what it is: setting it up makes a volume.</summary>
    Blank,

    /// <summary>The disk holds something the device does not read. It is left as it is.</summary>
    Unreadable
}
