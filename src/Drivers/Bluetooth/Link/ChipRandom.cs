using System;

namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>
/// The random numbers a pairing is made of: the kernel's, mixed with the Bluetooth chip's.
/// The watch's processor has no instruction that draws some, and the kernel's rest on its
/// timing alone there. Mixed, they are as good as the better of the two.
/// </summary>
internal sealed class ChipRandom
{
    /// <summary>The command every low energy controller has to draw 8 bytes.</summary>
    private const ushort Draw = 0x2018;
    private const int DrawLength = 8;
    private const uint AnswerMicroseconds = 500000;

    private readonly HciPort _port;
    private readonly RandomFiller _kernel;

    public ChipRandom(HciPort port, RandomFiller kernel)
    {
        _port = port;
        _kernel = kernel;
    }

    /// <summary>The times the chip drew, and the times it did not: the kernel's numbers then stand alone.</summary>
    public int Draws { get; private set; }

    public int Failures { get; private set; }

    public void Fill(Span<byte> bytes)
    {
        _kernel(bytes);
        for (int at = 0; at < bytes.Length; at += DrawLength)
        {
            if (_port.Command(Draw, [], AnswerMicroseconds) is not null || _port.Answer.Length < DrawLength)
            {
                Failures++;
                return;
            }

            Draws++;
            ReadOnlySpan<byte> drawn = _port.Answer;
            for (int i = 0; i < DrawLength && at + i < bytes.Length; i++)
            {
                bytes[at + i] ^= drawn[i];
            }
        }
    }
}
