using System;
using GlieseOS.Drivers.Bench;
using GlieseOS.Drivers.Wifi;

namespace GlieseOS.Tests;

/// <summary>
/// Frames that come several at a time: the firmware's model sends what a join has to say in
/// groups, a frame that lists a length for each frame, then one frame that holds them all,
/// as the watch's own kernel reads them. On the watch the link of a join came that way on
/// three tries of four, and the driver that dropped groups never saw it. How the watch's
/// firmware lays a group out (where the first frame starts, what each is filled up to) is
/// not known: every layout the reading allows is tried.
/// </summary>
internal static class GroupChecks
{
    /// <summary>What ends a join whose link never reached the driver.</summary>
    private const string LetGo = "the access point let the station go (reason 2)";

    /// <summary>The command that reads what the first read left of a group of forty packets: eleven blocks of function 2, at one address.</summary>
    private const uint LongGroupRest = 0x2900000B;

    public static void Run()
    {
        AsTheWatchSentThem();
        Layouts();
        LongGroups();
        GroupsThatDoNotCheck();
        GroupsAskedForAgain();
    }

    /// <summary>Tells the firmware how many of the things a join has to say go together, in order.</summary>
    private static Action<WifiRig> Sizes(params int[] sizes)
    {
        return r =>
        {
            r.Chip.Firmware.GroupSizes.Clear();
            r.Chip.Firmware.GroupSizes.AddRange(sizes);
        };
    }

