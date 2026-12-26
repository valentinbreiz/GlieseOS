using System.Collections.Generic;
using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// Reads the chip's table of the blocks on its own bus, entry by entry in the order the
/// watch's own kernel reads it. The table is a list of 32-bit entries: a block starts with
/// two that say what it is, then come the ports it masters, the addresses it answers at, and
/// the addresses of its wrappers. The chip's common registers say where the table is.
/// </summary>
internal sealed class BcmEnumeration
{
    /// <summary>In the common registers: where the table is. The table is read no further than its control registers.</summary>
    private const uint TablePointer = 0xFC;
    private const uint TableLength = 0xE00;

    /// <summary>An entry that means something has bit 0 set; bits 3:1 say what it is, and the last entry is all four.</summary>
    private const uint Valid = 0x1;
    private const uint KindBits = 0xE;
    private const uint IsBlock = 0x0;
    private const uint IsMasterPort = 0x2;
    private const uint AddressKindBits = 0x6;
    private const uint IsAddress = 0x4;
    private const uint Last = 0xF;

    /// <summary>How many entries of another kind are passed over when one kind is looked for.</summary>
    private const int MostPassedOver = 512;

    /// <summary>A block's first entry: who designed it (31:20) and its number (19:8).</summary>
    private const int MakerShift = 20;
    private const int NumberShift = 8;
    private const uint NumberBits = 0xFFF;

    /// <summary>Its second: its revision (31:24), and how many slave wrappers (23:19), master wrappers (18:14), slave ports (13:9) and master ports (8:4) it has.</summary>
    private const int RevisionShift = 24;
    private const int SlaveWrappersShift = 19;
    private const int MasterWrappersShift = 14;
    private const int SlavePortsShift = 9;
    private const int MasterPortsShift = 4;
    private const uint CountBits = 0x1F;

    /// <summary>ARM's own maker number, the number of the block that stands for every address nothing else answers, and of ARM's debug bridge.</summary>
    private const uint Arm = 0x43B;
    private const uint DefaultBlock = 0xFFF;
    private const uint DebugBridge = 0x031;

    /// <summary>The blocks that are kept though they have no wrapper: the power block, and seven the driver has no use for.</summary>
    private static readonly uint[] s_keptWithoutWrapper = [0x50B, BcmCore.Power, 0x840, 0x841, 0x84B, 0x85C, 0x420, 0x855];

    /// <summary>
    /// An address entry: the address (31:12), the port (11:8), what is at it (7:6), and how
    /// much (5:4). Bit 3 says the high half of the address follows; a size of 3 says the size
    /// follows, and bit 3 of that says its high half does too.
    /// </summary>
    private const uint AddressBits = 0xFFFFF000;
    private const int PortShift = 8;
    private const uint PortBits = 0xF;
    private const uint WhatBits = 0xC0;
    private const uint Registers = 0x00;
    private const uint Bridge = 0x40;
    private const uint SlaveWrapper = 0x80;
    private const uint MasterWrapper = 0xC0;
    private const uint SizeBits = 0x30;
    private const int SizeShift = 4;
    private const uint SizeFollows = 0x30;
    private const uint HighHalfFollows = 0x8;
    private const uint SmallestSize = 0x1000;

    /// <summary>The size a wrapper has, and the wrappers kept for a block.</summary>
    private const uint WrapperSize = 0x1000;
    private const int MostWrappers = 3;

    private readonly BcmBackplane _bus;

    private uint _at;
    private uint _end;
    private uint _blockAt;
    private bool _ranOut;
    private SdioStatus _status = SdioStatus.Done;
    private uint _address;
    private uint _sizeLow;
    private uint _sizeHigh;

    private BcmEnumeration(BcmBackplane bus)
    {
        _bus = bus;
    }

    /// <summary>Reads the table and adds the blocks it holds to <paramref name="cores"/>.</summary>
    /// <param name="common">Where the chip's common registers are.</param>
    /// <param name="table">Where the table was found.</param>
    /// <param name="fault">Null for a table read to its end; else where it stopped making sense, and no block of it is kept.</param>
    /// <param name="blockAt">Where the block read last starts in the table: the one a fault is in.</param>
    public static SdioStatus Read(BcmBackplane bus, uint common, List<BcmCore> cores, out uint table, out string? fault, out uint blockAt)
    {
        fault = null;
        blockAt = 0;
        SdioStatus status = bus.Read32(common + TablePointer, out table);
        if (status != SdioStatus.Done)
        {
            return status;
        }

        BcmEnumeration reader = new(bus) { _at = table, _end = table + TableLength, _blockAt = table };
        fault = reader.Scan(cores);
        blockAt = reader._blockAt;
        if (reader._status == SdioStatus.Done && reader._ranOut)
        {
            fault = $"no end before {reader._end:X}";
        }

        if (reader._status != SdioStatus.Done || fault is not null)
        {
            cores.Clear();
        }

        return reader._status;
    }

    /// <summary>Whether the reading is over before the table's last entry: a command failed, or the table has no end where one must be.</summary>
    private bool Stopped => _status != SdioStatus.Done || _ranOut;

    /// <summary>The first block of that number, null when the chip has none.</summary>
    public static BcmCore? Find(List<BcmCore> cores, uint number)
    {
        for (int i = 0; i < cores.Count; i++)
        {
            if (cores[i].Number == number)
            {
                return cores[i];
            }
        }

        return null;
    }

