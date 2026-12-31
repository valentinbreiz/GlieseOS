using System.Collections.Generic;
using Cosmos.Kernel.HAL.DriverKit;
using Cosmos.Kernel.HAL.DriverKit.Buses.Synthetic;

namespace GlieseOS.Drivers.Machine;

/// <summary>
/// The devices of the machine the kernel runs on, for Cosmos's driver kit. The kernel
/// publishes one node for a machine it knows, and that machine's description driver
/// publishes the devices beneath it. On any other machine, a virtual one included, nothing is
/// published: no register of the watch's SoC is touched anywhere but on the watch.
/// </summary>
internal static class MachineDevices
{
    /// <summary>The machine's node, null on a machine the kernel does not know.</summary>
    public static DeviceNode? Root { get; private set; }

    /// <summary>Whether the machine is a real Pixel Watch 3: a bench that plays one in a virtual machine is not.</summary>
    public static bool IsPixelWatch3 { get; private set; }

    /// <summary>
    /// Publishes the machine's node when the device tree names a known machine. Call it from
    /// the kernel's constructor: the node is then offered with the rest when Cosmos starts
    /// the drivers, while the kernel's log is still on the panel.
    /// </summary>
    public static void Publish()
    {
        if (DeviceTreeRoot.IsCompatible(PixelWatch3Driver.Compatible))
        {
            IsPixelWatch3 = true;
            Root = SyntheticBus.Publish(PixelWatch3Driver.Key, []);
        }
#if TOUCH_BENCH
        else if (DeviceTreeRoot.IsCompatible(Bench.TouchBenchDriver.Compatible))
        {
            Root = SyntheticBus.Publish(Bench.TouchBenchDriver.Key, []);
        }
#endif
#if WIFI_BENCH
        else if (DeviceTreeRoot.IsCompatible(Bench.WifiBenchDriver.Compatible) || DeviceTreeRoot.IsCompatible(Bench.WifiBenchDriver.LostCompatible))
        {
            Root = SyntheticBus.Publish(Bench.WifiBenchDriver.Key, []);
        }
#endif
    }

    /// <summary>Says how each device beneath the machine's node fared, one line a node.</summary>
    public static List<string> Describe()
    {
        List<string> lines = [];
        DeviceNode? root = Root;
        if (root is null)
        {
            lines.Add("no known machine");
            return lines;
        }

        Describe(root, lines);
        return lines;
    }

    /// <summary>
    /// The lines of <see cref="Describe()"/> as a tree: a device is drawn beneath the one whose
    /// driver published it. In ASCII, for the benches' serial log to show it as a terminal does.
    /// </summary>
    public static List<string> DescribeTree()
    {
        List<string> lines = [];
        DeviceNode? root = Root;
        if (root is null)
        {
            lines.Add("no known machine");
            return lines;
        }

        lines.Add(Fared(root));
        DrawChildren(root, string.Empty, lines);
        return lines;
    }

    private static void Describe(DeviceNode node, List<string> lines)
    {
        lines.Add(Fared(node));
        for (int i = 0; i < node.Children.Count; i++)
        {
            Describe(node.Children[i], lines);
        }
    }

    /// <summary>Draws what hangs off a node, each line after the strokes of the branches it is on.</summary>
    private static void DrawChildren(DeviceNode node, string strokes, List<string> lines)
    {
        IReadOnlyList<DeviceNode> children = node.Children;
        for (int i = 0; i < children.Count; i++)
        {
            bool isLast = i == children.Count - 1;
            lines.Add($"{strokes}{(isLast ? "`-- " : "|-- ")}{Fared(children[i])}");
            DrawChildren(children[i], $"{strokes}{(isLast ? "    " : "|   ")}", lines);
        }
    }

    /// <summary>A node with its state, or with why the last driver it was offered to did not take it.</summary>
    private static string Fared(DeviceNode node)
    {
        if (node.State != NodeState.Bound && node.Offers.Count > 0)
        {
            DeviceOffer last = node.Offers[node.Offers.Count - 1];
            return $"{node.Path}: {last.Outcome}, {last.Reason}";
        }

        return $"{node.Path}: {node.State}";
    }
}
