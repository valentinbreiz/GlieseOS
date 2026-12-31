using System;
using GlieseOS.Drivers.Spmi;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// The arbiter in front of the SW5100's SPMI bus, which its processors share to reach the
/// power chip. Reads go through the channels that observe, which take no command but a read.
/// Writes go through channels of their own, a register at a time, and only for the peripherals
/// the machine names (<see cref="Writable"/>) that the arbiter says are this processor's.
/// <para>
/// The arbiter has a channel for each peripheral of the devices on the bus, and its table says
/// which. A peripheral may have several, one for each processor that may write to it: the one
/// this processor owns is taken, else the first, as a read needs no ownership. The place of
/// the table and of the channels is that of the arbiter's fifth version, and another is
/// refused before anything else is read.
/// </para>
/// </summary>
internal sealed class SpmiArbiter : ISpmiBus
{
    /// <summary>The places of the arbiter's three blocks of registers among the memory windows of its node.</summary>
    public const int CoreResource = 0;
    public const int ChannelsResource = 1;
    public const int ConfigurationResource = 2;
    public const int WritersResource = 3;

    // The core's registers.
    private const uint Version = 0x0000;
    private const uint Features = 0x0004;
    private const uint ChannelTable = 0x0900;

    /// <summary>The versions whose registers are where this looks for them: from the first, up to the second.</summary>
    private const uint FifthVersion = 0x50000000;
    private const uint SeventhVersion = 0x70000000;

    /// <summary>In the features: how many channels there are. The table has room for no more than 512.</summary>
    private const uint ChannelCountMask = 0x7FF;
    private const uint MostChannels = 512;

    /// <summary>In a line of the table: the peripheral the channel is for, a device's number then a peripheral's.</summary>
    private const int PeripheralShift = 8;
    private const uint PeripheralMask = 0xFFF;

    /// <summary>The configuration's table of who owns each channel.</summary>
    private const uint OwnerTable = 0x0700;
    private const uint OwnerMask = 0x7;

    /// <summary>Where the channels that observe are: a part for each processor, then a place for each channel.</summary>
    private const uint EnvironmentBytes = 0x10000;
    private const uint ChannelBytes = 0x80;

    /// <summary>The place of a channel among those that write.</summary>
    private const uint WriterBytes = 0x10000;

    // A channel's registers.
    private const uint Command = 0x00;
    private const uint Status = 0x08;
    private const uint FirstWritten = 0x10;
    private const uint FirstData = 0x18;
    private const uint SecondData = 0x1C;

    /// <summary>The commands that write and read registers at an address of sixteen bits, and the places of its register and of its count of bytes less one.</summary>
    private const uint WriteLong = 0;
    private const uint ReadLong = 1;
    private const int OperationShift = 27;
    private const int RegisterShift = 4;

    private const uint StatusDone = 1u << 0;
    private const uint StatusFailed = 1u << 1;
    private const uint StatusDenied = 1u << 2;
    private const uint StatusDropped = 1u << 3;

    /// <summary>How long a command may take, looked at each microsecond.</summary>
    private const int MostMicroseconds = 1000;

    private const uint RegisterBytes = 4;
    private const int NoChannel = -1;
    private const int MostSlaves = 16;

    private readonly IRegisters _core;
    private readonly IRegisters _channels;
    private readonly IRegisters _configuration;
    private readonly uint _environment;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;

    /// <summary>The channel of each peripheral, by a device's number then a peripheral's.</summary>
    private readonly short[] _channelOf = new short[PeripheralMask + 1];

    /// <summary>Whether that channel is this processor's, which is the one that may write to the peripheral.</summary>
    private readonly bool[] _isOwn = new bool[PeripheralMask + 1];

    /// <param name="core">The arbiter's core registers, which name it and hold the table of its channels.</param>
    /// <param name="channels">The channels that observe.</param>
    /// <param name="configuration">The arbiter's configuration, which says who owns a channel.</param>
    /// <param name="environment">The number the arbiter knows the processor by.</param>
    public SpmiArbiter(IRegisters core, IRegisters channels, IRegisters configuration, uint environment, IDelay delay, IDriverLog log)
    {
        _core = core;
        _channels = channels;
        _configuration = configuration;
        _environment = environment;
        _delay = delay;
        _log = log;
        _channelOf.AsSpan().Fill(NoChannel);
    }

    /// <summary>The channels that write, null for a bus that is only read.</summary>
    public IRegisters? Writers { get; init; }

    /// <summary>The peripherals that may be written to, a device's number then a peripheral's.</summary>
    public ushort[] Writable { get; init; } = [];

    /// <summary>What the arbiter says it is, and how many channels and peripherals it has.</summary>
    public uint VersionNumber { get; private set; }
    public uint Channels { get; private set; }
    public int Peripherals { get; private set; }

    /// <summary>The registers written since the start.</summary>
    public int Writes { get; private set; }

    /// <summary>The reads asked of the bus, the transfers that did not end well, and how the last of these ended and where.</summary>
    public int Reads { get; private set; }
    public int Failures { get; private set; }
    public SpmiStatus LastFailure { get; private set; }
    public ushort LastFailedAddress { get; private set; }

