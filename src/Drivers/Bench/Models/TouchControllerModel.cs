using System;
using System.Collections.Generic;

namespace GlieseOS.Drivers.Bench.Models;

/// <summary>
/// A model of the Novatek NT38350 on its I2C bus: the chip's address, which takes a restart,
/// and the firmware's, with its pages and the registers of the page it reports in. The bench
/// puts fingers on it, and reads back what a driver wrote to it.
/// </summary>
internal sealed class TouchControllerModel : II2cSlave
{
    private const byte ChipAddress = 0x62;
    private const byte FirmwareAddress = 0x01;

    private const byte SelectPage = 0xFF;
    private const ushort EventPage = 0x0200;
    private const byte ReportRegister = 0x00;
    private const byte ResetStateRegister = 0x60;
    private const byte FirmwareInfoRegister = 0x78;

    private const byte RestartFirmware = 0x69;
    private const byte StopFirmware = 0xA5;

    private const byte StateAfterRestart = 0xA0;
    private const byte StateRunning = 0xA3;

    private const int ReportBytes = 17;
    private const int BytesPerFinger = 6;
    private const int FingerCount = 2;
    private const byte RestartedPattern = 0x77;

    private readonly byte[] _report = new byte[ReportBytes];

    private ushort _page;
    private byte _register;
    private byte _resetState = StateRunning;
    private bool _restartedPattern;

    /// <summary>What the firmware says of itself.</summary>
    public byte FirmwareVersion { get; set; } = 4;

    public int MaxX { get; set; } = 408;

    public int MaxY { get; set; } = 408;

    /// <summary>A chip that is not on the bus, and a firmware that answers nothing sensible until it is restarted.</summary>
    public bool Absent { get; set; }

    public bool SilentUntilRestart { get; set; }

    /// <summary>A firmware that never says it runs again once restarted.</summary>
    public bool StuckAfterRestart { get; set; }

    /// <summary>Whether the register the next read starts at is the report's.</summary>
    public bool ReportSelected => _page == EventPage && _register == ReportRegister;

    /// <summary>How many times the chip was told to restart its firmware.</summary>
    public int Restarts { get; private set; }

    /// <summary>
    /// Every transfer the chip took since <see cref="Record"/> was set, as "W address: bytes"
    /// and "R address: count", in order.
    /// </summary>
    public List<string> Transfers { get; } = [];

    public bool Record { get; set; }

    /// <inheritdoc/>
    public bool Answers(byte address)
    {
        return !Absent && (address == ChipAddress || address == FirmwareAddress);
    }

    /// <summary>Puts a finger on the panel, or moves it.</summary>
    /// <param name="finger">The finger's number, 1 or 2.</param>
    /// <param name="moving">Whether the finger was already down: the controller says so.</param>
    public void Touch(int finger, int x, int y, bool moving)
    {
        int at = (finger - 1) * BytesPerFinger;
        _report[at] = (byte)((finger << 3) | (moving ? 2 : 1));
        _report[at + 1] = (byte)(x >> 4);
        _report[at + 2] = (byte)(y >> 4);
        _report[at + 3] = (byte)(((x & 0xF) << 4) | (y & 0xF));
        _report[at + 4] = 10;
        _report[at + 5] = 80;
    }

    /// <summary>Takes a finger off the panel: the controller says once more where it was, as leaving.</summary>
    public void Lift(int finger)
    {
        int at = (finger - 1) * BytesPerFinger;
        _report[at] = (byte)((finger << 3) | 3);
    }

    /// <summary>Makes the report a function page: a gesture or a palm in place of fingers.</summary>
    public void Function(byte function, byte code)
    {
        Array.Clear(_report);
        _report[0] = 30 << 3;
        _report[1] = function;
        _report[2] = code;
    }

    /// <summary>Makes the report a gesture named where a finger's number goes, as a firmware that watches for gestures does.</summary>
    public void Gesture(byte gesture)
    {
        Array.Clear(_report);
        _report[0] = (byte)(gesture << 3);
    }

    /// <summary>Empties the report: nothing on the panel.</summary>
    public void Clear()
    {
        Array.Clear(_report);
    }

    /// <summary>Makes the next report the pattern of a firmware that restarted by itself.</summary>
    public void RestartByItself()
    {
        _restartedPattern = true;
    }

    /// <inheritdoc/>
    public void Write(byte address, ReadOnlySpan<byte> data)
    {
        if (Record)
        {
            Transfers.Add($"W {address:X2}: {Convert.ToHexString(data)}");
        }

        if (address == ChipAddress)
        {
            if (data.Length == 2 && data[0] == 0x00 && data[1] == RestartFirmware)
            {
                Restarts++;
                SilentUntilRestart = false;
                _resetState = StuckAfterRestart ? (byte)0 : StateAfterRestart;
                _page = EventPage;
                Clear();
            }
            else if (data.Length == 2 && data[0] == 0x00 && data[1] == StopFirmware)
            {
                SilentUntilRestart = true;
            }

            return;
        }

        if (data.Length == 3 && data[0] == SelectPage)
        {
            _page = (ushort)((data[1] << 8) | data[2]);
            return;
        }

        if (data.Length > 0)
        {
            _register = data[0];
        }
    }

    /// <inheritdoc/>
    public void Read(byte address, Span<byte> data)
    {
        if (Record)
        {
            Transfers.Add($"R {address:X2}: {data.Length}");
        }

        data.Clear();
        if (address != FirmwareAddress || SilentUntilRestart)
        {
            return;
        }

        for (int i = 0; i < data.Length; i++)
        {
            data[i] = Register((byte)(_register + i));
        }

        if (_page == EventPage && _register == ReportRegister)
        {
            _restartedPattern = false;
        }

        // The firmware goes through its states once restarted, a step a look.
        if (_page == EventPage && _register == ResetStateRegister && _resetState >= StateAfterRestart && _resetState < StateRunning)
        {
            _resetState++;
        }
    }

    private byte Register(byte register)
    {
        if (_page != EventPage)
        {
            return 0;
        }

        if (register < ReportBytes)
        {
            return _restartedPattern && register < BytesPerFinger ? RestartedPattern : _report[register];
        }

        if (register == ResetStateRegister)
        {
            return _resetState;
        }

        return (register - FirmwareInfoRegister) switch
        {
            0 => FirmwareVersion,
            1 => (byte)~FirmwareVersion,
            2 => 12,
            3 => 12,
            4 => (byte)(MaxX >> 8),
            5 => (byte)MaxX,
            6 => (byte)(MaxY >> 8),
            7 => (byte)MaxY,
            _ => 0,
        };
    }
}