    private string? Scan(List<BcmCore> cores)
    {
        uint[] wrappers = new uint[MostWrappers];
        while (true)
        {
            uint first = Next(KindBits, IsBlock);
            if (Stopped || first == Last)
            {
                return null;
            }

            _blockAt = _at - 4;

            uint second = Next(0, 0);
            if (Stopped)
            {
                return null;
            }

            if ((second & KindBits) != IsBlock)
            {
                return $"block {first:X} then {second:X} at {_at - 4:X}";
            }

            uint number = (first >> NumberShift) & NumberBits;
            uint maker = first >> MakerShift;
            uint revision = second >> RevisionShift;
            uint masterWrappers = (second >> MasterWrappersShift) & CountBits;
            uint slaveWrappers = (second >> SlaveWrappersShift) & CountBits;
            uint masterPorts = (second >> MasterPortsShift) & CountBits;
            uint slavePorts = (second >> SlavePortsShift) & CountBits;

            // What answers at nothing is no block, and neither is ARM's default one.
            if ((slavePorts == 0 && slaveWrappers == 0) || (maker == Arm && number == DefaultBlock))
            {
                continue;
            }

            if (masterWrappers + slaveWrappers == 0 && System.Array.IndexOf(s_keptWithoutWrapper, number) < 0)
            {
                continue;
            }

            for (uint i = 0; i < masterPorts; i++)
            {
                uint port = Next(Valid, Valid);
                if (Stopped)
                {
                    return null;
                }

                if ((port & KindBits) != IsMasterPort)
                {
                    return $"block {number:X}: port {port:X} at {_at - 4:X}";
                }
            }

            // Where the block's registers are: its first address. A block with none of its
            // own is a bridge, whose addresses are passed over.
            uint registers = 0;
            bool bridge = false;
            if (Address(0, Registers))
            {
                if (_address == 0 || _sizeLow == 0)
                {
                    return $"block {number:X}: registers {_address:X} {_sizeLow:X}";
                }

                registers = _address;
            }
            else
            {
                while (Address(0, Bridge))
                {
                    bridge = true;
                }
            }

            // Its other addresses, on its first port and on the others.
            while (Address(0, Registers))
            {
            }

            for (uint port = 1; port < slavePorts; port++)
            {
                int found = 0;
                while (Address(port, Registers))
                {
                    found++;
                }

                if (found == 0 && !Stopped)
                {
                    return $"block {number:X}: nothing on port {port}";
                }
            }

            // Its wrappers: the master ones, and the slave ones for a block with no master one.
            int kept = 0;
            for (uint i = 0; i < masterWrappers; i++)
            {
                if (!Address(i, MasterWrapper) || _sizeHigh != 0 || _sizeLow != WrapperSize)
                {
                    return Stopped ? null : $"block {number:X}: master wrapper {i}";
                }

                if (kept < MostWrappers)
                {
                    wrappers[kept++] = _address;
                }
            }

            for (uint i = 0; i < slaveWrappers; i++)
            {
                uint port = (slavePorts <= 1 ? 0u : 1u) + i;
                if (!Address(port, SlaveWrapper) || _sizeHigh != 0 || _sizeLow != WrapperSize)
                {
                    return Stopped ? null : $"block {number:X}: slave wrapper {i}";
                }

                bridge |= maker == Arm && number == DebugBridge;
                if (masterWrappers == 0 && kept < MostWrappers)
                {
                    wrappers[kept++] = _address;
                }
            }

            if (Stopped)
            {
                return null;
            }

            // A bridge is no block, nor is what has no port to answer at.
            if (bridge || slavePorts == 0)
            {
                continue;
            }

            uint[] own = new uint[kept];
            System.Array.Copy(wrappers, own, kept);
            cores.Add(new BcmCore(number, revision, registers, own));
        }
    }

    /// <summary>
    /// The next entry that means something and, under <paramref name="mask"/>, reads
    /// <paramref name="match"/>; the table's last entry ends the search too. A mask of 0
    /// takes the next entry whatever it is. Nothing is read past where the table must have
    /// ended: the watch's own kernel would read on, and a table with no end has no reader.
    /// </summary>
    private uint Next(uint mask, uint match)
    {
        uint entry = 0;
        for (int passed = 0; passed < MostPassedOver && !Stopped;)
        {
            if (_at >= _end)
            {
                _ranOut = true;
                return 0;
            }

            _status = _bus.Read32(_at, out entry);
            _at += 4;
            if (mask == 0 || _status != SdioStatus.Done)
            {
                break;
            }

            if ((entry & Valid) == 0)
            {
                continue;
            }

            if (entry == Last || (entry & mask) == match)
            {
                break;
            }

            passed++;
        }

        return entry;
    }

    /// <summary>
    /// Takes the next entry when it is an address of that port and of that kind, with the
    /// entries that complete it; else leaves it for the next question.
    /// </summary>
    /// <returns>Whether it was one: <see cref="_address"/> and the two halves of its size are then set.</returns>
    private bool Address(uint port, uint what)
    {
        uint entry = Next(Valid, Valid);
        if (Stopped)
        {
            return false;
        }

        if ((entry & AddressKindBits) != IsAddress || ((entry >> PortShift) & PortBits) != port || (entry & WhatBits) != what)
        {
            _at -= 4;
            return false;
        }

        _address = entry & AddressBits;
        if ((entry & HighHalfFollows) != 0)
        {
            Next(0, 0);
        }

        _sizeHigh = 0;
        if ((entry & SizeBits) == SizeFollows)
        {
            uint size = Next(0, 0);
            _sizeLow = size & AddressBits;
            if ((size & HighHalfFollows) != 0)
            {
                _sizeHigh = Next(0, 0);
            }
        }
        else
        {
            _sizeLow = SmallestSize << (int)((entry & SizeBits) >> SizeShift);
        }

        return !Stopped;
    }
}
