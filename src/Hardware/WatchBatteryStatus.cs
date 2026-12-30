using System;
using GlieseOS.Drivers.Power;
using GlieseOS.Timekeeping;

namespace GlieseOS.Hardware;

/// <summary>
/// The watch's battery as it is at a moment: what a screen shows of it. One is never changed:
/// <see cref="WatchBattery"/> makes another at each reading.
/// </summary>
internal sealed class WatchBatteryStatus
{
    /// <summary>How full it is, from 0 to 100.</summary>
    public required int Percent { get; init; }

    /// <summary>What the power chip said, which the rest comes from.</summary>
    public required BatteryReading Reading { get; init; }

    public bool IsPluggedIn => Reading.IsPluggedIn;

    /// <summary>"79%".</summary>
    public string PercentText => $"{Percent}%";

    /// <summary>"4.19 V".</summary>
    public string VoltageText
    {
        get
        {
            int hundredths = (Reading.Millivolts + 5) / 10;
            return $"{hundredths / 100}.{ClockText.TwoDigits(hundredths % 100)} V";
        }
    }

    /// <summary>"110 mA out", or "340 mA in" when the battery is charged.</summary>
    public string CurrentText
    {
        get
        {
            int milliamperes = (Math.Abs(Reading.Microamperes) + 500) / 1000;
            return milliamperes == 0 ? "0 mA" : $"{milliamperes} mA {(Reading.Microamperes < 0 ? "in" : "out")}";
        }
    }

    /// <summary>What the charger does of it.</summary>
    public string ChargeText
    {
        get
        {
            if (!IsPluggedIn)
            {
                return "off the charger";
            }

            return Reading.ChargerState switch
            {
                ChargerState.Trickle or ChargerState.Precharge or ChargerState.Full or ChargerState.Taper => "charging",
                ChargerState.Done or ChargerState.Inhibited => "full",
                _ => "not charging",
            };
        }
    }
}
