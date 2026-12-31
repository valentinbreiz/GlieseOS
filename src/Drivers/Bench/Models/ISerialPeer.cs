namespace GlieseOS.Drivers.Bench.Models;

/// <summary>What is at the other end of a model of a serial line.</summary>
internal interface ISerialPeer
{
    /// <summary>Whether it lets bytes come: its half of the flow control.</summary>
    bool IsReady { get; }

    /// <summary>The speed it speaks and listens at, in bits a second.</summary>
    double Speed { get; }

    /// <summary>Told of a byte that reached it, with the speed it was sent at.</summary>
    void Hear(byte value, double speed);

    /// <summary>Whether it has a byte to say, which is then taken from it.</summary>
    /// <param name="at">When the byte is over, in microseconds: the line can be looked at long after.</param>
    bool TrySay(double at, out byte value);
}
