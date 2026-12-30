namespace GlieseOS.Drivers.Rpm;

/// <summary>
/// One of the two queues of the memory shared with the RPM: a ring of 32-bit words behind two
/// places, where its reader is and where its writer is, both in bytes. Each side moves its own.
/// </summary>
internal sealed class RpmQueue
{
    /// <summary>The queue's two places, then its ring.</summary>
    private const uint ReaderPlace = 0;
    private const uint WriterPlace = 4;
    public const uint RingPlace = 8;

    /// <summary>What a message starts on and is filled up to.</summary>
    public const uint Alignment = 8;

    private readonly IRegisters _memory;
    private readonly uint _offset;

    /// <param name="offset">Where the queue is in the shared memory.</param>
    /// <param name="length">The bytes of its ring.</param>
    public RpmQueue(IRegisters memory, uint offset, uint length)
    {
        _memory = memory;
        _offset = offset;
        Length = length;
    }

    public uint Length { get; }

    /// <summary>How far the reader took the queue.</summary>
    public uint Reader
    {
        get => _memory.Read32(_offset + ReaderPlace);
        set => _memory.Write32(_offset + ReaderPlace, value);
    }

    /// <summary>How far the writer filled it.</summary>
    public uint Writer
    {
        get => _memory.Read32(_offset + WriterPlace);
        set => _memory.Write32(_offset + WriterPlace, value);
    }

    /// <summary>The bytes between two places of the ring.</summary>
    public uint Between(uint reader, uint writer)
    {
        return writer >= reader ? writer - reader : Length - reader + writer;
    }

    /// <summary>A place some bytes further, round the ring.</summary>
    public uint After(uint place, uint bytes)
    {
        uint after = place + bytes;
        return after >= Length ? after - Length : after;
    }

    /// <summary>Whether a place is one a message can start on.</summary>
    public bool IsPlace(uint place)
    {
        return place < Length && place % Alignment == 0;
    }

    public uint ReadWord(uint place)
    {
        return _memory.Read32(_offset + RingPlace + place);
    }

    public void WriteWord(uint place, uint word)
    {
        _memory.Write32(_offset + RingPlace + place, word);
    }
}
