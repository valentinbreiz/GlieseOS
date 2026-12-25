using System;

namespace GlieseOS.Drivers.Sdio;

/// <summary>
/// An SD controller, as what talks to a card through it sees it: a command goes out with its
/// argument, and the card's answer comes back, with blocks of data one way or the other when
/// the command moves some. The controller is up, its clock running, before the first call.
/// </summary>
internal interface ISdioHost
{
    /// <summary>The longest block the controller moves, in bytes.</summary>
    int LongestBlock { get; }

    /// <summary>
    /// What the last command that did not go through was and what the controller read then,
    /// as one line for a log: the command, the status, the state and the answer register
    /// when it was given up, and how many of its blocks had moved out of how many.
    /// </summary>
    string LastLoss { get; }

    /// <summary>Changes the speed of the clock the card is given, once the card was found.</summary>
    /// <param name="fast">The speed a found card takes without being told, else the one a card is found at.</param>
    /// <returns>Null once the card has its clock at that speed, else what did not pass.</returns>
    string? SetSpeed(bool fast);

    /// <summary>Sends a command that moves no data.</summary>
    /// <param name="command">The command's number.</param>
    /// <param name="answer">The kind of answer the card gives it.</param>
    /// <param name="value">The 32 bits of the answer, 0 when there is none.</param>
    SdioStatus Send(byte command, uint argument, SdioAnswer answer, out uint value);

    /// <summary>Sends a command the card answers with blocks of data.</summary>
    /// <param name="data">Where the blocks go, one after the other: a whole number of them.</param>
    /// <param name="blockLength">The length of a block, from 1 to <see cref="LongestBlock"/> bytes.</param>
    /// <param name="value">The 32 bits of the answer.</param>
    SdioStatus Read(byte command, uint argument, SdioAnswer answer, Span<byte> data, int blockLength, out uint value);

    /// <summary>Sends a command the card takes blocks of data after.</summary>
    /// <param name="data">The blocks, one after the other: a whole number of them.</param>
    /// <param name="blockLength">The length of a block, from 1 to <see cref="LongestBlock"/> bytes.</param>
    /// <param name="value">The 32 bits of the answer.</param>
    SdioStatus Write(byte command, uint argument, SdioAnswer answer, ReadOnlySpan<byte> data, int blockLength, out uint value);
}