    private static void AsTheWatchSentThem()
    {
        Check.Case("The link in a group with what the access point answered with, as the watch's firmware sent it on three tries of four");
        WifiRig rig = JoinChecks.Joined(null, out string? failure);
        BcmFrames frames = rig.Wifi.Frames!;
        JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(rig.Chip.Firmware.GroupsGiven == 1 && rig.Chip.Firmware.FramesInGroups == 2, "the firmware sent one group of two frames");
        Check.That(frames.Groups == 1 && frames.GroupFrames == 2 && frames.GroupsBad == 0, $"it was read, and its two frames taken: {frames.Groups} groups, {frames.GroupFrames} frames, {frames.GroupsBad} bad");
        Check.That(frames.LastGroupFrames == 2 && frames.LastGroupLength == 204, $"two frames in 204 bytes: {frames.LastGroupFrames} in {frames.LastGroupLength}");
        Check.That(frames.Dropped == 0 && frames.DroppedSaid.Length == 0 && frames.GroupFault.Length == 0, "nothing was dropped and nothing found wrong");
        Check.Equal("87 3 88 16+ 7 1 0 52 52", rig.Wifi.Station!.JoinEvents, "the two events of the group are among the join's, where they came");
        Check.Equal(1, Program.Count(rig, "join: 87 3 88 16+, 16 ms"), "the link is seen as soon as it is said");
        rig.CheckClean();

        Check.Case("The association's event in that group as well, as on the watch's second try of 26 December at 10:09");
        rig = JoinChecks.Joined(Sizes(1, 1, 3), out failure);
        frames = rig.Wifi.Frames!;
        JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(frames.Groups == 1 && frames.GroupFrames == 3 && frames.LastGroupLength == 296, $"three frames in 296 bytes, more than the first read brings: {frames.GroupFrames} in {frames.LastGroupLength}");
        Check.Equal("87 3 88 16+ 7 1 0 52 52", rig.Wifi.Station!.JoinEvents, "the three events are among the join's, in the order the group held them");
        rig.CheckClean();

        Check.Case("Two groups, as on the first try that failed on the watch: what the firmware asked with and the authentication, then the answer and the link");
        rig = JoinChecks.Joined(Sizes(2, 2), out failure);
        frames = rig.Wifi.Frames!;
        JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(frames.Groups == 2 && frames.GroupFrames == 4 && frames.GroupsBad == 0, $"both are read: {frames.Groups} groups, {frames.GroupFrames} frames");
        Check.Equal("87 3 88 16+ 7 1 0 52 52", rig.Wifi.Station!.JoinEvents, "and the join's events are all there");
        rig.CheckClean();

        Check.Case("Nothing in a group, as on the watch's one try that joined before groups were read");
        rig = JoinChecks.Joined(Sizes(), out failure);
        frames = rig.Wifi.Frames!;
        JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(frames.Groups == 0 && frames.GroupFrames == 0 && frames.LastGroupFrames == 0 && rig.Chip.Firmware.GroupsGiven == 0, "no group was sent and none counted");
        rig.CheckClean();

        Check.Case("Everything in groups of three: events, the access point's messages, what the network broadcasts");
        rig = JoinChecks.Joined(Sizes(3, 3, 3, 3, 3, 3, 3, 3, 3, 3), out failure);
        frames = rig.Wifi.Frames!;
        JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(rig.Chip.Firmware.GroupsGiven == 5 && frames.Groups == 5 && frames.GroupFrames == 15, $"five groups of three: {frames.Groups} groups, {frames.GroupFrames} frames");
        Check.That(rig.Wifi.Station!.PacketsAfterKeys == 6 && rig.Wifi.Station.AddressQuestions == 2, "the six packets the network broadcast came out of two of them");
        rig.CheckClean();

        Check.Case("The access point's first message in a group with two events");
        rig = JoinChecks.Joined(Sizes(1, 1, 1, 1, 1, 1, 1, 3), out failure);
        frames = rig.Wifi.Frames!;
        JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network: a frame of the data kind is taken out of a group as one of the event kind is");
        Check.That(frames.Groups == 1 && frames.GroupFrames == 3 && rig.Wifi.Station!.Handshake!.Firsts == 1, "the message was answered once");
        rig.CheckClean();

        Check.Case("Everything in groups of one");
        rig = JoinChecks.Joined(r => r.Chip.Firmware.GroupsOfOne = true, out failure);
        frames = rig.Wifi.Frames!;
        JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(frames.Groups == rig.Chip.Firmware.GroupsGiven && frames.Groups > 10 && frames.GroupFrames == frames.Groups + 1 && frames.GroupsBad == 0, $"each group is read, the one of two among them: {frames.Groups} groups, {frames.GroupFrames} frames");
        Check.Equal("87 3 88 16+ 7 1 0 52 52", rig.Wifi.Station!.JoinEvents, "and the join's events are all there");
        rig.CheckClean();

        Check.Case("Groups of one whose list gives the frame less room than it takes, within the block read");
        rig = JoinChecks.Joined(
            r =>
            {
                r.Chip.Firmware.GroupsOfOne = true;
                r.Chip.Firmware.GroupSizes.Clear();
                r.Chip.Firmware.GroupOffset = 16;
                r.Chip.Firmware.GroupFault = 16;
            },
            out failure);
        frames = rig.Wifi.Frames!;
        JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network: the watch's own kernel takes such a group, so it is taken");
        Check.That(frames.Groups == rig.Chip.Firmware.GroupsGiven && frames.GroupsBad == 0 && frames.GroupFault.Length == 0, $"none is counted wrong: {frames.Groups} groups, {frames.GroupsBad} bad");
        rig.CheckClean();

        Check.Case("A frame that carries nothing at the end of a group");
        rig = JoinChecks.Joined(r => r.Chip.Firmware.GroupAddsEmpty = true, out failure);
        frames = rig.Wifi.Frames!;
        JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(frames.Groups == 1 && frames.GroupFrames == 3 && frames.Empty == 2, $"it is counted with the frames that carry nothing, as one that comes alone is: {frames.Empty}");
        rig.CheckClean();
    }

