using System;
using System.Collections.Generic;
using System.Diagnostics;
using Cosmos.Kernel.System.Diagnostics;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Machine;
using GlieseOS.Drivers.Rotary;
using GlieseOS.Drivers.Touch;
using GlieseOS.Timekeeping;

namespace GlieseOS.Drivers.Bench;

/// <summary>
/// The bench's finger: the model of the touch controller with a script that touches it. Once
/// the kernel's screen is up it taps the middle of the panel, then drags across it, then turns
/// the crown, holds it until the power menu is there, has a timer ring, and says each step in the kernel's log, where the bench's runner reads it to take its screen dumps.
/// Then it says what it saw, has a phone come to be paired, reads its notifications, turns Bluetooth off and on in Settings and has the phone forgotten, and restarts the machine into fastboot from the menu, which a virtual machine starts again from.
/// The script moves on when a report is read, so it runs on whichever thread reads them.
/// </summary>
internal sealed class ScriptedTouch : II2cSlave
{
    /// <summary>When each step starts, in milliseconds from the moment the screen is up.</summary>
    private const long TapAt = 4000;
    private const long TapLiftAt = 5200;
    private const long DragAt = 9000;
    private const long DragLiftAt = 15000;
    private const long TurnAt = 17000;
    private const long HoldAt = 20000;
    private const long LetGoAt = 21500;
    private const long RingAt = 22500;
    private const long EndAt = 28000;
    private const long StopAt = 30000;
    private const long PhoneAt = 32000;
    private const long PhoneDoneAt = 40000;
    private const long HoldAgainAt = 83000;
    private const long LetGoAgainAt = 84500;
    private const long FastbootAt = 86000;

    /// <summary>How long a tap lasts.</summary>
    private const long TapMilliseconds = 300;

    /// <summary>The length of the timer that rings.</summary>
    private const long TimerMilliseconds = 1000;

    /// <summary>How far the crown turns, a few steps at each report: some five notches.</summary>
    private const int TurnSteps = 100;
    private const int TurnStepsAReport = 4;

    /// <summary>Where the tap lands and where the drag goes, in the controller's range.</summary>
    private const int TapX = 204;
    private const int TapY = 204;
    private const int DragFromX = 70;
    private const int DragToX = 340;
    private const int DragY = 250;

    /// <summary>The button that answers what rings, and the power menu's that restarts into fastboot.</summary>
    private const int StopX = 290;
    private const int StopY = 268;
    private const int FastbootX = 204;
    private const int FastbootY = 284;

    /// <summary>Where a finger starts that pulls a screen aside.</summary>
    private const int EdgeX = 12;

    /// <summary>How far a finger goes that pulls a screen aside, and how long it takes.</summary>
    private const int PullDistance = 200;
    private const long PullMilliseconds = 500;

    /// <summary>
    /// What the finger does with the phone there: a tap, or from the edge a screen pulled aside.
    /// Settings is left, whose first page the drag opened, so the face is back: the phone's last
    /// notification shows, and is dismissed. The other is read in the app Notifications. Then
    /// Settings again: its page of the network, the one of Bluetooth, its switch, off then on, then
    /// the button that forgets the phone and the one that says so.
    /// </summary>
    private static readonly (long At, int X, int Y, string Name)[] s_taps =
    [
        (41000, EdgeX, 204, "apps"),
        (43000, EdgeX, 204, "notification"),
        (47000, 204, 300, "dismissed"),
        (49000, 204, 204, "list"),
        (51000, 204, 345, "app"),
        (54000, 204, 130, "message"),
        (57000, EdgeX, 204, "back"),
        (59000, EdgeX, 204, "left"),
        (61000, 204, 264, "settings"),
        (64000, 204, 304, "network"),
        (67000, 204, 130, "bluetooth"),
        (70000, 320, 130, "off"),
        (73000, 320, 130, "on"),
        (76000, 204, 300, "forget"),
        (79000, 204, 300, "forgotten"),
    ];

