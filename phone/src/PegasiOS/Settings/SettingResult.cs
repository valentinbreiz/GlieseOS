// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace PegasiOS.Settings;

/// <summary>
/// What became of a change to a setting: the cases of the "setting-result" enum of
/// apps/sdk/wit/pegasi.wit, in that order.
/// </summary>
internal enum SettingResult
{
    /// <summary>It is in force, and kept on the phone's storage.</summary>
    Saved,

    /// <summary>
    /// It is in force until the phone restarts: the storage has no volume ready, or refused
    /// to keep it.
    /// </summary>
    NotSaved,

    /// <summary>It is no value the setting takes: nothing changed.</summary>
    Invalid
}
