using GlieseOS.Drivers.Power;

namespace GlieseOS.Hardware;

/// <summary>
/// The device's battery as it is at a moment: what a screen shows of it. One is never changed:
/// <see cref="Battery"/> makes another at each reading.
/// </summary>
internal sealed class BatteryStatus
{
    /// <summary>How full it is, from 0 to 100.</summary>
    public required int Percent { get; init; }

    /// <summary>What the power chip said, which the rest comes from.</summary>
    public required BatteryReading Reading { get; init; }

    public bool IsPluggedIn => Reading.IsPluggedIn;

    /// <summary>"79%".</summary>
    public string PercentText => $"{Percent}%";

    /// <summary>What it gives, to the nearest milliampere, or what it takes when it is under 0.</summary>
    public int Milliamperes => (Reading.Microamperes + (Reading.Microamperes < 0 ? -500 : 500)) / 1000;

    /// <summary>What the charger does of it.</summary>
    public ChargeState Charge
    {
        get
        {
            if (!IsPluggedIn)
            {
                return ChargeState.OffCharger;
            }

            return Reading.ChargerState switch
            {
                ChargerState.Trickle or ChargerState.Precharge or ChargerState.Full or ChargerState.Taper => ChargeState.Charging,
                ChargerState.Done or ChargerState.Inhibited => ChargeState.Full,
                _ => ChargeState.NotCharging,
            };
        }
    }
}
