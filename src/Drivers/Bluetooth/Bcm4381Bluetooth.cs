using System;
using System.Text;
using GlieseOS.Drivers.Bluetooth.Link;
using GlieseOS.Drivers.Serial;

namespace GlieseOS.Drivers.Bluetooth;

/// <summary>
/// The Bluetooth half of the watch's radio chip, a Broadcom (now Synaptics) 4381: turned on,
/// asked what it is, given its firmware, then asked again.
/// <para>
/// The chip runs a program of its own from its memory that is never erased. Its firmware is a
/// correction of that program: a list of commands that write pieces of it in the chip's
/// memory, then one that starts it. The chip starts again with it, at the speed it had when
/// it was turned on.
/// </para>
/// </summary>
internal sealed class Bcm4381Bluetooth
{
    // The commands every controller has.
    private const ushort Reset = 0x0C03;
    private const ushort ReadName = 0x0C14;
    private const ushort ReadVersion = 0x1001;
    private const ushort ReadAddress = 0x1009;

    // Broadcom's own.
    private const ushort SetSpeed = 0xFC18;
    private const ushort PrepareForFirmware = 0xFC2E;
    private const ushort WriteMemory = 0xFC4C;
    private const ushort StartFirmware = 0xFC4E;

    private const uint FirstSpeed = 115200;

    /// <summary>The speeds tried for the firmware and after it, the watch's own first. All are ones the watch's own system knows to ask for.</summary>
    private static readonly uint[] s_fastSpeeds = [3000000, 2000000, 1500000, 1000000];

    private const uint OffMicroseconds = 30000;

    /// <summary>What the watch's own system waits after it turned the chip on.</summary>
    private const uint StartMicroseconds = 120000;
    private const uint ResetMicroseconds = 100000;
    private const uint PrepareMicroseconds = 50000;
    private const uint RestartMicroseconds = 250000;
    private const uint SpeedMicroseconds = 10000;

    private const uint FirstAnswerMicroseconds = 500000;
    private const uint AnswerMicroseconds = 2000000;

    /// <summary>A command of the firmware's file before its parameters: its number in two bytes, their length.</summary>
    private const int RecordHeader = 3;

    private const int VersionLength = 8;
    private const int AddressLength = LinkAddress.Length;

    private readonly ISerialLine _line;
    private readonly ISerialDevicePower _power;
    private readonly IDelay _delay;
    private readonly IDriverLog _log;
    private readonly Func<ulong> _now;
    private readonly HciPort _port;

    /// <param name="access">The line the chip is on, and the pins it is turned on with.</param>
    /// <param name="now">The time, in microseconds since any moment.</param>
    public Bcm4381Bluetooth(SerialAccess access, IDelay delay, IDriverLog log, Func<ulong> now)
    {
        _line = access.Line;
        _power = access.Power;
        _delay = delay;
        _log = log;
        _now = now;
        _port = new HciPort(access.Line, delay);
    }

    public ISerialLine Line => _line;

    public ISerialDevicePower Power => _power;

    public HciPort Port => _port;

    /// <summary>What the chip said it is as it was turned on, and with its firmware.</summary>
    public BluetoothVersion? VersionAtStart { get; private set; }

    public BluetoothVersion? Version { get; private set; }