    /// <summary>Reads which channel is whose. Nothing is asked of the bus yet.</summary>
    /// <returns>Null once the bus can be read; else why it cannot.</returns>
    public string? Start()
    {
        _log.Stage("spmi: reading the arbiter");
        VersionNumber = _core.Read32(Version);
        if (VersionNumber is < FifthVersion or >= SeventhVersion)
        {
            return $"arbiter of another version ({VersionNumber:X})";
        }

        Channels = _core.Read32(Features) & ChannelCountMask;
        _log.Stage($"spmi: version {VersionNumber:X}, {Channels} channels");
        if (Channels is 0 or > MostChannels)
        {
            return $"arbiter with {Channels} channels";
        }

        for (uint channel = 0; channel < Channels; channel++)
        {
            uint entry = _core.Read32(ChannelTable + (channel * RegisterBytes));
            if (entry == 0)
            {
                continue;
            }

            uint peripheral = (entry >> PeripheralShift) & PeripheralMask;
            uint owner = _configuration.Read32(OwnerTable + (channel * RegisterBytes)) & OwnerMask;
            if (_channelOf[peripheral] == NoChannel)
            {
                Peripherals++;
                _channelOf[peripheral] = (short)channel;
                _isOwn[peripheral] = owner == _environment;
            }
            else if (owner == _environment)
            {
                _channelOf[peripheral] = (short)channel;
                _isOwn[peripheral] = true;
            }
        }

        _log.Stage($"spmi: {Peripherals} peripherals");
        return Peripherals == 0 ? "arbiter with no peripheral" : null;
    }

    /// <inheritdoc/>
    public SpmiStatus Read(byte slave, ushort address, Span<byte> read)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slave, MostSlaves);
        ArgumentOutOfRangeException.ThrowIfZero(read.Length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(read.Length, ISpmiBus.MostBytes);
        int register = address % ISpmiBus.PeripheralBytes;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(register + read.Length, ISpmiBus.PeripheralBytes, nameof(address));

        Reads++;
        return Counted(address, Ask(PeripheralAt(slave, address), register, read));
    }

    /// <inheritdoc/>
    public bool Owns(byte slave, ushort address)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slave, MostSlaves);
        return _isOwn[PeripheralAt(slave, address)];
    }

    /// <inheritdoc/>
    public SpmiStatus Write(byte slave, ushort address, byte value)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slave, MostSlaves);
        return Counted(address, Tell(PeripheralAt(slave, address), address % ISpmiBus.PeripheralBytes, value));
    }

    private static int PeripheralAt(byte slave, ushort address)
    {
        return (slave * ISpmiBus.PeripheralBytes) + (address / ISpmiBus.PeripheralBytes);
    }

    private SpmiStatus Counted(ushort address, SpmiStatus status)
    {
        if (status != SpmiStatus.Done)
        {
            Failures++;
            LastFailure = status;
            LastFailedAddress = address;
        }

        return status;
    }

    private SpmiStatus Tell(int peripheral, int register, byte value)
    {
        if (Writers is not IRegisters writers || Array.IndexOf(Writable, (ushort)peripheral) < 0)
        {
            return SpmiStatus.Denied;
        }

        int channel = _channelOf[peripheral];
        if (channel == NoChannel)
        {
            return SpmiStatus.NoPeripheral;
        }

        // Another processor's channel is that processor's to write on.
        if (!_isOwn[peripheral])
        {
            return SpmiStatus.Denied;
        }

        Writes++;
        uint at = (uint)channel * WriterBytes;
        writers.Write32(at + FirstWritten, value);
        writers.Write32(at + Command, (WriteLong << OperationShift) | ((uint)register << RegisterShift));
        return WaitFor(writers, at + Status);
    }

    private SpmiStatus Ask(int peripheral, int register, Span<byte> read)
    {
        int channel = _channelOf[peripheral];
        if (channel == NoChannel)
        {
            return SpmiStatus.NoPeripheral;
        }

        uint at = (_environment * EnvironmentBytes) + ((uint)channel * ChannelBytes);
        _channels.Write32(at + Command, (ReadLong << OperationShift) | ((uint)register << RegisterShift) | (uint)(read.Length - 1));
        SpmiStatus status = WaitFor(_channels, at + Status);
        if (status != SpmiStatus.Done)
        {
            return status;
        }

        // Four bytes a register, the first in the lowest byte.
        uint data = 0;
        for (int i = 0; i < read.Length; i++)
        {
            int place = i % (int)RegisterBytes;
            if (place == 0)
            {
                data = _channels.Read32(at + (i == 0 ? FirstData : SecondData));
            }

            read[i] = (byte)(data >> (place * 8));
        }

        return SpmiStatus.Done;
    }

    private SpmiStatus WaitFor(IRegisters channels, uint statusRegister)
    {
        for (int waited = 0; waited < MostMicroseconds; waited++)
        {
            uint status = channels.Read32(statusRegister);
            if ((status & StatusDone) != 0)
            {
                return (status & StatusDenied) != 0 ? SpmiStatus.Denied
                    : (status & StatusFailed) != 0 ? SpmiStatus.Failed
                    : (status & StatusDropped) != 0 ? SpmiStatus.Dropped
                    : SpmiStatus.Done;
            }

            _delay.Wait(1);
        }

        return SpmiStatus.Timeout;
    }
}
