namespace GlieseOS.Drivers.Sdio;

/// <summary>How a command to an SDIO card ended.</summary>
internal enum SdioStatus
{
    /// <summary>The card answered, and its data came when some was asked for.</summary>
    Done,

    /// <summary>No answer to the command in the time a card has for one.</summary>
    NoAnswer,

    /// <summary>An answer that does not check: its CRC, its last bit or the command it names.</summary>
    BadAnswer,

    /// <summary>The command was answered and the data did not come.</summary>
    NoData,

    /// <summary>Data that does not check.</summary>
    BadData,

    /// <summary>The card answered that it refuses: an error flag in its answer.</summary>
    Refused,

    /// <summary>The controller itself did not get to the end of the command.</summary>
    HostStuck,
}
