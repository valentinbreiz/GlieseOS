using System;
using System.Diagnostics;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.System.Network;
using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The driver of the Pixel Watch 3's WiFi chip over Cosmos's driver kit, as far as it goes
/// yet: it reaches the chip behind its SDIO card and reads what it is, gives it the
/// firmware the build holds, asks the firmware what it is and which address it has, has it
/// look once for the networks around, and joins the one the build names when it names one
/// (<see cref="Bcm4381"/>). The chip is then the kernel's network card
/// (<see cref="WifiInterface"/>); who asks for an address on that network is not the
/// driver's to say.
/// <see cref="Probe"/> runs in thread context.
/// </summary>
[Driver]
internal sealed class Bcm4381Driver : Driver
{
    private readonly DeviceMatch[] _matches = [SdioMatch.Vendor(Bcm4381.Vendor)];

    /// <inheritdoc/>
    public override string Name => nameof(Bcm4381Driver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Reaches the chip, reads what it is, starts its firmware, looks for networks, joins the build's and gives the kernel its card.</summary>
    /// <param name="binding">The card's node and the kit's facilities for it.</param>
    /// <returns>Bound when it is the watch's chip, whatever its firmware does; failed with the step that did not pass.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        KitHost host = new(binding, DriverTrace.Wifi);
        SdioCard card = binding.Node.Access<SdioCard>();
        Bcm4381 chip = new(card, host, host, Stopwatch.GetTimestamp);
        string? failure = chip.Start();
        if (failure is not null)
        {
            WifiStatus.Problem = WithLoss(card, failure);
            return ProbeResult.Failed(failure);
        }

        // The node is bound from here whatever the firmware does: what the chip read, and
        // why its firmware does not run, stay on the node for whoever looks. A node whose
        // driver failed keeps nothing.
        binding.DriverState = chip;
        WifiFirmware? firmware = WifiFirmwareFiles.Load();
        if (firmware is null)
        {
            return StopAt(host, "bcm", "no firmware in this build");
        }

        failure = chip.StartFirmware(firmware);
        if (failure is not null)
        {
            return StopAt(host, "bcm", WithLoss(card, failure));
        }

        failure = chip.LookForNetworks();
        if (failure is not null)
        {
            return StopAt(host, "wl", failure);
        }

        // A build that names no network joins none. One whose file does not read says what it lacks.
        WifiKnownNetwork? known = WifiNetworkFile.Load(out string why);
        if (known is null)
        {
            if (why.Length != 0)
            {
                return StopAt(host, "join", why);
            }

            WifiStatus.Problem = "this build names no network";
            return ProbeResult.Bound;
        }

        WifiStatus.Network = WifiNetwork.Printable(known.Name);
        failure = chip.Join(known);
        if (failure is not null)
        {
            return StopAt(host, "join", failure);
        }

        if (!NetworkManager.IsEnabled)
        {
            return StopAt(host, "net", "network support is compiled out");
        }

        failure = WifiInterface.Publish(binding, chip, chip.Station!, host);
        if (failure is not null)
        {
            return StopAt(host, "net", failure);
        }

        host.Stage("net: the kernel's card");
        return ProbeResult.Bound;
    }

    /// <summary>
    /// A failure with what the controller read of the last command it lost, when it lost one:
    /// a watch that is on no network has no other way to tell.
    /// </summary>
    private static string WithLoss(SdioCard card, string failure)
    {
        return card.FailureCount == 0 ? failure : $"{failure}, {card.LastLoss}";
    }

    /// <summary>Says why the chip goes no further, to the log and to the screens that show the network. Its node stays bound.</summary>
    private static ProbeResult StopAt(KitHost host, string part, string why)
    {
        host.Stage($"{part}: {why}");
        WifiStatus.Problem = why;
        return ProbeResult.Bound;
    }
}
