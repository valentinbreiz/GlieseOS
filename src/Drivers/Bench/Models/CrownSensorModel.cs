using System;
using System.Collections.Generic;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of the PixArt PAT9126 on its I2C bus: its registers, of which the settings take a
/// write only while the protection is off, and the motion it counts until it is read. The bench
/// turns the crown in front of it.
/// </summary>
internal sealed class CrownSensorModel : II2cSlave
{
    private const byte Address = 0x75;

    private const byte Product = 0x00;
    private const byte MotionStatus = 0x02;
    private const byte MotionXLow = 0x03;
    private const byte MotionYLow = 0x04;
    private const byte SleepMode = 0x05;
    private const byte Configuration = 0x06;
    private const byte WriteProtection = 0x09;
    private const byte ResolutionX = 0x0D;
    private const byte MotionHigh = 0x12;
    private const byte MotionFormat = 0x19;
    private const byte FrameAverage = 0x17;
    private const byte Bank = 0x7F;

    private const byte Restart = 0x97;
    private const byte Unprotected = 0x5A;
    private const byte TwelveBits = 0x04;
    private const byte Moved = 0x80;

    /// <summary>The most the motion's twelve bits hold, one way.</summary>
    private const int Most = 2047;

    private readonly byte[] _registers = new byte[0x80];
    private byte _register;

    /// <summary>What was counted, and what the last look at the status froze for the three reads after it.</summary>
    private int _turned;
    private int _shown;

    /// <summary>What the sensor says it is, a sensor that is not on the bus, and one that keeps no setting.</summary>
    public byte ProductNumber { get; set; } = 0x31;

    public bool Absent { get; set; }

    public bool KeepsNoSetting { get; set; }

    /// <summary>The registers that take a write and do not acknowledge it: a sensor that restarts is gone before it can.</summary>
    public HashSet<byte> Unacknowledged { get; } = [Configuration];

    /// <summary>The registers that keep what they hold whatever is written.</summary>
    public HashSet<byte> Stubborn { get; } = [];

    /// <summary>How many times the sensor is called for nothing after a restart.</summary>
    public int CallsMissedByRestart { get; set; } = 2;

    private int _missing;

    /// <summary>How bright what it sees is while its laser is lit, and what it said on a watch whose laser was not.</summary>
    public byte Light { get; set; } = 0x48;
    private const byte Dark = 0x05;

    /// <summary>What gives the laser its voltage, null for one that always has it.</summary>
    public PowerLinesModel? Supply { get; set; }

    private bool IsLit => Supply is null || Supply.LaserIsOn;

    public int Restarts { get; private set; }

    /// <summary>The settings written while the protection was on, which the sensor drops.</summary>
    public List<byte> Refused { get; } = [];

    /// <summary>Whether it is set to count as the drivers want it: awake, on twelve bits, finest steps, protected again.</summary>
    public bool IsSet => _registers[SleepMode] == 0xA0 && _registers[MotionFormat] == TwelveBits && _registers[ResolutionX] == 0xFF && _registers[WriteProtection] == 0;

    public byte this[byte register] => _registers[register];

    /// <summary>Turns the crown by that many steps, positive towards the end of a list. The sensor counts them down, as on the watch.</summary>
    public void Turn(int steps)
    {
        // With no light there is nothing to see move.
        _turned -= IsLit ? steps : 0;
    }

    /// <inheritdoc/>
    public bool Answers(byte address)
    {
        if (address != Address || Absent)
        {
            return false;
        }

        if (_missing > 0)
        {
            _missing--;
            return false;
        }

        return true;
    }

    /// <inheritdoc/>
    public bool RefusesLastByte(ReadOnlySpan<byte> data)
    {
        return data.Length > 1 && Unacknowledged.Contains(data[0]);
    }

    /// <inheritdoc/>
    public void Write(byte address, ReadOnlySpan<byte> data)
    {
        _register = data[0];
        if (data.Length < 2)
        {
            return;
        }

        byte value = data[1];
        if (_register == Configuration && value == Restart)
        {
            Restarts++;
            _missing = CallsMissedByRestart;
            Array.Clear(_registers);
            return;
        }

        bool open = _register is Bank or Configuration or WriteProtection;
        if (!open && _registers[WriteProtection] != Unprotected)
        {
            Refused.Add(_register);
            return;
        }

        if (!KeepsNoSetting && !Stubborn.Contains(_register))
        {
            _registers[_register] = value;
        }
    }

    /// <inheritdoc/>
    public void Read(byte address, Span<byte> data)
    {
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = ReadRegister((byte)(_register + i));
        }
    }

    private byte ReadRegister(byte register)
    {
        switch (register)
        {
            case Product:
                return ProductNumber;
            case MotionStatus:
                _shown = Math.Clamp(_turned, -Most, Most);
                _turned -= _shown;
                return _shown == 0 ? (byte)0 : Moved;
            case MotionXLow:
                return (byte)_shown;
            case MotionYLow:
                // The shaft slides a little as it turns: nothing should take it for a turn.
                return 0x05;
            case MotionHigh:
                return (byte)((_shown >> 4) & 0xF0);
            case FrameAverage:
                return IsLit ? Light : Dark;
            default:
                return _registers[register];
        }
    }
}