    private readonly TouchControllerModel _chip;
    private readonly CrownSensorModel _crown;
    private readonly PowerChipModel _power;
    private readonly VibratorChipModel _vibrator;
    private readonly BenchLedger _ledger;

    private long _armedAt;
    private int _step;
    private bool _moved;
    private int _turned;
    private int _taps;
    private bool _isTapping;
    private int _feltBefore;

    public ScriptedTouch(TouchControllerModel chip, CrownSensorModel crown, PowerChipModel power, VibratorChipModel vibrator, BenchLedger ledger)
    {
        _chip = chip;
        _crown = crown;
        _power = power;
        _vibrator = vibrator;
        _ledger = ledger;
    }

    /// <summary>Whether a phone comes to the watch now, and the link it is to have.</summary>
    public bool PhoneIsNear { get; private set; }

    public LinkSession? Session { get; set; }

    /// <summary>The Bluetooth chip, for what it heard once the phone was there.</summary>
    public BluetoothChipModel? Bluetooth { get; set; }

    /// <inheritdoc/>
    public bool Answers(byte address)
    {
        return _chip.Answers(address);
    }

    /// <inheritdoc/>
    public void Write(byte address, ReadOnlySpan<byte> data)
    {
        _chip.Write(address, data);
    }

    /// <inheritdoc/>
    public void Read(byte address, Span<byte> data)
    {
        if (_chip.ReportSelected)
        {
            Advance();
        }

        _chip.Read(address, data);
    }

    /// <summary>Puts the finger where the script has it now.</summary>
    private void Advance()
    {
        if (_step == 0)
        {
            if (!PointerPlacement.HasPanel)
            {
                return;
            }

            _armedAt = Stopwatch.GetTimestamp();
            _step = 1;
            Say("armed");
            return;
        }

        long now = (Stopwatch.GetTimestamp() - _armedAt) * 1000 / Stopwatch.Frequency;
        switch (_step)
        {
            case 1 when now >= TapAt:
                _chip.Touch(1, TapX, TapY, moving: false);
                _step = 2;
                Say("tap");
                break;
            case 2 when now >= TapLiftAt:
                _chip.Lift(1);
                _step = 3;
                Say("tap done");
                break;
            case 2:
                _chip.Touch(1, TapX, TapY, moving: true);
                break;
            case 3 when now >= DragAt:
                _chip.Touch(1, DragFromX, DragY, moving: false);
                _moved = false;
                _step = 4;
                Say("drag");
                break;
            case 4 when now >= DragLiftAt:
                _chip.Lift(1);
                _step = 5;
                Say("drag done");
                break;
            case 4:
                long along = (now - DragAt) * (DragToX - DragFromX) / (DragLiftAt - DragAt);
                _chip.Touch(1, DragFromX + (int)along, DragY, moving: true);
                if (!_moved && along > (DragToX - DragFromX) / 2)
                {
                    _moved = true;
                    Say("drag half way");
                }

                break;
            case 5 when now >= TurnAt:
                _step = 6;
                Say("turn");
                break;
            case 6 when _turned < TurnSteps:
                _crown.Turn(TurnStepsAReport);
                _turned += TurnStepsAReport;
                break;
            case 6 when now >= HoldAt:
                _power.PressCrown(true);
                _step = 7;
                Say("hold");
                break;
            case 7 when now >= LetGoAt:
                _power.PressCrown(false);
                _step = 8;
                Say("hold done");
                break;
            case 8 when now >= RingAt:
                Timekeeper.Timer.Start(TimerMilliseconds, Timekeeper.Milliseconds);
                _step = 9;
                Say("ring");
                break;
            case 9 when now >= EndAt:
                _step = 10;
                Report();
                break;
            case 10 when now >= StopAt:
                _chip.Touch(1, StopX, StopY, moving: false);
                _step = 11;
                break;
            case 11 when now >= StopAt + TapMilliseconds:
                _chip.Lift(1);
                _step = 12;
                Say("ring done");
                break;
            case 12 when now >= PhoneAt:
                PhoneIsNear = true;
                _feltBefore = _vibrator.Played.Count;
                _step = 13;
                Say("phone");
                break;
            case 13 when now >= PhoneDoneAt:
                if (Session is not null)
                {
                    Say($"phone done: {Session.Same} bytes as they were, {(Session.DiffersAt < 0 ? "none" : $"byte {Session.DiffersAt}")} differs, {(Session.IsOver ? "to the end" : "not to the end")}");
                }

                _step = 14;
                break;
            case 14 when _taps < s_taps.Length:
                TapNext(now);
                break;
            case 14 when now >= HoldAgainAt:
                Say($"asked of the chip: {string.Join(", ", Bluetooth?.AfterSession ?? [])}");
                Say($"told the phone: {Bluetooth?.Told.TrimEnd()}");
                Say($"felt with the phone: {string.Join(", ", _vibrator.Played.GetRange(_feltBefore, _vibrator.Played.Count - _feltBefore))}");
                _power.PressCrown(true);
                _step = 15;
                Say("hold again");
                break;
            case 15 when now >= LetGoAgainAt:
                _power.PressCrown(false);
                _step = 16;
                break;
            case 16 when now >= FastbootAt:
                _chip.Touch(1, FastbootX, FastbootY, moving: false);
                _step = 17;
                Say("fastboot");
                break;
            case 17 when now >= FastbootAt + TapMilliseconds:
                _chip.Lift(1);
                _step = 18;
                break;
        }
    }

