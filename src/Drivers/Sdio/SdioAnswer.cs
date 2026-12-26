namespace GlieseOS.Drivers.Sdio;

/// <summary>The kind of answer a command is given by the card, which says how the controller checks it.</summary>
internal enum SdioAnswer
{
    /// <summary>No answer at all.</summary>
    None,

    /// <summary>48 bits that name the command and carry a CRC: the answers R1, R5 and R6.</summary>
    Checked,

    /// <summary>48 bits with neither: R4, the answer to the command that asks an I/O card what it is.</summary>
    Unchecked,
}
