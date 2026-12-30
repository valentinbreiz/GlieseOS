// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Network;

/// <summary>What became of a download.</summary>
internal enum DownloadResult
{
    Done,

    /// <summary>The device has no network: no device, or no address for the one it has.</summary>
    NoNetwork,

    /// <summary>
    /// The server was not reached, or stopped answering: its name was not found, it took no
    /// connection, what it proves itself with was not accepted, or it went silent.
    /// </summary>
    Unreachable,

    /// <summary>The server answered, and not with what was asked for: any status but 200.</summary>
    Refused,

    /// <summary>What the server gives is larger than the caller takes.</summary>
    TooLarge
}
