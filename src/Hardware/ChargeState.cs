// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Hardware;

/// <summary>What the charger does of the battery: the cases of the "charge-state" enum of apps/sdk/wit/pegasi.wit, in that order.</summary>
internal enum ChargeState
{
    OffCharger,
    Charging,
    Full,
    NotCharging
}
