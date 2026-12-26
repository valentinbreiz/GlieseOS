using System.Collections.Generic;

namespace GlieseOS.Runtime.Storage;

/// <summary>A folder or a file of a <see cref="MemoryStore"/>.</summary>
internal sealed class StoreNode
{
    public string Name { get; set; }

    /// <summary>What a folder holds, in the order it came. Null for a file.</summary>
    public List<StoreNode>? Children { get; }

    /// <summary>What a file holds. Empty for a folder.</summary>
    public byte[] Bytes { get; set; } = [];

    public bool IsFolder => Children is not null;

    public StoreNode(string name, bool isFolder)
    {
        Name = name;
        Children = isFolder ? [] : null;
    }
}
