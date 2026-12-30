namespace GlieseOS.Drivers.Bench.Models;

/// <summary>What a model of an SDIO card answers a command with.</summary>
internal sealed class SdioModelAnswer
{
    /// <param name="value">The 32 bits of the answer.</param>
    /// <param name="isChecked">Whether the answer names its command and carries a CRC, as all do but the one to the operating conditions.</param>
    /// <param name="data">The data that follows, block after block; null when none does.</param>
    /// <param name="takes">How many bytes of data the card takes after the answer; 0 for a command that writes none.</param>
    /// <param name="blockLength">The length of the blocks the data moves in, either way; 0 with no data.</param>
    public SdioModelAnswer(uint value, bool isChecked = true, byte[]? data = null, int takes = 0, int blockLength = 0)
    {
        Value = value;
        IsChecked = isChecked;
        Data = data;
        Takes = takes;
        BlockLength = blockLength;
    }

    public uint Value { get; }

    public bool IsChecked { get; }

    public byte[]? Data { get; }

    public int Takes { get; }

    public int BlockLength { get; }
}