    private static void Layouts()
    {
        // Where the first frame starts in the group, what each room is filled up to, whether the
        // group's length is said in whole blocks, and where a frame's content starts in it.
        (int Offset, int Align, bool Whole, int Content)[] layouts =
        [
            (12, 1, false, 12),
            (12, 4, true, 12),
            (12, 32, false, 12),
            (16, 4, false, 12),
            (44, 32, true, 12),
            (12, 4, false, 20),
            (20, 8, true, 16),
            (12, 256, false, 12),
        ];
        foreach ((int offset, int align, bool whole, int content) in layouts)
        {
            Check.Case($"A group whose first frame starts at {offset}, each filled up to a multiple of {align}, {(whole ? "its length said in whole blocks" : "its length said as it is")}, content at {content}");
            WifiRig rig = JoinChecks.Joined(
                r =>
                {
                    Sizes(1, 1, 3)(r);
                    r.Chip.Firmware.GroupOffset = offset;
                    r.Chip.Firmware.GroupAlign = align;
                    r.Chip.Firmware.GroupSaysWholeBlocks = whole;
                    r.Chip.Firmware.AnswerOffset = content;
                },
                out string? failure);
            BcmFrames frames = rig.Wifi.Frames!;
            JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network");
            Check.That(frames.Groups == 1 && frames.GroupFrames == 3 && frames.GroupsBad == 0 && frames.Bad == 0, $"the group is read: {frames.Groups} groups, {frames.GroupFrames} frames, {frames.GroupsBad} bad");
            Check.Equal("87 3 88 16+ 7 1 0 52 52", rig.Wifi.Station!.JoinEvents, "and its events are the join's");
            rig.CheckClean();
        }

        Check.Case("What is kept of a group that says its length in whole blocks");
        WifiRig said = JoinChecks.Joined(
            r =>
            {
                Sizes(1, 1, 3)(r);
                r.Chip.Firmware.GroupSaysWholeBlocks = true;
            },
            out string? why);
        JoinChecks.CheckOn(said, why, 0x58, "the watch is on the network");
        Check.That(said.Wifi.Frames!.LastGroupFrames == 3 && said.Wifi.Frames.LastGroupLength == 512, $"three frames, in the length the group said: {said.Wifi.Frames.LastGroupFrames} in {said.Wifi.Frames.LastGroupLength}");
        said.CheckClean();
    }

    private static void LongGroups()
    {
        Check.Case("A group of five events");
        WifiRig rig = JoinChecks.Joined(Sizes(1, 1, 5), out string? failure);
        BcmFrames frames = rig.Wifi.Frames!;
        JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(frames.Groups == 1 && frames.LastGroupFrames == 5 && frames.LastGroupLength == 480, $"five frames in 480 bytes: {frames.LastGroupFrames} in {frames.LastGroupLength}");
        Check.Equal("87 3 88 16+ 7 1 0 52 52", rig.Wifi.Station!.JoinEvents, "in the order the group held them");
        rig.CheckClean();

        Check.Case("A group longer than any frame that comes alone may be: forty packets of the network's");
        rig = JoinChecks.Joined(
            r =>
            {
                Sizes(1, 1, 2, 1, 1, 1, 1, 1, 40)(r);
                r.Chip.Firmware.PacketsBeforeKeys = 40;
            },
            out failure);
        frames = rig.Wifi.Frames!;
        JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(frames.Groups == 2 && frames.LastGroupFrames == 40 && frames.LastGroupLength == 3052, $"forty frames in 3052 bytes: {frames.LastGroupFrames} in {frames.LastGroupLength}");
        Check.That(rig.Wifi.Station!.OtherPackets == 40 && frames.PacketsGivenUp == 0 && frames.Bad == 0, $"each reached the station: {rig.Wifi.Station.OtherPackets}");
        rig.CheckClean();

        Check.Case("The rest of that group is not read");
        rig = JoinChecks.Joined(
            r =>
            {
                Sizes(1, 1, 2, 1, 1, 1, 1, 1, 40)(r);
                r.Chip.Firmware.PacketsBeforeKeys = 40;
                r.Controller.FailArgument = LongGroupRest;
            },
            out failure);
        frames = rig.Wifi.Frames!;
        JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network");
        Check.That(frames.Bad == 1 && rig.Chip.Firmware.FramesAskedAgain == 1 && rig.Chip.Aborts.Contains(2), $"the group is asked for again, once, as the watch's own kernel asks: {frames.Bad} bad, {rig.Chip.Firmware.FramesAskedAgain} asked again");
        Check.That(frames.Groups == 2 && frames.LastGroupFrames == 40 && rig.Wifi.Station!.OtherPackets == 40, $"and read with the list it came with the first time: {rig.Wifi.Station!.OtherPackets} packets");
        Check.That(frames.GroupsBad == 0 && frames.GroupFault.Length == 0, "a group that did not come through is not one that does not check");
        rig.CheckClean();

        Check.Case("The rest of that group is never read");
        rig = JoinChecks.Joined(
            r =>
            {
                Sizes(1, 1, 2, 1, 1, 1, 1, 1, 40)(r);
                r.Chip.Firmware.PacketsBeforeKeys = 40;
                r.Controller.FailArgument = LongGroupRest;
                r.Controller.FailArgumentTimes = 100;
            },
            out failure);
        frames = rig.Wifi.Frames!;
        JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network all the same: the keys did not come in that group");
        Check.That(frames.Bad == 4 && rig.Chip.Firmware.FramesAskedAgain == 3, $"it is asked for three more times, then given up: {frames.Bad} bad, {rig.Chip.Firmware.FramesAskedAgain} asked again");
        Check.That(frames.Groups == 1 && rig.Wifi.Station!.OtherPackets == 0, "and its packets are lost");
        rig.CheckClean();
    }