    /// <summary>The names it gives itself, before and with its firmware.</summary>
    public string NameAtStart { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    /// <summary>The address it gives itself, its lowest byte first; empty until its firmware runs.</summary>
    public byte[] Address { get; private set; } = [];

    /// <summary>The try that got the chip's first answer, from 1; 0 when none did.</summary>
    public int AnsweredTry { get; private set; }

    /// <summary>The commands of the firmware that were taken, and the milliseconds they took.</summary>
    public int FirmwareCommands { get; private set; }

    public uint FirmwareMilliseconds { get; private set; }

    public bool FirmwareRuns { get; private set; }

    /// <summary>Why the firmware does not run; null while nothing went wrong.</summary>
    public string? FirmwareFailure { get; private set; }

    /// <summary>Turns the chip on and asks it what it is.</summary>
    /// <returns>Null when it said, else what it did not answer.</returns>
    public string? Start()
    {
        // Named before it is done: a stage whose own text reads the pins would come too late.
        _log.Stage("bt: reading the pins");
        _log.Stage($"bt: pins {_power.Condition}");
        string? failure = FirstAnswer();
        if (failure is not null)
        {
            return $"{failure}, {_line.Condition}";
        }

        failure = Ask(out BluetoothVersion version, out string name);
        if (failure is not null)
        {
            return failure;
        }

        VersionAtStart = version;
        NameAtStart = name;
        _log.Stage($"bt: version {version}");
        _log.Stage($"bt: \"{name}\"");
        return null;
    }

    /// <summary>Gives the chip its firmware, and asks it again what it is.</summary>
    /// <param name="firmware">The firmware's file, as the watch's own system ships it.</param>
    /// <returns>Null when it runs, else the step that did not pass, which <see cref="FirmwareFailure"/> keeps.</returns>
    public string? Load(ReadOnlySpan<byte> firmware)
    {
        FirmwareFailure = LoadAll(firmware);
        FirmwareRuns = FirmwareFailure is null;
        return FirmwareFailure;
    }

    /// <summary>Whether a firmware's file is whole: a list of commands that write memory, ended by the one that starts it.</summary>
    public static bool IsWhole(ReadOnlySpan<byte> firmware, out int commands)
    {
        commands = 0;
        while (firmware.Length >= RecordHeader)
        {
            ushort number = (ushort)(firmware[0] | (firmware[1] << 8));
            int length = RecordHeader + firmware[2];
            if (length > firmware.Length || (number != WriteMemory && number != StartFirmware))
            {
                return false;
            }

            commands++;
            firmware = firmware[length..];
            if (number == StartFirmware)
            {
                return firmware.IsEmpty;
            }
        }

        return false;
    }

    /// <summary>
    /// Turns the chip on and has it answer something. A first try that fails is followed by
    /// others that each change one thing: the question alone again, then the chip turned off
    /// and on with the line open before it starts. It then reads that somebody is ready as it
    /// starts, which has a chip of this family wait for a firmware and find the speed by itself.
    /// </summary>
    private string? FirstAnswer()
    {
        _log.Stage("bt: turning the chip off");
        TurnOff();
        _log.Stage("bt: turning the chip on");
        _power.On();
        _delay.Wait(StartMicroseconds);
        _log.Stage($"bt: on, pins {_power.Condition}");
        string? failure = OpenAt(FirstSpeed);
        if (failure is not null)
        {
            return failure;
        }

        _log.Stage($"bt: asking, {_line.Condition}");
        failure = Restart(FirstAnswerMicroseconds);
        for (int next = 2; failure is not null && next <= 3; next++)
        {
            _log.Stage($"bt: {failure}, try {next}");
            _log.Stage($"bt: {_line.Condition}, noise {_port.Noise}");
            if (next == 3)
            {
                TurnOff();
                failure = OpenAt(FirstSpeed);
                if (failure is not null)
                {
                    return failure;
                }

                _power.On();
                _delay.Wait(StartMicroseconds);
            }

            AnsweredTry = next;
            failure = Restart(FirstAnswerMicroseconds);
        }

        if (failure is not null)
        {
            AnsweredTry = 0;
            return failure;
        }

        AnsweredTry = Math.Max(AnsweredTry, 1);
        return null;
    }

    private void TurnOff()
    {
        _line.Rest();
        _power.Off();
        _delay.Wait(OffMicroseconds);
    }

    private string? OpenAt(uint bitsPerSecond)
    {
        _port.Forget();
        return _line.Open(bitsPerSecond);
    }

    /// <summary>Has the chip forget everything it was told but its firmware.</summary>
    private string? Restart(uint waitMicroseconds)
    {
        string? failure = _port.Command(Reset, [], waitMicroseconds);
        if (failure is null)
        {
            _delay.Wait(ResetMicroseconds);
        }

        return failure;
    }

    private string? Ask(out BluetoothVersion version, out string name)
    {
        version = default;
        name = string.Empty;
        string? failure = _port.Command(ReadVersion, [], AnswerMicroseconds);
        if (failure is not null)
        {
            return failure;
        }

        ReadOnlySpan<byte> said = _port.Answer;
        if (said.Length < VersionLength)
        {
            return $"version of {said.Length} bytes";
        }

        version = new BluetoothVersion(said[0], Word(said, 1), Word(said, 6), Word(said, 4));
        failure = _port.Command(ReadName, [], AnswerMicroseconds);
        if (failure is not null)
        {
            return failure;
        }

        said = _port.Answer;
        int end = said.IndexOf((byte)0);
        name = Encoding.ASCII.GetString(end < 0 ? said : said[..end]);
        return null;
    }

    private string? LoadAll(ReadOnlySpan<byte> firmware)
    {
        if (!IsWhole(firmware, out int commands))
        {
            return "the firmware's file is not whole";
        }

        string? failure = GoFaster();
        if (failure is not null)
        {
            return failure;
        }

        _log.Stage($"bt: firmware, {firmware.Length} bytes at {_line.BitsPerSecond / 1000} kbit/s");
        ulong start = _now();
        failure = _port.Command(PrepareForFirmware, [], AnswerMicroseconds);
        if (failure is not null)
        {
            return failure;
        }

        _delay.Wait(PrepareMicroseconds);
        while (!firmware.IsEmpty)
        {
            ushort number = (ushort)(firmware[0] | (firmware[1] << 8));
            int length = RecordHeader + firmware[2];
            failure = _port.Command(number, firmware[RecordHeader..length], AnswerMicroseconds);
            if (failure is not null)
            {
                return $"{failure}, command {FirmwareCommands + 1} of {commands}, {_line.Condition}";
            }

            FirmwareCommands++;
            firmware = firmware[length..];
        }

        FirmwareMilliseconds = (uint)((_now() - start) / 1000);
        _log.Stage($"bt: {FirmwareCommands} commands in {FirmwareMilliseconds} ms, starting it");

        // The chip starts again, and is back to the speed it was turned on at.
        _delay.Wait(RestartMicroseconds);
        failure = OpenAt(FirstSpeed) ?? Restart(AnswerMicroseconds);
        if (failure is not null)
        {
            return $"{failure} by the firmware, {_line.Condition}";
        }

        failure = GoFaster();
        if (failure is not null)
        {
            return failure;
        }

        failure = Ask(out BluetoothVersion version, out string name);
        if (failure is not null)
        {
            return failure;
        }

        Version = version;
        Name = name;
        _log.Stage($"bt: version {version}");
        _log.Stage($"bt: \"{name}\"");
        failure = _port.Command(ReadAddress, [], AnswerMicroseconds);
        if (failure is not null)
        {
            return failure;
        }

        ReadOnlySpan<byte> address = _port.Answer;
        if (address.Length < AddressLength)
        {
            return $"address of {address.Length} bytes";
        }

        Address = address[..AddressLength].ToArray();
        _log.Stage($"bt: address {new LinkAddress(false, Address)}, {_line.BitsPerSecond / 1000} kbit/s");
        return null;
    }

    /// <summary>
    /// Has the chip, then the line, change to the fastest speed both can run at. The chip
    /// answers at the old one, then changes. One it refuses is left for the next.
    /// </summary>
    private string? GoFaster()
    {
        Span<byte> asked = stackalloc byte[6];
        for (int i = 0; i < s_fastSpeeds.Length; i++)
        {
            uint speed = s_fastSpeeds[i];
            if (!_line.CanRun(speed))
            {
                continue;
            }

            // Two bytes that are not used, then the speed, its low byte first.
            asked[0] = 0;
            asked[1] = 0;
            for (int place = 0; place < 4; place++)
            {
                asked[2 + place] = (byte)(speed >> (8 * place));
            }

            string? failure = _port.Command(SetSpeed, asked, AnswerMicroseconds);
            if (failure is not null)
            {
                _log.Stage($"bt: {speed / 1000} kbit/s: {failure}");
                continue;
            }

            failure = OpenAt(speed);
            _delay.Wait(SpeedMicroseconds);
            return failure;
        }

        return null;
    }

    private static ushort Word(ReadOnlySpan<byte> bytes, int at)
    {
        return (ushort)(bytes[at] | (bytes[at + 1] << 8));
    }
}
