// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace PegasiOS.Apps.Interfaces;

/// <summary>
/// The part of a folder an app asks storage.read-folder for, as the app gave it: nothing of
/// it is checked yet.
/// </summary>
internal readonly struct FolderPart
{
    /// <summary>The order the folder is listed in, as the place of a case in "folder-order".</summary>
    public int Order { get; }

    /// <summary>The place, in that order, of the first entry wanted, from 0.</summary>
    public int First { get; }

    /// <summary>The most entries wanted.</summary>
    public int Count { get; }

    public FolderPart(int order, int first, int count)
    {
        Order = order;
        First = first;
        Count = count;
    }
}
