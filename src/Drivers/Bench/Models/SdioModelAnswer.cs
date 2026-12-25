namespace GlieseOS.Drivers.Bench;

/// <summary>What a model of an SDIO card answers a command with.</summary>
internal sealed class SdioModelAnswer
{
    /// <param name="value">The 32 bits of the answer.</param>
    /// <param name="isChecked">Whether the answer names its command and carries a CRC, as all do but the one to the operating conditions.</param>
    /// <param name="data">The block of data that follows, null when none does.</param>
    public SdioModelAnswer(uint value, bool isChecked = true, byte[]? data = null)
    {
        Value = value;
        IsChecked = isChecked;
        Data = data;
    }

    public uint Value { get; }

    public bool IsChecked { get; }

    public byte[]? Data { get; }
}
