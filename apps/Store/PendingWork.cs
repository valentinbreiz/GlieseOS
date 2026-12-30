// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace Store;

/// <summary>What the Store said it is about to do, and does once the phone has shown the words.</summary>
internal enum PendingWork
{
    None,

    /// <summary>Reading the repository's list.</summary>
    Refresh,

    /// <summary>Installing the app that is selected.</summary>
    Install
}