    private static void GroupsThatDoNotCheck()
    {
        // What is wrong, what the driver keeps of it, and whether the group is asked for again:
        // a list that makes no sense takes its group with it, as in the watch's own kernel.
        (int Fault, string Kept, bool Again, string What)[] faults =
        [
            (1, "no list", false, "A group that comes with no list of lengths"),
            (2, "list of 5", false, "A list with a byte too many"),
            (3, "list 1: 11", false, "A list that names a length shorter than a frame's headers"),
            (4, "list 0: 23", false, "A list whose first length has no room for the group's headers and a frame's"),
            (5, "is 716, list 204", true, "A group longer than its list says"),
            (6, "1: 5A FFA4", true, "A frame in a group whose two lengths do not agree"),
            (7, "0: 104 in 100", true, "A frame in a group that says it is longer than its room"),
            (8, "1: kind 0", true, "A control message in a group"),
            (9, "1: at 91 of 90", true, "A frame in a group whose content starts past its end"),
            (10, "1: at 11 of 90", true, "A frame in a group whose content starts inside its headers"),
            (11, "starts 101 of 112", true, "A group whose first frame starts past the first length"),
            (13, "list of 0", false, "A list that names no frame"),
            (14, "1: 8 in 144", true, "A frame in a group that says it is shorter than its own headers"),
            (15, "list adds to 65536", false, "A list whose lengths add up to more than a group can say of itself"),
        ];
        foreach ((int fault, string kept, bool again, string what) in faults)
        {
            Check.Case(what);
            WifiRig rig = JoinChecks.Joined(r => r.Chip.Firmware.GroupFault = fault, out string? failure);
            BcmFrames frames = rig.Wifi.Frames!;
            Check.Fails(failure, LetGo, "the link it held never reaches the station, and the access point gives up");
            Check.Equal(kept, frames.GroupFault, "what was wrong is kept");
            Check.That(frames.Groups == 0 && frames.GroupFrames == 0, "no frame is taken out of a group that does not check: not the ones before the wrong one either");
            Check.That(rig.Wifi.Station!.JoinTries == 2 && rig.Chip.Firmware.GroupsGiven == 2, "both access points were tried, a group each");
            if (again)
            {
                Check.That(frames.GroupsBad == 8 && rig.Chip.Firmware.GroupsAskedAgain == 6, $"each group was asked for three more times, then given up: {frames.GroupsBad} bad, {rig.Chip.Firmware.GroupsAskedAgain} asked again");
            }
            else
            {
                Check.That(frames.GroupsBad == 2 && rig.Chip.Firmware.FramesAskedAgain == 0, $"each is counted once, and none asked for again: {frames.GroupsBad} bad, {rig.Chip.Firmware.FramesAskedAgain} asked again");
            }

            Check.That(frames.Dropped == 0 && frames.Bad == 0, "none is counted as a frame of a kind nothing reads, nor as one that did not come through");
            Check.That(rig.Chip.Firmware.LongestReadOfNothing <= 256, $"nothing is read with a length no list gave: the longest read of nothing is {rig.Chip.Firmware.LongestReadOfNothing}");
            Check.That(rig.Wifi.Station.Events > 0 && rig.Wifi.Station.JoinEvents.StartsWith("87 3 ", StringComparison.Ordinal), "the frames that came alone were read all the same");
            rig.CheckClean();
        }

        Check.Case("A group with no list, after one that came with its list");
        WifiRig second = JoinChecks.Joined(
            r =>
            {
                Sizes(2, 2)(r);
                r.Chip.Firmware.GroupFault = 1;
                r.Chip.Firmware.GroupFaultFrom = 1;
            },
            out string? left);
        Check.Fails(left, LetGo, "the link it held never reaches the station");
        Check.That(second.Wifi.Frames!.Groups == 2 && second.Wifi.Frames.GroupFrames == 4, $"the first group of each try was read: {second.Wifi.Frames.Groups} groups, {second.Wifi.Frames.GroupFrames} frames");
        Check.That(second.Wifi.Frames.GroupsBad == 2 && second.Wifi.Frames.GroupFault == "no list", $"the second is not read with the first one's list: {second.Wifi.Frames.GroupsBad} bad, \"{second.Wifi.Frames.GroupFault}\"");
        Check.That(second.Wifi.Station!.JoinEvents.StartsWith("87 3 7 1 0 52 52", StringComparison.Ordinal), $"and nothing of it is taken: {second.Wifi.Station.JoinEvents}");
        second.CheckClean();

        Check.Case("A last frame that says it is longer than its room, and no longer than the blocks the group is read in");
        WifiRig odd = JoinChecks.Joined(r => r.Chip.Firmware.GroupFault = 12, out string? why);
        BcmFrames taken = odd.Wifi.Frames!;
        Check.That(taken.Groups == 2 && taken.GroupFrames == 4 && taken.GroupsBad == 0 && taken.GroupFault.Length == 0, $"the group is taken, as the watch's own kernel takes it, on each access point: {taken.Groups} groups, {taken.GroupsBad} bad");
        Check.That(odd.Wifi.Station!.BadEvents == 2, $"what that frame carries is then for the reader of events to judge: a link six bytes too long is no event that checks: {odd.Wifi.Station.BadEvents} bad, \"{odd.Wifi.Station.LastBad}\"");
        Check.Fails(why, LetGo, "so the link never reaches the station");
        odd.CheckClean();
    }

