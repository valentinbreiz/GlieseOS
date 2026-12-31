using System;
using System.Diagnostics;
using Cosmos.Kernel.HAL.DriverKit;

namespace GlieseOS.Drivers;

/// <summary>
/// What the driver kit gives a driver's code besides registers: its busy wait and its log,
/// both through the device's binding. A stage goes to the kit's log, which is on the panel
/// while the drivers start, and to <see cref="DriverTrace"/>. Neither is called from an
/// interrupt handler.
/// </summary>
internal sealed class KitHost : IDelay, IDriverLog
{
    private const uint MicrosecondsPerMillisecond = 1000;

    private readonly DeviceBinding _binding;
    private readonly string _topic;

    /// <summary>
    /// Whether <see cref="Pause"/> sleeps, for a driver whose code runs on a thread of its own by
    /// now. While the drivers start it is a busy wait, as <see cref="Wait"/> is.
    /// </summary>
    public bool Sleeps { get; set; }

    /// <param name="topic">What the driver's stages are about, one of <see cref="DriverTrace"/>'s.</param>
    public KitHost(DeviceBinding binding, string topic)
    {
        _binding = binding;
        _topic = topic;
    }

    /// <inheritdoc/>
    public void Wait(uint microseconds)
    {
        _binding.Delay(microseconds);
    }

    /// <inheritdoc/>
    public uint Pause(uint microseconds)
    {
        if (!Sleeps)
        {
            _binding.Delay(microseconds);
            return microseconds;
        }

        long start = Stopwatch.GetTimestamp();
        _binding.Sleep(Math.Max(1, microseconds / MicrosecondsPerMillisecond));
        return Math.Max(microseconds, (uint)Stopwatch.GetElapsedTime(start).TotalMicroseconds);
    }

    /// <inheritdoc/>
    public void Stage(string text)
    {
        _binding.Log(text);
        DriverTrace.Add(_topic, text);
    }
}
