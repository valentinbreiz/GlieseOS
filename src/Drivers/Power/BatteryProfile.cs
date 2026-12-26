namespace GlieseOS.Drivers.Power;

/// <summary>
/// What is known of a battery the 41 mm watch comes with, from its maker's measures of it: the
/// charge it holds, what it resists to a current, and its voltage at rest for how full it is,
/// at 25 degrees. The watch comes with one of two, told apart by a resistor in the battery.
/// </summary>
internal sealed class BatteryProfile
{
    /// <summary>How full the battery is at each of the points below, in percent. They are closer where the voltage falls fast.</summary>
    private static readonly int[] s_percents = [0, 1, 2, 3, 4, 5, 6, 8, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75, 80, 85, 90, 95, 100];

    /// <summary>The voltage at rest at these points, in millivolts, halfway between what it is on a charge and on a discharge.</summary>
    private readonly int[] _millivolts;

    private BatteryProfile(int identifier, int capacity, int milliohms, int[] millivolts)
    {
        Identifier = identifier;
        Capacity = capacity;
        Milliohms = milliohms;
        _millivolts = millivolts;
    }

    /// <summary>The battery with a resistor of 39 kilohms, and the one with 56.</summary>
    public static BatteryProfile First { get; } = new(39, 307, 495, [2965, 3315, 3448, 3525, 3587, 3636, 3670, 3690, 3696, 3724, 3759, 3784, 3803, 3822, 3845, 3872, 3906, 3955, 4016, 4072, 4128, 4188, 4251, 4312, 4367, 4417, 4470]);
    public static BatteryProfile Second { get; } = new(56, 286, 522, [2937, 3288, 3425, 3510, 3570, 3616, 3657, 3690, 3696, 3720, 3752, 3779, 3799, 3816, 3836, 3859, 3886, 3923, 3974, 4029, 4078, 4130, 4185, 4242, 4299, 4353, 4406]);

    /// <summary>The resistor that names the battery, in kilohms.</summary>
    public int Identifier { get; }

    /// <summary>What it holds when it is new, in milliampere-hours.</summary>
    public int Capacity { get; }

    /// <summary>What its voltage loses to a current, in millivolts an ampere.</summary>
    public int Milliohms { get; }

    /// <summary>The battery with that resistor, measured to 15 percent.</summary>
    /// <returns>Null for a resistor that is neither's.</returns>
    public static BatteryProfile? Of(int kilohms)
    {
        return IsNear(kilohms, First.Identifier) ? First : IsNear(kilohms, Second.Identifier) ? Second : null;
    }

    /// <summary>How full the battery is with that voltage at rest, from 0 to 100.</summary>
    public double PercentAt(double millivolts)
    {
        if (millivolts <= _millivolts[0])
        {
            return 0;
        }

        for (int i = 1; i < _millivolts.Length; i++)
        {
            if (millivolts < _millivolts[i])
            {
                double part = (millivolts - _millivolts[i - 1]) / (_millivolts[i] - _millivolts[i - 1]);
                return s_percents[i - 1] + (part * (s_percents[i] - s_percents[i - 1]));
            }
        }

        return 100;
    }

    private static bool IsNear(int kilohms, int identifier)
    {
        return kilohms * 100 >= identifier * 85 && kilohms * 100 <= identifier * 115;
    }
}