    /// <summary>The finger down on the next place of <see cref="s_taps"/>, then up, further on for one that pulls a screen aside.</summary>
    private void TapNext(long now)
    {
        (long at, int x, int y, string name) = s_taps[_taps];
        if (now < at)
        {
            return;
        }

        long length = x == EdgeX ? PullMilliseconds : TapMilliseconds;
        if (now < at + length)
        {
            int along = x == EdgeX ? (int)((now - at) * PullDistance / length) : 0;
            _chip.Touch(1, x + along, y, moving: _isTapping);
            _isTapping = true;
        }
        else if (!_isTapping)
        {
            // No report was read meanwhile: it touches now, and lifts at the next one.
            _chip.Touch(1, x, y, moving: false);
            _isTapping = true;
        }
        else
        {
            _chip.Lift(1);
            _isTapping = false;
            _taps++;
            Say($"page {name}");
        }
    }

    /// <summary>Says what the bench saw up to there.</summary>
    private void Report()
    {
        List<string> nodes = MachineDevices.Describe();
        for (int i = 0; i < nodes.Count; i++)
        {
            Say($"node {nodes[i]}");
        }

        for (int i = 0; i < _ledger.Violations.Count; i++)
        {
            Say($"violation {_ledger.Violations[i]}");
        }

        TouchScreen? screen = TouchScreen.Current;
        string read = screen is null ? "no touchscreen" : $"reports {screen.Reports}, lost {screen.Failures}, read by the {(screen.PolledByKernel ? "kernel's loop" : "kit")}";
        RotarySensor? sensor = RotarySensor.Current;
        Say(sensor is null ? "no crown" : $"crown: {sensor.Forward} steps forward, {sensor.Backward} back, lost {sensor.Failures}, light {sensor.Light}, settings refused {_crown.Refused.Count}");
        Say($"vibrator: restarted {_vibrator.Restarts} times, slept {_vibrator.Sleeps}, vibrated {_vibrator.Played.Count}: {string.Join(", ", _vibrator.Played)}");
        Say($"end: {read}, violations {_ledger.Violations.Count}");
    }

    private static void Say(string text)
    {
        Log.WriteString("[TouchBench] ");
        Log.WriteString(text);
        Log.WriteString("\n");
    }
}
