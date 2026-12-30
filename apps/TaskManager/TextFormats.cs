// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace TaskManager;

/// <summary>How the Task Manager writes a share, a size and a duration.</summary>
internal static class TextFormats
{
    /// <summary>A share in thousandths as a percentage, with one decimal under 10: "0.4%", "12%".</summary>
    public static string Percent(uint thousandths)
    {
        return thousandths < 100 ? $"{thousandths / 10}.{thousandths % 10}%" : $"{thousandths / 10}%";
    }

    /// <summary>Kilobytes as megabytes, rounded, with one decimal under 10: "9.4 MB", "12 MB".</summary>
    public static string Megabytes(uint kilobytes)
    {
        const uint KilobytesInMegabyte = 1024;
        const uint Half = KilobytesInMegabyte / 2;

        uint tenths = ((kilobytes * 10) + Half) / KilobytesInMegabyte;
        return tenths < 100 ? $"{tenths / 10}.{tenths % 10} MB" : $"{(kilobytes + Half) / KilobytesInMegabyte} MB";
    }

    /// <summary>Hours, minutes and seconds: "0:01:05".</summary>
    public static string Clock(uint seconds)
    {
        return $"{seconds / 3600}:{seconds / 60 % 60:D2}:{seconds % 60:D2}";
    }
}
