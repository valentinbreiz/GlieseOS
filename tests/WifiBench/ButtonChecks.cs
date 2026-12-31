using System.Collections.Generic;
using GlieseOS.Shell;

namespace GlieseOS.Tests;

/// <summary>The device's main button: what is a click, what is a hold, and that it is never both.</summary>
internal static class ButtonChecks
{
    private const long Hold = MainButton.HoldMilliseconds;

    public static void Run()
    {
        Check.Case("The main button");
        Check.Equal("click at 110", Played((0, false), (100, true), (110, false), (120, false)), "pressed for a moment");
        Check.Equal($"click at {99 + Hold}", Played((0, false), (100, true), (99 + Hold, true), (99 + Hold, false)), "let go just before it is held");
        Check.Equal($"hold at {100 + Hold}", Played((0, false), (100, true), (99 + Hold, true), (100 + Hold, true), (101 + Hold, true), (9000, true), (9010, false), (9020, false)), "held: once, while it is still down, and no click after");
        Check.Equal("hold at 5000", Played((0, false), (100, true), (5000, true), (5010, false)), "held over a pass that took long");
        Check.Equal($"hold at {Hold + 10}, click at 3010, hold at {5000 + Hold}", Played((0, false), (10, true), (10 + Hold, true), (2000, false), (3000, true), (3010, false), (5000, true), (5000 + Hold, true)), "held, clicked, held again");
        Check.Equal("", Played((0, true), (Hold * 3, true), (Hold * 3, false)), "down as the kernel starts: neither");
        Check.Equal("click at 4010", Played((0, true), (3000, false), (4000, true), (4010, false)), "and it counts once it was let go");
        Check.Equal("", Played((0, false), (Hold * 3, false)), "left alone");
    }

    private static string Played(params (long At, bool IsDown)[] passes)
    {
        MainButton button = new();
        List<string> said = [];
        foreach ((long at, bool isDown) in passes)
        {
            button.Update(isDown, at);
            if (button.IsClicked)
            {
                said.Add($"click at {at}");
            }

            if (button.IsHeld)
            {
                said.Add($"hold at {at}");
            }
        }

        return string.Join(", ", said);
    }
}