    private static void GroupsAskedForAgain()
    {
        for (int copies = 1; copies <= 4; copies++)
        {
            Check.Case($"A group that comes right once it was asked for again {copies} time{(copies == 1 ? string.Empty : "s")}");
            int spoiled = copies;
            WifiRig rig = JoinChecks.Joined(
                r =>
                {
                    r.Chip.Firmware.GroupFault = 6;
                    r.Chip.Firmware.GroupCopiesSpoiled = spoiled;
                },
                out string? failure);
            BcmFrames frames = rig.Wifi.Frames!;
            if (copies <= 3)
            {
                JoinChecks.CheckOn(rig, failure, 0x58, "the watch is on the network: the group asked for again was read");
                Check.That(frames.Groups == 1 && frames.GroupFrames == 2 && frames.GroupsBad == copies, $"read once, after {frames.GroupsBad} that did not check");
                Check.Equal(copies, rig.Chip.Firmware.GroupsAskedAgain, "times the firmware was asked for it again");
                Check.Equal("87 3 88 16+ 7 1 0 52 52", rig.Wifi.Station!.JoinEvents, "its events are among the join's, once each");
            }
            else
            {
                Check.Fails(failure, LetGo, "it is asked for three more times and no fourth");
                Check.That(frames.Groups == 0 && frames.GroupsBad == 8 && rig.Chip.Firmware.GroupsAskedAgain == 6, $"the fourth wrong copy is given up, on each access point: asked again {rig.Chip.Firmware.GroupsAskedAgain} times");
            }

            rig.CheckClean();
        }

        Check.Case("Two groups in one join, each right once it was asked for again twice");
        WifiRig both = JoinChecks.Joined(
            r =>
            {
                Sizes(2, 2)(r);
                r.Chip.Firmware.GroupFault = 6;
                r.Chip.Firmware.GroupCopiesSpoiled = 2;
            },
            out string? why);
        JoinChecks.CheckOn(both, why, 0x58, "the watch is on the network: what the first group failed is not held against the second");
        Check.That(both.Wifi.Frames!.Groups == 2 && both.Wifi.Frames.GroupsBad == 4 && both.Chip.Firmware.GroupsAskedAgain == 4, $"each was asked for again twice: {both.Wifi.Frames.GroupsBad} bad, {both.Chip.Firmware.GroupsAskedAgain} asked again");
        both.CheckClean();
    }
}
