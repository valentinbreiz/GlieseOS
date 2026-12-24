using Cosmos.Kernel.Boot.Limine;

namespace GlieseOS.Drivers.Machine;

/// <summary>
/// The root of the device tree the bootloader handed over, read for one thing: which machine
/// it says this is. On the watch Limine gives the kernel the tree its <c>limine.conf</c>
/// names; a virtual machine started without one has none.
/// <para>
/// Cosmos 3.0.105 reads the tree too and keeps its reader to itself, so the blob is read
/// here: its header, then the properties of its first node, every offset checked against the
/// size the header gives.
/// </para>
/// </summary>
internal static unsafe class DeviceTreeRoot
{
    /// <summary>The first cell of a flattened tree, and the cells of its header read here.</summary>
    private const uint Magic = 0xD00DFEED;
    private const uint TotalSizeCell = 4;
    private const uint StructureCell = 8;
    private const uint StringsCell = 12;
    private const uint HeaderBytes = 40;

    /// <summary>The tokens of the structure block.</summary>
    private const uint BeginNode = 1;
    private const uint Property = 3;
    private const uint Nop = 4;

    /// <summary>No tree a bootloader hands over is larger than this: a size above it is not a size.</summary>
    private const uint LargestTree = 4 * 1024 * 1024;

    private const uint CellBytes = 4;

    /// <summary>Whether the root's <c>compatible</c> property lists <paramref name="value"/>.</summary>
    /// <returns>False as well when there is no tree, or when it does not read as one.</returns>
    public static bool IsCompatible(string value)
    {
        LimineDTBResponse* response = Limine.DTB.Response;
        if (response == null || response->Address == null)
        {
            return false;
        }

        byte* blob = (byte*)response->Address;
        if (Cell(blob, 0) != Magic)
        {
            return false;
        }

        uint size = Cell(blob, TotalSizeCell);
        uint at = Cell(blob, StructureCell);
        uint strings = Cell(blob, StringsCell);
        if (size < HeaderBytes || size > LargestTree || at > size - CellBytes || strings >= size)
        {
            return false;
        }

        if (Cell(blob, at) != BeginNode)
        {
            return false;
        }

        // The root's name, which is empty, ends on a zero byte and is padded to a cell.
        at += CellBytes;
        while (at < size && blob[at] != 0)
        {
            at++;
        }

        at = (at + CellBytes) & ~(CellBytes - 1);

        // Its properties come before its first child.
        while (at <= size - CellBytes)
        {
            uint token = Cell(blob, at);
            at += CellBytes;
            if (token == Nop)
            {
                continue;
            }

            if (token != Property || at > size - (2 * CellBytes))
            {
                return false;
            }

            uint length = Cell(blob, at);
            uint name = Cell(blob, at + CellBytes);
            at += 2 * CellBytes;
            if (length > size - at)
            {
                return false;
            }

            if (name < size - strings && StringIs(blob + strings + name, size - strings - name, "compatible"))
            {
                return Lists(blob + at, length, value);
            }

            at = (at + length + CellBytes - 1) & ~(CellBytes - 1);
        }

        return false;
    }

    /// <summary>A cell of the tree: four bytes, the most significant first.</summary>
    private static uint Cell(byte* blob, uint offset)
    {
        return ((uint)blob[offset] << 24) | ((uint)blob[offset + 1] << 16) | ((uint)blob[offset + 2] << 8) | blob[offset + 3];
    }

    /// <summary>Whether the zero-terminated bytes at <paramref name="bytes"/> are <paramref name="value"/>.</summary>
    /// <param name="available">How many bytes may be read there.</param>
    private static bool StringIs(byte* bytes, uint available, string value)
    {
        if (available <= (uint)value.Length)
        {
            return false;
        }

        for (int i = 0; i < value.Length; i++)
        {
            if (bytes[i] != value[i])
            {
                return false;
            }
        }

        return bytes[value.Length] == 0;
    }

    /// <summary>Whether a property made of zero-terminated strings holds <paramref name="value"/>.</summary>
    private static bool Lists(byte* bytes, uint length, string value)
    {
        uint start = 0;
        while (start < length)
        {
            if (StringIs(bytes + start, length - start, value))
            {
                return true;
            }

            while (start < length && bytes[start] != 0)
            {
                start++;
            }

            start++;
        }

        return false;
    }
}
