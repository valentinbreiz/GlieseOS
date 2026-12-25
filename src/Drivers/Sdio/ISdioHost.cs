using System;

namespace GlieseOS.Drivers.Sdio;

/// <summary>
/// An SD controller, as what talks to a card through it sees it: a command goes out with its
/// argument, and the card's answer comes back, with one block of data when the command is one
/// that reads. The controller is up, its clock running, before the first call.
/// </summary>
internal interface ISdioHost
{
    /// <summary>Sends a command that moves no data.</summary>
    /// <param name="command">The command's number.</param>
    /// <param name="answer">The kind of answer the card gives it.</param>
    /// <param name="value">The 32 bits of the answer, 0 when there is none.</param>
    SdioStatus Send(byte command, uint argument, SdioAnswer answer, out uint value);

    /// <summary>Sends a command the card answers with one block of data.</summary>
    /// <param name="data">Where the block goes: its length is the block's, from 1 to 512 bytes.</param>
    /// <param name="value">The 32 bits of the answer.</param>
    SdioStatus Receive(byte command, uint argument, SdioAnswer answer, Span<byte> data, out uint value);
}
