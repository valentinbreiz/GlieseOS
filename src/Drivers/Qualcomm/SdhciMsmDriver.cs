using System;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Platform;
using GlieseOS.Drivers.Power;
using GlieseOS.Drivers.Sdio;
using GlieseOS.Drivers.Wifi;

namespace GlieseOS.Drivers.Qualcomm;

/// <summary>
/// The driver of an SD controller of the SW5100 with an SDIO chip soldered on it, over
/// Cosmos's driver kit: it brings the bus up (<see cref="Sw5100SdioBus"/>), finds the card and
/// publishes it as a child node, named by who made it, for the chip's own driver to bind.
/// <para>
/// Its node has three memory windows, in the order an I2C bus's node has its own: the
/// controller, the clock controller and the pin controller. Its access object is the
/// machine's <see cref="SdhciMsmBoard"/>. <see cref="Probe"/> runs in thread context on the
/// kit's worker, or on the thread that starts the drivers when the kernel has none.
/// </para>
/// </summary>
[Driver]
internal sealed class SdhciMsmDriver : Driver
{
    /// <summary>The string the watch's own device tree names such a controller with.</summary>
    public const string Compatible = "qcom,sdhci-msm-v5";

    /// <summary>The places of the node's memory windows.</summary>
    public const int HostResource = 0;
    public const int ClocksResource = 1;
    public const int PinsResource = 2;

    private readonly DeviceMatch[] _matches = [PlatformMatch.Compatible(Compatible)];

    /// <inheritdoc/>
    public override string Name => nameof(SdhciMsmDriver);

    /// <inheritdoc/>
    public override ReadOnlySpan<DeviceMatch> Matches => _matches;

    /// <summary>Brings the bus up and publishes the card found on it.</summary>
    /// <param name="binding">The controller's node and the kit's facilities for it.</param>
    /// <returns>Bound with the card published; declined for a node with no board description; failed with the step that did not pass.</returns>
    public override ProbeResult Probe(DeviceBinding binding)
    {
        if (!binding.Node.TryGetAccess(out SdhciMsmBoard? board))
        {
            return ProbeResult.Declined("no pins on the node");
        }

        // The node's windows are only mapped here: nothing is read before the bus's own
        // start, which sets the clocks first.
        KitHost host = new(binding, DriverTrace.Wifi);
        Sw5100SdioBus bus = new(
            KitRegisters.Open(binding, HostResource, board.Bench),
            KitRegisters.Open(binding, ClocksResource, board.Bench),
            KitRegisters.Open(binding, PinsResource, board.Bench),
            board,
            host,
            host);
        string? failure = bus.Start();
        if (failure is not null)
        {
            // No card, so no driver of the chip's to say it: the screens that show the network
            // have it from here. A watch that is on none has no other way to tell.
            string? supply = board.SupplyLine == 0 ? null : Pm5100Lines.Current?.Describe(board.SupplyLine);
            WifiStatus.Problem = supply is null ? failure : $"{failure}, {supply}";
            return ProbeResult.Failed(failure);
        }

        binding.DriverState = bus;

        // The node's address is "name@hex": the bus is named by the hex part.
        string address = binding.Node.Identity.Address;
        string name = address.Substring(address.IndexOf('@') + 1);
        SdioCard card = bus.Card;
        binding.PublishChild(new SdioIdentity(name, card.Vendor, card.Device, card.FunctionCount), [], [], card);
        return ProbeResult.Bound;
    }
}
