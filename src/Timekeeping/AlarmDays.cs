using System;

namespace GlieseOS.Timekeeping;

/// <summary>The days of the week an alarm rings on. None is an alarm that rings once.</summary>
[Flags]
internal enum AlarmDays
{
    None = 0,
    Monday = 1,
    Tuesday = 2,
    Wednesday = 4,
    Thursday = 8,
    Friday = 16,
    Saturday = 32,
    Sunday = 64,
    Weekdays = Monday | Tuesday | Wednesday | Thursday | Friday,
    Weekend = Saturday | Sunday,
    EveryDay = Weekdays | Weekend
}
