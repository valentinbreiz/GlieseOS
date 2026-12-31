using System;
using System.Collections.Generic;
using GlieseOS.Drivers.Bench.Models;
using GlieseOS.Drivers.Sdio;
using GlieseOS.Drivers.Wifi;

namespace GlieseOS.Tests;

/// <summary>
/// The chip is given a firmware and asked what it runs: the drivers against the models of
/// the chip's own bus and of a firmware. The models were written from the same documents as
/// the drivers, and nothing of the watch's chip beyond its first register is known yet: a
/// pass says the drivers hold together, not that the watch's chip takes its firmware.
/// </summary>
internal static class FirmwareChecks
{
    /// <summary>The stages the drivers name after the chip was read, for the bench's firmware on a chip set as the watch's was.</summary>
    private static readonly string[] s_stages =
    [
        "sdio: reading the card's limits",
        "sdio: caps 3 blocks 64 512",
        "sdcc: to 19.2 MHz",
        "bcm: reading the chip's blocks",
        "bcm: table 1810E000, 6 blocks",
        "bcm: sd 18002000 r31 cpu 18030000 r13",
        "bcm: cpu wrapper 18130000 x1",
        "bcm: pmu F000000 3000000 > 1F000000",
        "bcm: ram 740000 280000",
        "bcm: halting the processor",
        "bcm: firmware, 300001 bytes",
        "bcm: firmware kept by the memory",
        "bcm: 5 settings at 9BFFA8",
        "bcm: starting the processor",
        "bcm: fast clock D0 after 3 ms",
        "bcm: function 2",
        "bcm: function 2 ready after 2 ms",
        "bcm: retention 0",
        "bcm: asking the firmware",
        "bcm: mac 00:90:4C:C5:15:39",
        "fw: wl0: Dec 25 2026 00:00:00 version 20.27.1.1 (bench) FWID 01-b0b0cafe",
        "fw: id B0B0CAFE flags 1",
        "clm: 8659 bytes",
        "clm: API: 20.0 Data: bench.8659 Compiler: 1.0",
        "bcm: frames 10 out 10 in 0 bad",
    ];

    /// <summary>
    /// The arguments of commands the checks make fail: the read of the table's first entry,
    /// of the power block's first register, of the SDIO block's control and of what it
    /// signals; the sixth piece of the firmware (32 blocks at 0x5800 of the window) and the
    /// first block of the settings; a frame's first 256 bytes and the 32 that are left of an
    /// answer; and a piece of the regulatory table (a frame of six blocks).
    /// </summary>
    private const uint TableRead = 0x15C00004;
    private const uint PowerBlockRead = 0x154C3804;
    private const uint BusControlRead = 0x15400004;
    private const uint SettingsWrite = 0x9DFF5001;
    internal const uint SignalsRead = 0x15404004;
    private const uint FirmwarePiece = 0x9DB00020;
    private const uint FrameRead = 0x21000100;
    private const uint FrameRestRead = 0x21000020;
    private const uint TablePieceWrite = 0xAD000006;

    public static void Run()
    {
        Starts();
        AsAWatchRead();
        OtherChips();
        OtherCards();
        Speeds();
        LostCommands();
        UnsaidRegisters();
        Tables();
        Memories();
        FirmwaresThatDoNotStart();
        Frames();
        Files();
        Attached();
        Blocks();
        Transfers();
    }

    private static void Starts()
    {
        Check.Case("The chip is given its firmware, which says what it is");
        WifiRig rig = WifiRig.Found();
        int stagesBefore = rig.Log.Lines.Count;
        WifiFirmware firmware = WifiRig.Firmware();
        Check.Null(rig.Wifi.StartFirmware(firmware), "the firmware starts and answers");
        Check.That(rig.Wifi.FirmwareRuns && rig.Wifi.FirmwareFailure is null, "the chip says its firmware runs");
        Check.Equal(string.Join(" | ", s_stages), string.Join(" | ", rig.Log.Lines.GetRange(stagesBefore, rig.Log.Lines.Count - stagesBefore)), "the stages named");

        Check.Equal(19200000u, rig.Clocks.CoreHertz, "the card's clock runs at 19.2 MHz");
        Check.Equal(0x1u, rig.Clocks.ConfigValue & 0x10371F, "the generator: the crystal, undivided, no fraction");
        Check.Equal(19200000u, rig.Bus.ClockHertz, "and the bus says so");
        Check.That(rig.Bus.Card.Capabilities == 0x03 && rig.Bus.Card.LongestBlockOf(1) == 64 && rig.Bus.Card.LongestBlockOf(2) == 512, "the card's limits: several blocks a command, 64 and 512 bytes a block");

        WifiChipBusModel bus = rig.Chip.Bus;
        Check.Equal(0x1F000000u, bus.MostResourcesValue, "two resources are added to what the power block may turn on");
        Check.Equal(0x1B000000u, bus.LeastResourcesValue, "and to what it keeps on");
        Check.Equal(0x7u, bus.IndexValue, "the index register is written 7");
        Check.Equal((byte)0x01, rig.Chip.SleepControlValue, "the card's side of the chip is kept awake");
        Check.Equal((byte)0x02, rig.Chip.WakeControlValue, "and waits for the fast clock when woken");
        Check.Equal(0x280000u, rig.Wifi.Loader!.MemoryLength, "the processor's four banks add up to 2.5 MiB, one of them counted in units of 1 KiB");
        Check.Equal(0x2u, bus.BusControlValue, "a reset of the card resets the chip's bus");
        Check.Equal(256u, rig.Chip.FrameBlockLength, "function 2's blocks are 256 bytes long");
        Check.That(rig.Chip.WatermarkValue == 64 && rig.Chip.DeviceControlValue == 0x10 && rig.Chip.BusyControlValue == 0xC0, "its queue signals at a quarter of a block, either way");

        Check.That(Same(bus.Memory(0, firmware.Image.Length), firmware.Image), "the memory holds the firmware, byte for byte, from its start");
        Check.Equal(0u, Word(bus.Memory((uint)firmware.Image.Length, 4), 0) >> 8, "the three bytes that fill its last word up are 0");
        Check.Equal(Word(firmware.Image, 0), bus.StartWord, "address 0 holds the firmware's first word");
        Check.Equal(string.Join("|", WifiRig.Settings), string.Join("|", rig.Chip.Firmware.Settings), "the firmware found its settings, comments and line ends gone");
        Check.That(bus.TimesLetGo == 1 && bus.TimesHalted == 0, "the processor was let go once, and never stopped while running");
        Check.Equal(0x1u, bus.ProcessorControl, "it runs with its clock on, not forced, and no halt");
        Check.Equal(300001L + 3 + 84 + 4, bus.MemoryBytesWritten, "bytes written to the memory: the firmware, the settings, their length");
        Check.Equal(32, rig.Controller.MostBlocksInACommand, "the firmware went 32 blocks a command");

        Check.Equal(0x00040000u, bus.MailboxDataToChipValue, "the firmware is told the frames are of version 4");
        Check.Equal((byte)0x06, rig.Chip.EnabledFunctions, "functions 1 and 2 are on");
        Check.That(rig.Wifi.Loader.SleepsByItself, "the chip is one that sleeps and wakes by itself");
        Check.Equal((byte)0x02, rig.Chip.ClockValue, "so its fast clock is kept forced");
        Check.Equal((byte)0x08, rig.Chip.CardAbilitiesValue, "the card is told it may answer undecoded commands");
        Check.Equal(0x000000F0u, bus.SignalMaskValue, "and the signals asked for are the firmware's four");
        Check.Equal(0x000000F0u, rig.Wifi.Loader.SignalsAsked, "as the loader says");

        Check.Equal("00:90:4C:C5:15:39", rig.Wifi.AddressText, "the address the firmware gave: the one of its settings");
        Check.Equal(WifiFirmwareModel.VersionLine, rig.Wifi.FirmwareLine, "what the firmware says it is");
        Check.Equal(WifiFirmwareModel.Version, rig.Wifi.FirmwareVersion, "its version");
        Check.Equal(WifiFirmwareModel.Number, rig.Wifi.FirmwareNumber, "the number it keeps of itself in memory");
        Check.Equal("API: 20.0 Data: bench.8659 Compiler: 1.0", rig.Wifi.RegulatoryVersion, "what it says of its regulatory table");
        Check.Equal("cur_etheraddr ver clmload clmload clmload clmload clmload clmload clmload clmver", string.Join(" ", rig.Chip.Firmware.Questions), "what it was asked, in order: the table went in seven pieces");
        Check.That(rig.Chip.Firmware.RegulatoryComplete && Same(rig.Chip.Firmware.Regulatory.ToArray(), firmware.Regulatory), "it holds the table, byte for byte");
        BcmFrames frames = rig.Wifi.Frames!;
        Check.That(frames.Sent == 10 && frames.Read == 10 && frames.Bad == 0 && frames.Dropped == 0 && frames.Resent == 0 && frames.RegisterFailures == 0, "ten frames each way, none lost");
        Check.That(frames.FirmwareIsReady && frames.FirmwareProtocol == 4 && !frames.FirmwareHasStopped, "the firmware said it is ready, with frames of version 4");
        Check.Equal(0xC0u, frames.SignalsSeen, "the chip's waking up, which was not asked for, is not looked at: frames and a word are all that was seen");
        Check.That(rig.Controller.Commands.Contains("53:21000100"), "a frame's first 256 bytes are read at one address and without blocks, which one command of bytes moves");
        Check.Equal(0x18000000u, rig.Chip.Window, "the window is back on the start of the chip's bus");
        Check.That(rig.Bus.Host.Failures == 0 && rig.Bus.Card.FailureCount == 0, "no command failed");
        Check.Equal(0, rig.Chip.Aborts.Count, "and none was stopped");
        rig.CheckClean();
    }

    private static void AsAWatchRead()
    {
        Check.Case("From what a Pixel Watch 3 read, the same stages follow the 25 the watch named");
        WifiRig rig = new();
        WifiWatchState.Apply(rig.Clocks, rig.Pins, rig.Controller, rig.Chip, WifiRig.DataPins[0]);
        Check.Null(rig.Bus.Start(), "the bus starts and the card is found");
        Check.Null(rig.Wifi.Start(), "the chip is the watch's");
        int before = rig.Log.Lines.Count;
        Check.Equal(Program.WatchStagesWithClockLine().Count, before, "stages named so far: the watch's 25 and the line on the clock's line");
        Check.Null(rig.Wifi.StartFirmware(WifiRig.Firmware()), "the firmware starts and answers");

        // The watch's chip had its clock at the first read, and the model set as the watch
        // was has its fast one as soon.
        string[] stages = (string[])s_stages.Clone();
        stages[14] = "bcm: fast clock D0 after 0 ms";
        Check.Equal("bcm: fast clock D0 after 3 ms", s_stages[14], "the stage that differs is the fast clock's");
        Check.Equal(string.Join(" | ", stages), string.Join(" | ", rig.Log.Lines.GetRange(before, rig.Log.Lines.Count - before)), "the stages named after them");
        Check.Equal(0x4221u & 0x1, rig.Clocks.CoreValue & 0x1, "the core clock is still on");
        Check.Equal(19200000u, rig.Clocks.CoreHertz, "at 19.2 MHz");
        rig.CheckClean();
    }

    private static void OtherChips()
    {
        Check.Case("A chip that does not sleep and wake by itself");
        WifiRig rig = Loaded(r => r.Chip.Bus.RetentionValue = 1u << 26, out string? failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(!rig.Wifi.Loader!.SleepsByItself && rig.Log.Mentions("bcm: retention 4000000"), "the power block says so");
        Check.Equal((byte)0x10, rig.Chip.ClockValue, "its clock register is put back: the fast clock asked for, not forced");
        Check.Equal((byte)0x00, rig.Chip.CardAbilitiesValue, "the card is told nothing");
        Check.Equal(0x200000F0u, rig.Chip.Bus.SignalMaskValue, "and the chip waking up stays a signal asked for");
        Check.Equal(0x200000C0u, rig.Wifi.Frames!.SignalsSeen, "which is seen");
        Check.Equal((byte)0x02, rig.Chip.WakeControlValue, "it waits for its fast clock when woken, as any does");
        rig.CheckClean();

        Check.Case("A chip whose power block has no registers of its own");
        rig = Loaded(r => r.Chip.Bus.CommonRevision = 34, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Wifi.Loader!.SleepsByItself, "what it keeps through its sleep is read among the common registers");
        rig.CheckClean();

        Check.Case("A chip with an older SDIO block");
        rig = Loaded(r => r.Chip.Bus.SdioRevision = 11, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.Equal((byte)0x00, rig.Chip.SleepControlValue, "it has no sleep register to write");
        Check.That(rig.Chip.DeviceControlValue == 0 && rig.Chip.BusyControlValue == 0, "nor a busy control");
        Check.Equal((byte)8, rig.Chip.WatermarkValue, "and its watermark is 8, written once frames go");
        rig.CheckClean();

        Check.Case("A chip whose lines are cut off from the card when it is turned on");
        rig = Loaded(null, out failure, before: r => r.Chip.DeviceControlAtStart = 0x08);
        Check.Null(failure, "the firmware starts and answers");
        Check.Equal((byte)0x10, rig.Chip.DeviceControlValue, "the lines are joined again when a clock is asked for");
        rig.CheckClean();

        Check.Case("A chip whose processor is found in reset with its clock bit on");
        rig = Loaded(null, out failure, before: r => r.Chip.Bus.ProcessorClockBitAtStart = true);
        Check.Null(failure, "the firmware starts and answers");
        Check.Equal(0x280000u, rig.Wifi.Loader!.MemoryLength, "its memory was counted once it was out of reset");
        rig.CheckClean();
    }

    private static void OtherCards()
    {
        Check.Case("A card that moves one block a command");
        WifiRig rig = Loaded(r => r.Chip.CardCapabilities = 0x01, out string? failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Chip.BlockCommands == 0 && rig.Controller.MostBlocksInACommand == 1, "no command counted blocks");
        Check.That(rig.Chip.Firmware.RegulatoryComplete, "and a frame longer than a command went in several");
        rig.CheckClean();

        Check.Case("A card whose functions do not say their longest block");
        rig = Loaded(r => r.Chip.NoFunctionTuples = true, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Bus.Card.LongestBlockOf(1) == 0 && rig.Bus.Card.LongestBlockOf(2) == 0 && rig.Log.Mentions("sdio: caps 3 blocks 0 0"), "the limits read 0, and are said");
        rig.CheckClean();

        Check.Case("A card whose function 1 takes 512 bytes without blocks");
        rig = Loaded(r => r.Chip.FunctionOneLongestBlock = 512, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.Equal(32, rig.Controller.MostBlocksInACommand, "the firmware still goes 32 blocks a command");
        rig.CheckClean();

        Check.Case("A card whose function 2 takes no more than 64 bytes without blocks");
        rig = Loaded(r => r.Chip.FunctionTwoLongestBlock = 64, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Chip.Firmware.RegulatoryComplete, "its frames go in blocks");
        rig.CheckClean();
    }

    private static void Speeds()
    {
        Check.Case("A card that does not answer at 19.2 MHz");
        WifiRig rig = Loaded(r => r.Chip.FastestHertz = 400000, out string? failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Log.Mentions("bcm: at 19.2 MHz NoAnswer 0, back") && rig.Log.Mentions("sdcc: to 400 kHz"), "the chip's first register is not read there, and the clock goes back");
        Check.That(rig.Clocks.CoreHertz == 400000 && rig.Bus.ClockHertz == 400000, "the firmware went at 400 kHz");
        Check.Equal(0x2017u, rig.Clocks.ConfigValue & 0x10371F, "the generator has its first setting again");
        Check.That(rig.Clocks.MValue == 0x01 && rig.Clocks.NValue == 0xFC && rig.Clocks.DValue == 0xFB, "and its fraction");
        Check.Equal(6, rig.Bus.Host.Failures, "six commands failed: the read at 19.2 MHz, and the five tries to stop it");
        rig.CheckClean();

        Check.Case("A clock generator that does not take the new setting");
        rig = Loaded(r => r.Clocks.GeneratorNeverSettles = true, out failure);
        Check.Fails(failure, "sd clock generator stuck", "the start stops there");
        Check.That(!rig.Wifi.FirmwareRuns && rig.Wifi.FirmwareFailure == failure, "the chip keeps why its firmware does not run");
        Check.Equal(0, rig.Chip.Bus.TimesLetGo, "the processor was not touched");
    }

    private static void LostCommands()
    {
        Check.Case("The read of the chip's first register at 19.2 MHz does not check");
        WifiRig rig = Loaded(r => r.Controller.FailTransfer = 1, out string? failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Log.Mentions("bcm: at 19.2 MHz BadData 0, back") && rig.Clocks.CoreHertz == 400000, "at 400 kHz");
        Check.Equal("1", string.Join(",", rig.Chip.Aborts), "the card was told to stop function 1's command");
        rig.CheckClean();

        Check.Case("A read of the chip's table does not check");
        rig = Loaded(r => r.Controller.FailArgument = TableRead, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Log.Mentions("bcm: the chip's table failed (BadData, at 1810E000)"), "the log says where the table stopped");
        Check.That(rig.Log.Mentions("sdhc: 53 lost 208000 1F00003 2000 0/1"), "and what the controller read of the command: a check that failed, its one block not moved");
        Check.That(rig.Log.Mentions("sdio: one block a command") && rig.Clocks.CoreHertz == 19200000, "the whole was done again with one block a command, at 19.2 MHz still");
        Check.That(rig.Wifi.Loader!.Cores.Count == 6 && Program.Count(rig, "bcm: table 1810E000, 6 blocks") == 1, "the table read from its start, and said, which it had not been");
        Check.That(rig.Chip.BlockCommands == 0 && rig.Chip.Firmware.RegulatoryComplete, "no command counted blocks, the regulatory table's among them");
        Check.Equal(1, rig.Bus.Host.Failures, "one command failed");
        rig.CheckClean();

        Check.Case("Registers the watch's own kernel does not check");
        rig = Loaded(r => r.Controller.FailArgument = PowerBlockRead, out failure);
        Check.Null(failure, "a register of the power block is not read, and the firmware starts and answers");
        Check.That(rig.Log.Mentions("bcm: pmu 0 0 failed (BadData)") && rig.Clocks.CoreHertz == 19200000, "the log says so, and nothing is done again");
        Check.Equal("1", string.Join(",", rig.Chip.Aborts), "the card was told to stop the command");
        rig.CheckClean();
        rig = Loaded(r => r.Controller.FailArgument = BusControlRead, out failure);
        Check.Null(failure, "the SDIO block's control is not read, and the firmware starts and answers");
        Check.That(rig.Log.Mentions("bcm: bus control failed (BadData)") && rig.Chip.Bus.BusControlValue == 0 && rig.Clocks.CoreHertz == 19200000, "the log says so, and nothing is done again");
        rig.CheckClean();

        Check.Case("The settings are not taken");
        rig = Loaded(r => r.Controller.FailArgument = SettingsWrite, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Log.Mentions("bcm: settings not written (BadData)") && rig.Log.Mentions("bcm: settings read back differ"), "the log says they were not written, and that what was read back differs, as the watch's own kernel reads them back");
        Check.That(rig.Log.Mentions("bcm: no fast clock: the firmware does not start (50)") && rig.Log.Mentions("sdio: one block a command") && rig.Clocks.CoreHertz == 19200000, "a firmware without settings did not start, and the whole was done again, one block a command");
        Check.That(Program.Count(rig, "bcm: ram 740000 280000") == 1 && Program.Count(rig, "bcm: halting the processor") == 2, "what the chip's blocks read is not said a second time, what is done is");
        Check.Equal(string.Join("|", WifiRig.Settings), string.Join("|", rig.Chip.Firmware.Settings), "the firmware found its settings the second time");
        rig.CheckClean();

        Check.Case("A piece of the firmware is not taken");
        rig = Loaded(r => r.Controller.FailArgument = FirmwarePiece, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Log.Mentions("bcm: the firmware stopped at 5800 (BadData)"), "the log says where the firmware stopped");
        Check.That(rig.Log.Mentions("sdhc: 53 lost 208000 1F00003 2000 0/32"), "and what the controller read: a check that failed, none of the 32 blocks moved");
        Check.That(rig.Log.Mentions("sdio: one block a command") && rig.Clocks.CoreHertz == 19200000 && rig.Chip.Bus.TimesLetGo == 1, "it was written again, one block a command, and the processor let go once");
        Check.That(Same(rig.Chip.Bus.Memory(0, WifiRig.ImageLength), WifiRig.Firmware().Image), "the memory holds the firmware, byte for byte");
        Check.Equal(0x18000000u, rig.Chip.Window, "the window is back on the start of the chip's bus");
        rig.CheckClean();

        Check.Case("A piece of the firmware does not check, which shows once it has all gone");
        rig = Loaded(r => { r.Controller.FailArgument = FirmwarePiece; r.Controller.FailsAtTheEnd = true; }, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Log.Mentions("bcm: the firmware stopped at 5800 (BadData)"), "the log says where the firmware stopped");
        Check.That(rig.Log.Mentions("sdhc: 53 lost 208002 1F00003 2000 32/32"), "and that the 32 blocks had all moved when the controller said so");
        Check.That(rig.Clocks.CoreHertz == 19200000 && Same(rig.Chip.Bus.Memory(0, WifiRig.ImageLength), WifiRig.Firmware().Image), "written again, one block a command, the memory holds it byte for byte");
        rig.CheckClean();

        Check.Case("A piece of the firmware never ends");
        rig = Loaded(r => { r.Controller.FailArgument = FirmwarePiece; r.Controller.FailsWithTimeout = true; }, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Log.Mentions("bcm: the firmware stopped at 5800 (NoData)") && rig.Log.Mentions("sdhc: 53 lost 108000 1F00003 2000 0/32"), "the log says how");
        rig.CheckClean();

        Check.Case("A command lost by a card that moves one block a command");
        rig = Loaded(r => { r.Chip.CardCapabilities = 0x01; r.Controller.FailArgument = TableRead; }, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(!rig.Log.Mentions("sdio: one block a command") && rig.Log.Mentions("sdcc: to 400 kHz") && rig.Clocks.CoreHertz == 400000, "there is nothing to take from the blocks: the whole was done again at 400 kHz");
        Check.Equal(1, rig.Bus.Host.Failures, "one command failed");
        rig.CheckClean();

        Check.Case("A command lost by a card found at 400 kHz");
        rig = Loaded(r => { r.Chip.FastestHertz = 400000; r.Controller.FailArgument = FirmwarePiece; }, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Log.Mentions("bcm: the firmware stopped at 5800 (BadData)") && rig.Log.Mentions("sdio: one block a command"), "the whole was done again with one block a command");
        Check.Equal(1, Program.Count(rig, "sdcc: to 400 kHz"), "times the clock was taken to 400 kHz: when the chip did not read at 19.2 MHz");
        rig.CheckClean();

        Check.Case("A bus that moves no more than four bytes a command");
        rig = Loaded(r => { r.Controller.MostDataBytes = 4; r.Controller.FailsWithTimeout = true; }, out failure);
        Check.Fails(failure, "the firmware stopped at 0 (NoData)", "the firmware does not go in");
        Check.That(!rig.Wifi.FirmwareRuns && rig.Chip.Bus.TimesLetGo == 0, "and the processor was never let go");
        Check.Equal(3, Program.Count(rig, "bcm: firmware, 300001 bytes"), "times it was tried");
        Check.That(rig.Log.Mentions("sdhc: 53 lost 108000 1F00003 2000 0/32"), "the first with 32 blocks a command, which the log says of the command lost");
        Check.That(rig.Log.Mentions("sdio: one block a command") && Program.Count(rig, "sdhc: 53 lost 108000 1F00003 2000 0/1") == 2, "then one block a command, said of the second lost and of the third");
        Check.That(rig.Log.Mentions("sdcc: to 400 kHz") && rig.Clocks.CoreHertz == 400000, "the third at 400 kHz");
        Check.Equal(3, rig.Bus.Host.Failures, "commands lost");
        Check.Equal("1,1", string.Join(",", rig.Chip.Aborts), "the card was told to stop function 1's command before each new try");
        Check.That(rig.Log.Mentions("bcm: cpu 21 0 clock 48"), "then the log says the processor is out of reset, halted, its clock on, and what the chip's clock register reads");
        Check.That(rig.Log.Mentions($"bcm: ram word Done, back Done {Word(WifiRig.Firmware().Image, 0):X}"), "and that the memory took one word and gave it back: the firmware's first");
        rig.CheckClean();

        Check.Case("The same bus and a card found at 400 kHz");
        rig = Loaded(r => { r.Chip.FastestHertz = 400000; r.Controller.MostDataBytes = 4; r.Controller.FailsWithTimeout = true; }, out failure);
        Check.Fails(failure, "the firmware stopped at 0 (NoData)", "the firmware does not go in");
        Check.Equal(2, Program.Count(rig, "bcm: firmware, 300001 bytes"), "times it was tried: with blocks, and one block a command");
        Check.That(rig.Log.Mentions("bcm: ram word Done, back Done 900F241F"), "and the memory is asked for one word");
        rig.CheckClean();

        Check.Case("A firmware that is not tried twice for a failure that lost no command");
        rig = Loaded(r => r.Chip.Bus.MemoryKeepsNothing = true, out failure);
        Check.That(failure is not null && Program.Count(rig, "bcm: halting the processor") == 1 && !rig.Log.Mentions("sdio: one block a command"), $"once, and nothing is changed: {failure}");

        Check.Case("The start of a frame is not read");
        rig = Loaded(r => { r.Controller.FailArgument = FrameRead; r.Controller.FailArgumentSkips = 2; }, out failure);
        Check.Null(failure, "the firmware starts and answers");
        BcmFrames frames = rig.Wifi.Frames!;
        Check.That(frames.Bad == 1 && frames.LastLoss == SdioStatus.BadData && rig.Chip.Firmware.FramesAskedAgain == 1, "it is asked for again, once");
        Check.That(rig.Chip.Aborts.Contains(2), "the card was told to stop function 2's command");
        Check.That(rig.Chip.Firmware.RegulatoryComplete && frames.Sent == 10, "and nothing was asked twice");
        Check.Equal(19200000u, rig.Clocks.CoreHertz, "the bus stays at 19.2 MHz");
        rig.CheckClean();

        Check.Case("The rest of a frame is not read");
        rig = Loaded(r => r.Controller.FailArgument = FrameRestRead, out failure);
        Check.Null(failure, "the firmware starts and answers");
        frames = rig.Wifi.Frames!;
        Check.That(frames.Bad == 1 && rig.Chip.Firmware.FramesAskedAgain == 1 && rig.Chip.Aborts.Contains(2), "the whole frame is asked for again, once");
        Check.That(rig.Wifi.AddressText == "00:90:4C:C5:15:39" && frames.Sent == 10, "and its answer read the second time");
        rig.CheckClean();

        Check.Case("A frame is not taken");
        rig = Loaded(r => r.Controller.FailArgument = TablePieceWrite, out failure);
        Check.Null(failure, "the firmware starts and answers");
        frames = rig.Wifi.Frames!;
        Check.That(frames.Resent == 1 && frames.Sent == 10 && rig.Chip.Firmware.FramesTaken == 10, "it is written again, and counted once: the seven after it follow in order");
        Check.That(rig.Chip.Firmware.WritesEnded == 1 && rig.Chip.Aborts.Contains(2), "the chip was told the first one ended there");
        Check.Equal("API: 20.0 Data: bench.8659 Compiler: 1.0", rig.Wifi.RegulatoryVersion, "the question it carried was answered");
        rig.CheckClean();

        Check.Case("A register of the chip's SDIO block is not read while an answer is waited for");
        rig = Loaded(r => { r.Controller.FailArgument = SignalsRead; r.Controller.FailArgumentSkips = 1; }, out failure);
        Check.Null(failure, "the firmware starts and answers");
        frames = rig.Wifi.Frames!;
        Check.That(frames.RegisterFailures == 1 && frames.Bad == 0 && rig.Chip.Firmware.RegulatoryComplete, "the answer is found at the next asking");
        rig.CheckClean();
    }

    private static void UnsaidRegisters()
    {
        Check.Case("A controller that says nothing of the first of the card's limits, as the watch's did once");
        WifiRig rig = WifiRig.Found();
        rig.Controller.UnsaidAnswers = 1;
        Check.Null(rig.Wifi.StartFirmware(WifiRig.Firmware()), "the firmware starts and answers");
        Check.That(rig.Bus.Host.Failures == 1 && rig.Bus.Card.AskedAgain == 1, "one command was lost, and asked again once");
        Check.Equal("sdhc: 52 lost 0 1F00000 1003 0/0", rig.Bus.Card.LastLoss, "what the controller read of it: no status, its line free, the card's answer in the register");
        Check.Equal(0, rig.Bus.Card.FailureCount, "commands that did not go through in the end");
        Check.That(rig.Bus.Card.Capabilities == 0x03 && rig.Clocks.CoreHertz == 19200000 && !rig.Log.Mentions("sdio: one block a command"), "the limits are read, and nothing else is asked of the bus");
        rig.CheckClean();

        Check.Case("The same, twice in a row");
        rig = WifiRig.Found();
        rig.Controller.UnsaidAnswers = 2;
        ulong before = rig.Delay.Total;
        Check.Equal(SdioStatus.Done, rig.Bus.Card.ReadLimits(1), "the limits are read");
        Check.That(rig.Bus.Host.Failures == 2 && rig.Bus.Card.AskedAgain == 2, "two commands were lost, and asked again");
        Check.That(rig.Delay.Total - before >= 202000 && rig.Delay.Total - before <= 210000, $"after the wait for each answer and 1 ms: {(rig.Delay.Total - before) / 1000} ms");
        rig.CheckClean();

        Check.Case("The same, for good");
        rig = WifiRig.Found();
        rig.Controller.UnsaidAnswers = 1000;
        Check.Fails(rig.Wifi.StartFirmware(WifiRig.Firmware()), "the card's limits failed (HostStuck)", "the start stops as the watch's did");
        Check.That(rig.Bus.Host.Failures == 3 && rig.Bus.Card.FailureCount == 1, "after three tries, as the watch's own driver, counted as one command that did not go through");
        rig.CheckClean();

        Check.Case("A register the card does not answer for, once");
        rig = WifiRig.Found();
        rig.Chip.CommandToLose = 1;
        Check.Equal(SdioStatus.Done, rig.Bus.Card.ReadByte(0, 0, out byte revision), "it is read the second time");
        Check.That(revision == 0x43 && rig.Bus.Card.AskedAgain == 1 && rig.Bus.Card.FailureCount == 0, $"as it is: {revision:X}");
        rig.CheckClean();

        Check.Case("A card that refuses a register is not asked again");
        rig = WifiRig.Found();
        int sent = rig.Controller.Commands.Count;
        Check.Equal(SdioStatus.Refused, rig.Bus.Card.ReadByte(5, 0, out _), "function 5, which the card does not have");
        Check.Equal(1, rig.Controller.Commands.Count - sent, "commands sent: a refusal is an answer");

        Check.Case("Each of the commands between the card and its firmware, lost once");
        rig = WifiRig.Started();
        int first = rig.Controller.Commands.Count;
        Check.Null(rig.Wifi.Start(), "the chip is the watch's");
        int last = rig.Controller.Commands.Count;
        int found = 0;
        for (int i = 0; i < last - first; i++)
        {
            rig = WifiRig.Started();
            rig.Controller.UnsaidAnswersSkips = i;
            rig.Controller.UnsaidAnswers = 1;
            found += rig.Wifi.Start() is null && rig.Bus.Host.Failures == 1 && rig.Ledger.Violations.Count == 0 ? 1 : 0;
        }

        Check.Equal(last - first, found, $"times the chip was found all the same, of {last - first}");
    }

    private static void Tables()
    {
        Check.Case("A table with no processor in it");
        WifiRig rig = Loaded(r => r.Chip.Bus.NoProcessor = true, out string? failure);
        Check.Fails(failure, "the chip's table has no processor or bus (6)", "the start stops there, six blocks read and none the processor");
        Check.Equal(0, rig.Chip.Bus.TimesLetGo, "nothing was let go");
        Check.Equal(19200000u, rig.Clocks.CoreHertz, "and nothing is tried again slower: no command was lost");
        rig.CheckClean();

        Check.Case("A table with no end");
        rig = Loaded(r => r.Chip.Bus.TableNeverEnds = true, out failure);
        Check.Fails(failure, "the chip's table at 1810E000: no end before 1810EE00", "the start stops where the table must have ended");
        Check.Equal(0, rig.Wifi.Loader!.Cores.Count, "and no block of it is kept");
        Check.That(
            rig.Log.Mentions("erom 1810E094: 4BF83E01 D084411 213") && rig.Log.Mentions("erom 1810E0A0: 18030005 135 800000")
            && rig.Log.Mentions("erom 1810E0AC: 181300C5 18131185 0") && rig.Log.Mentions("erom 1810E0B8: 0 0 0"),
            "the log names the entries of the last block read, the processor, as they read: twelve of them");
        rig.CheckClean();

        Check.Case("The blocks of the table, as the loader keeps them");
        rig = Loaded(null, out failure);
        Check.Null(failure, "the firmware starts and answers");
        List<string> blocks = [];
        foreach (BcmCore core in rig.Wifi.Loader!.Cores)
        {
            blocks.Add($"{core.Number:X}r{core.Revision}@{core.Registers:X}/{string.Join("+", Array.ConvertAll(core.Wrappers, w => w.ToString("X")))}");
        }

        Check.Equal(
            "800r68@18000000/18100000 812r96@18001000/18101000 829r31@18002000/18102000 840r18@18010000/ 827r38@18012000/ 83Er13@18030000/18130000",
            string.Join(" ", blocks),
            "six: what answers at nothing, the bridge and ARM's default block are none; the processor's wrapper is its master one");
    }

    private static void Memories()
    {
        Check.Case("A processor whose wrapper is not there");
        WifiRig rig = Loaded(r => r.Chip.Bus.NoProcessorWrapper = true, out string? failure);
        Check.That(rig.Log.Mentions("bcm: nothing at the cpu wrapper 18130000"), "the log says so, and the processor is asked all the same, as the watch's own kernel asks it");
        Check.Fails(failure, "the processor says it has no memory (0)", "a processor still in reset says nothing, and the start stops there");
        Check.Equal(0, rig.Chip.Bus.TimesLetGo, "it was never let go");

        Check.Case("A processor with no memory");
        rig = Loaded(r => r.Chip.Bus.NoMemory = true, out failure);
        Check.Fails(failure, "the processor says it has no memory (0)", "the start stops there");
        rig.CheckClean();

        Check.Case("A memory that keeps nothing");
        rig = Loaded(r => r.Chip.Bus.MemoryKeepsNothing = true, out failure);
        Check.Fails(failure, "no fast clock: the firmware does not start (50)", "the firmware does not start");
        Check.That(rig.Log.Mentions("bcm: firmware differs at its start (0000)") && rig.Log.Mentions("bcm: settings read back differ"), "and the log says the memory kept neither the firmware nor the settings");
        Check.That(rig.Log.Mentions("fw: never ran, top 0"), "nor their length");
        rig.CheckClean();

        Check.Case("An address 0 that keeps another word");
        rig = Loaded(r => r.Chip.Bus.StartWordSticks = true, out failure);
        Check.Fails(failure, "address 0 reads DEADBEEF, not", "the start stops before the processor is let go");
        Check.Equal(0, rig.Chip.Bus.TimesLetGo, "it was not");
        Check.That(rig.Bus.Host.Failures == 0 && Program.Count(rig, "bcm: halting the processor") == 1, "no command was lost, and the firmware was written once");
        Check.That(!rig.Log.Lines.Exists(line => line.StartsWith("bcm: ram word", StringComparison.Ordinal) || line.Contains(" lost ", StringComparison.Ordinal)), "so no lost command is said, and the memory is not asked for a word");
        rig.CheckClean();
    }

    private static void FirmwaresThatDoNotStart()
    {
        Check.Case("A firmware that does not start");
        WifiRig rig = WifiRig.Found();
        rig.Chip.Firmware.NeverStarts = true;
        ulong before = rig.Delay.Total;
        string? failure = rig.Wifi.StartFirmware(WifiRig.Firmware());
        Check.Fails(failure, "no fast clock: the firmware does not start (50)", "the start stops at the clock only a firmware brings");
        Check.That(rig.Delay.Total - before >= 1000000 && rig.Delay.Total - before <= 2000000, $"after {(rig.Delay.Total - before) / 1000} ms");
        Check.That(rig.Log.Mentions("fw: never ran, top FFEA0015"), "the top of the memory still holds the settings' length: 21 words");
        Check.That(!rig.Wifi.FirmwareRuns && rig.Wifi.FirmwareFailure == failure && rig.Wifi.Frames is null, "the chip keeps why, and has no frames");
        Check.Equal((byte)0x02, rig.Chip.EnabledFunctions, "function 2 was not turned on");
        rig.CheckClean();

        Check.Case("A firmware that stops on a fault");
        rig = Loaded(r => r.Chip.Firmware.Faults = true, out failure);
        Check.Fails(failure, "no fast clock: the firmware does not start (50)", "the start stops at the clock");
        Check.That(rig.Log.Mentions("fw: fault, flags 401 id B0B0CAFE"), "the log says it ran and stopped on a fault");
        Check.That(rig.Log.Mentions("fw> TRAP 4(23fc30): pc 5550c, lr 1a3b1, sp 23fc88") && rig.Log.Mentions("fw>   r0 0, r1 18000000, r2 dead, r3 beef"), "and what its console ends with");
        rig.CheckClean();

        Check.Case("A firmware that never brings function 2");
        rig = WifiRig.Found();
        rig.Chip.Firmware.NeverReadiesFunctionTwo = true;
        before = rig.Delay.Total;
        failure = rig.Wifi.StartFirmware(WifiRig.Firmware());
        Check.Fails(failure, "function 2 never ready (2)", "the start stops there");
        Check.That(rig.Delay.Total - before >= 3000000 && rig.Delay.Total - before <= 4000000, $"after {(rig.Delay.Total - before) / 1000} ms");
        Check.That(rig.Chip.EnabledFunctions == 0x02 && rig.Chip.ClockValue == 0x10, "function 2 is turned off again and the clock put back");
        Check.That(rig.Log.Mentions("fw: ran, flags 1 id B0B0CAFE"), "the log says the firmware ran");
        rig.CheckClean();
    }

    private static void Frames()
    {
        Check.Case("A firmware that answers nothing");
        WifiRig rig = WifiRig.Found();
        rig.Chip.Firmware.AnswersNothing = true;
        ulong before = rig.Delay.Total;
        string? failure = rig.Wifi.StartFirmware(WifiRig.Firmware());
        Check.Fails(failure, "cur_etheraddr: no answer", "the first question stops the start");
        Check.That(rig.Delay.Total - before >= 2000000 && rig.Delay.Total - before <= 3000000, $"after {(rig.Delay.Total - before) / 1000} ms");
        Check.That(rig.Log.Mentions("bcm: frames 1 out 0 in 0 bad") && rig.Log.Mentions("bcm: signals 80 words 40008 lost 0"), "the log says what went and what the firmware signalled");
        rig.CheckClean();

        Check.Case("A firmware whose last answer comes once more, ahead of each new one");
        rig = Loaded(r => r.Chip.Firmware.RepeatsLastAnswer = true, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.Equal(19, rig.Wifi.Frames!.Read, "frames read: ten answers, nine of them a second time");
        Check.That(rig.Wifi.FirmwareVersion == WifiFirmwareModel.Version && rig.Wifi.AddressText == "00:90:4C:C5:15:39", "an answer to an earlier question is passed over");
        Check.Equal("API: 20.0 Data: bench.8659 Compiler: 1.0", rig.Wifi.RegulatoryVersion, "down to the last question");
        rig.CheckClean();

        Check.Case("A frame whose length does not check");
        rig = Loaded(r => r.Chip.Firmware.FramesToSpoil = 1, out failure);
        Check.Fails(failure, "cur_etheraddr: no answer", "its answer is lost, as on the watch's own kernel");
        Check.That(rig.Wifi.Frames!.Bad == 1 && rig.Chip.Firmware.FramesAskedAgain == 0, "the frame is counted, and not asked for again");
        rig.CheckClean();

        Check.Case("Frames whose content starts further in");
        rig = Loaded(r => r.Chip.Firmware.AnswerOffset = 20, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.Equal("00:90:4C:C5:15:39", rig.Wifi.AddressText, "the address is read where the frame says it is");
        rig.CheckClean();

        Check.Case("An event before the first answer");
        rig = Loaded(r => r.Chip.Firmware.EventBefore = 300, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Wifi.Frames!.Packets == 1 && rig.Wifi.Frames.Dropped == 0 && rig.Wifi.Frames.Read == 11, "the event is read out of the queue, and kept for whoever takes it");
        Check.That(rig.Wifi.Frames.TakePacket() is { Length: 300 } && rig.Wifi.Frames.TakePacket() is null, "whole, and once");
        rig.CheckClean();

        Check.Case("A short event before the first answer");
        rig = Loaded(r => r.Chip.Firmware.EventBefore = 40, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Wifi.Frames!.Packets == 1 && rig.Wifi.Frames.TakePacket() is { Length: 40 }, "kept as well");
        rig.CheckClean();

        Check.Case("A firmware that takes one frame at a time");
        rig = Loaded(r => r.Chip.Firmware.Window = 1, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.Equal(10, rig.Chip.Firmware.FramesTaken, "each frame went once the one before was answered");
        rig.CheckClean();

        Check.Case("A firmware that takes no more frames");
        rig = Loaded(r => r.Chip.Firmware.Window = 0, out failure);
        Check.Null(failure, "the firmware gave its address: it runs");
        Check.That(rig.Log.Mentions("fw: ver: the firmware takes no message") && rig.Log.Mentions("clm: at 0: clmload: the firmware takes no message"), "the log says what was not sent");
        Check.That(rig.Wifi.FirmwareVersion.Length == 0 && rig.Wifi.AddressText == "00:90:4C:C5:15:39", "its version is not known, its address is");
        Check.Equal(1, rig.Chip.Firmware.FramesTaken, "frames the firmware was sent");
        rig.CheckClean();

        Check.Case("A firmware that does not know what it is");
        rig = Loaded(r => r.Chip.Firmware.KnowsNoVersion = true, out failure);
        Check.Null(failure, "the firmware is still up");
        Check.That(rig.Log.Mentions("fw: ver: refused (-23)") && rig.Wifi.FirmwareVersion.Length == 0, "the log says its version was refused, and how");
        Check.That(rig.Chip.Firmware.RegulatoryComplete && rig.Wifi.FirmwareNumber == WifiFirmwareModel.Number, "its table went, and the number it keeps in memory was read");
        rig.CheckClean();

        Check.Case("A firmware that refuses its regulatory table");
        rig = Loaded(r => r.Chip.Firmware.RefusesRegulatory = true, out failure);
        Check.Null(failure, "the firmware is still up");
        Check.That(rig.Log.Mentions("clm: at 0: clmload: refused (-2)") && rig.Wifi.RegulatoryVersion.Length == 0, "the log says the table was refused, and how");
        Check.That(rig.Wifi.FirmwareRuns, "and the chip says its firmware runs");
        rig.CheckClean();
    }

    private static void Files()
    {
        Check.Case("A build with no regulatory table");
        WifiRig rig = WifiRig.Found();
        Check.Null(rig.Wifi.StartFirmware(WifiRig.Firmware(regulatoryLength: 0)), "the firmware starts and answers");
        Check.Equal("cur_etheraddr ver", string.Join(" ", rig.Chip.Firmware.Questions), "nothing is asked about a table");
        rig.CheckClean();

        Check.Case("A regulatory table of one piece exactly");
        rig = WifiRig.Found();
        Check.Null(rig.Wifi.StartFirmware(WifiRig.Firmware(regulatoryLength: 1408)), "the firmware starts and answers");
        Check.That(rig.Chip.Firmware.RegulatoryComplete && rig.Chip.Firmware.Regulatory.Count == 1408 && rig.Chip.Firmware.Questions.Count == 4, "it went in one piece, marked first and last");
        rig.CheckClean();

        Check.Case("A firmware of no byte");
        rig = WifiRig.Found();
        int accesses = rig.Controller.Accesses;
        Check.Fails(rig.Wifi.StartFirmware(WifiRig.Firmware(imageLength: 3)), "no firmware in this build", "nothing is started");
        Check.Equal(accesses, rig.Controller.Accesses, "registers of the controller touched, as before");

        Check.Case("A firmware of one word, and one of one piece exactly");
        rig = WifiRig.Found();
        Check.Null(rig.Wifi.StartFirmware(WifiRig.Firmware(imageLength: 4)), "four bytes go");
        rig.CheckClean();
        rig = WifiRig.Found();
        WifiFirmware piece = WifiRig.Firmware(imageLength: 2048);
        Check.Null(rig.Wifi.StartFirmware(piece), "2048 bytes go");
        Check.That(Same(rig.Chip.Bus.Memory(0, 2048), piece.Image), "byte for byte");
        rig.CheckClean();

        Check.Case("A firmware the size of the one Wear OS ships");
        rig = WifiRig.Found();
        WifiFirmware real = WifiRig.Firmware(imageLength: 986049);
        Check.Null(rig.Wifi.StartFirmware(real), "986049 bytes go");
        Check.That(Same(rig.Chip.Bus.Memory(0, 986049), real.Image), "byte for byte");
        rig.CheckClean();

        Check.Case("A firmware that does not fit");
        rig = WifiRig.Found();
        Check.Fails(rig.Wifi.StartFirmware(WifiRig.Firmware(imageLength: 0x280000)), "the firmware does not fit (280000 in 280000)", "the start stops before the processor is touched");
        Check.Equal(0L, rig.Chip.Bus.MemoryBytesWritten, "bytes written to the memory");
        rig.CheckClean();

        Check.Case("A settings file with no setting");
        rig = WifiRig.Found();
        Check.Fails(rig.Wifi.StartFirmware(WifiRig.Firmware(settings: "# nothing\r\n\r\n")), "the settings file holds no setting", "the start stops there");
        rig.CheckClean();

        Check.Case("Settings, as they are packed");
        byte[] packed = BcmSettings.Pack("a=1\nbb=22\n"u8, out int count);
        Check.That(count == 2 && Same(packed, [(byte)'a', (byte)'=', (byte)'1', 0, (byte)'b', (byte)'b', (byte)'=', (byte)'2', (byte)'2', 0, 0, 0, 0, 0, 0, 0]), "each ended by a zero, filled up to four bytes, then four zeros");
        packed = BcmSettings.Pack("abc=1234"u8, out count);
        Check.That(count == 1 && packed.Length == 12 && packed[7] == (byte)'4' && packed[8] == 0, "a last line with no end is a setting; eight bytes get four zeros");
        packed = BcmSettings.Pack("#x\r\n\r\n  \n"u8, out count);
        Check.That(count == 1 && packed.Length == 8 && packed[0] == (byte)' ', "a line of spaces is kept, as the watch's own kernel keeps it");
        Check.Equal(0, BcmSettings.Pack(new byte[BcmSettings.LongestFile], out _).Length, "a file of 32 KiB is not taken");
        Check.Equal(0xFFEA0015u, BcmSettings.LengthToken(84), "84 bytes: 21 words, and their complement above");
        Check.That(BcmSettings.IsLengthToken(0xFFEA0015) && !BcmSettings.IsLengthToken(0x009B0000) && !BcmSettings.IsLengthToken(0x00990040), "an address is no length");
    }

    private static void Attached()
    {
        Check.Case("The chip's blocks are read, and the chip left ready for a firmware");
        WifiRig rig = WifiRig.Found();
        Check.Equal(SdioStatus.Done, rig.Bus.Card.ReadLimits(1), "the card's limits are read");
        Bcm4381Loader loader = new(rig.Bus.Card, new BcmBackplane(rig.Bus.Card), rig.Delay, rig.Log);
        Check.Null(loader.Attach(), "the blocks are read");
        WifiChipBusModel bus = rig.Chip.Bus;
        Check.That(loader.Cores.Count == 6 && loader.MemoryLength == 0x280000 && loader.MemoryTop == 0x9BFFFC, "six blocks, 2.5 MiB of memory, whose last word is at 9BFFFC");
        Check.That(bus.ProcessorInReset && bus.ProcessorControl == 0, "the processor, taken out of reset to count its memory, is back in it, as it was found");
        Check.That(bus.TimesLetGo == 0 && bus.MemoryBytesWritten == 0, "it never ran, and nothing was written");
        Check.That(rig.Chip.EnabledFunctions == 0x02 && rig.Chip.ClockValue == 0, "function 2 is off and the chip's clock let go");
        Check.Equal(256u, rig.Chip.FrameBlockLength, "function 2's blocks are 256 bytes long");
        rig.CheckClean();
    }

    private static void Blocks()
    {
        Check.Case("A controller whose buffer is ready for a block some time after the one before");
        WifiRig rig = Loaded(r => r.Controller.ReadsBetweenBlocks = 3, out string? failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(Same(rig.Chip.Bus.Memory(0, WifiRig.ImageLength), WifiRig.Firmware().Image), "the memory holds the firmware, byte for byte");
        Check.That(rig.Chip.Firmware.RegulatoryComplete && rig.Controller.MostBlocksInACommand == 32, "each block waited for, 32 a command");
        rig.CheckClean();

        // What the watch's controller is taken to be, from what its first command of 32
        // blocks did (25 December 2026, 22:45): "the firmware stopped at 0 (NoData)", twice,
        // which is what the driver of that day gets from this model and from no other here.
        Check.Case("A controller whose buffer holds two blocks, and says it is ready again while the first is on the lines");
        rig = Loaded(r => { r.Controller.BufferBlocks = 2; r.Controller.ReadsBetweenBlocks = 20; }, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(Same(rig.Chip.Bus.Memory(0, WifiRig.ImageLength), WifiRig.Firmware().Image), "the memory holds the firmware, byte for byte");
        Check.That(rig.Chip.Firmware.RegulatoryComplete && rig.Controller.MostBlocksInACommand == 32, "32 blocks a command");
        Check.Equal(19200000u, rig.Clocks.CoreHertz, "at 19.2 MHz: nothing was done again");
        Check.Equal(0, rig.Bus.Host.Failures, "commands lost");
        rig.CheckClean();

        Check.Case("Buffers of one to three blocks, with lines of several speeds");
        foreach ((int held, int reads) in new[] { (1, 0), (1, 3), (2, 2), (2, 3), (2, 20), (3, 1), (3, 5) })
        {
            rig = WifiRig.Found();
            SdioCard through = rig.Bus.Card;
            Check.Equal(SdioStatus.Done, through.ReadLimits(1), "the card's limits are read");
            BcmBackplane memory = new(through);
            Halt(rig, memory);
            rig.Controller.BufferBlocks = held;
            rig.Controller.ReadsBetweenBlocks = reads;
            byte[] pattern = WifiRig.Bytes(4096, (uint)((held * 100) + reads));
            byte[] read = new byte[4096];
            Check.That(memory.WriteMemory(0x740000, pattern) == SdioStatus.Done && memory.ReadMemory(0x740000, read) == SdioStatus.Done, $"64 blocks written and read back, a buffer of {held} and {reads} reads a block");
            Check.That(Same(read, pattern) && Same(rig.Chip.Bus.Memory(0, 4096), pattern), "as written, where they belong");
            Check.That(rig.Controller.MostBlocksInACommand == 64 && rig.Bus.Host.Failures == 0, "in one command each way, none lost");
            rig.CheckClean();
        }

        Check.Case("What is kept of a command lost with its data, and of the next, lost without");
        rig = WifiRig.Found();
        SdioCard kept = rig.Bus.Card;
        Check.Equal(SdioStatus.Done, kept.ReadLimits(1), "the card's limits are read");
        BcmBackplane plane = new(kept);
        Halt(rig, plane);
        rig.Controller.NeverReadyAgain = true;
        Check.Equal(SdioStatus.NoData, plane.WriteMemory(0x740000, WifiRig.Bytes(2048, 3)), "32 blocks to a controller that is never ready for the second");
        Check.Equal("sdhc: 53 lost 0 1F00003 2000 1/32", kept.LastLoss, "the command, no status, the state and the card's answer then, one block moved of 32");
        Check.That(rig.Bus.Host.LastFailedMoved == 1 && rig.Bus.Host.LastFailedBlocks == 32, "which the controller's driver keeps as numbers too");
        Check.That(rig.Bus.Host.Send(5, 0, SdioAnswer.Checked, out _) != SdioStatus.Done, "then a command with no data, lost");
        Check.That(kept.LastLoss.StartsWith("sdhc: 5 lost ", StringComparison.Ordinal) && kept.LastLoss.EndsWith(" 0/0", StringComparison.Ordinal), $"is said with no block: {kept.LastLoss}");

        Check.Case("The memory is not asked for a word before the processor was halted for a firmware");
        rig = WifiRig.Found();
        Check.Equal(SdioStatus.Done, rig.Bus.Card.ReadLimits(1), "the card's limits are read");
        Bcm4381Loader early = new(rig.Bus.Card, new BcmBackplane(rig.Bus.Card), rig.Delay, rig.Log);
        Check.Null(early.Attach(), "the chip's blocks are read");
        int said = rig.Log.Lines.Count;
        early.SayMemory(WifiRig.Firmware().Image);
        Check.Equal(said, rig.Log.Lines.Count, "lines in the log after it was asked to: as before");
        Check.That(rig.Chip.Bus.ProcessorInReset, "the processor is in reset, as the reading of its memory's length left it");
        rig.CheckClean();

        Check.Case("A controller that is never ready for a second block");
        rig = Loaded(r => r.Controller.NeverReadyAgain = true, out failure);
        Check.Null(failure, "the firmware starts and answers");
        Check.That(rig.Log.Mentions("bcm: the firmware stopped at 0 (NoData)"), "the log has the line the watch showed");
        Check.That(rig.Log.Mentions("sdhc: 53 lost 0 1F00003 2000 1/32"), "then that the controller said nothing, the card's answer, and that one block of 32 had moved");
        Check.That(rig.Log.Mentions("sdio: one block a command") && rig.Clocks.CoreHertz == 19200000, "the whole was done again with one block a command, at 19.2 MHz still");
        Check.That(Program.Count(rig, "bcm: reading the chip's blocks") == 1 && Program.Count(rig, "bcm: pmu F000000 3000000 > 1F000000") == 1, "what the chip's blocks read is said once");
        Check.Equal(1, rig.Chip.BlockCommands, "commands that counted blocks: the one lost");
        Check.That(Same(rig.Chip.Bus.Memory(0, WifiRig.ImageLength), WifiRig.Firmware().Image) && rig.Chip.Firmware.RegulatoryComplete, "the memory holds the firmware, and the regulatory table went the same way");
        Check.That(rig.Bus.Host.Failures == 1 && rig.Bus.Card.OneBlockACommand && !rig.Bus.Card.MovesBlocks, "one command was lost, and the card is kept to one block a command");
        Check.Equal("1", string.Join(",", rig.Chip.Aborts), "the card was told to stop function 1's command");
        rig.CheckClean();

        Check.Case("Function 1 of a card that takes 512 bytes without blocks");
        rig = WifiRig.Found(r => r.Chip.FunctionOneLongestBlock = 512);
        SdioCard card = rig.Bus.Card;
        Check.Equal(SdioStatus.Done, card.ReadLimits(1), "the card's limits are read");
        BcmBackplane bus = new(card);
        Halt(rig, bus);
        byte[] bytes = WifiRig.Bytes(512, 13);
        Check.Equal(SdioStatus.Done, bus.WriteMemory(0x740000, bytes), "512 bytes are written");
        Check.That(rig.Controller.Commands.Contains("53:95000000"), "in one command of bytes, whose count reads 0 for 512");
        Check.That(Same(rig.Chip.Bus.Memory(0, 512), bytes), "as given");
        byte[] back = new byte[512];
        Check.Equal(SdioStatus.Done, bus.ReadMemory(0x740000, back), "and read back");
        Check.That(Same(back, bytes), "as written");
        rig.CheckClean();

        Check.Case("A whole window of memory");
        rig = WifiRig.Found();
        card = rig.Bus.Card;
        Check.Equal(SdioStatus.Done, card.ReadLimits(1), "the card's limits are read");
        bus = new BcmBackplane(card);
        Halt(rig, bus);
        bytes = WifiRig.Bytes(32768, 17);
        Check.Equal(SdioStatus.Done, bus.Read32(0x18000000, out _), "a register is read first");
        int sent = rig.Controller.Commands.Count;
        Check.Equal(SdioStatus.Done, bus.WriteMemory(0x748000, bytes), "32768 bytes are written");
        Check.Equal("52:92001480 52:92001674 52:92001800 53:9D0001FF 53:9DFF8001 52:92001400 52:92001600 52:92001818", string.Join(" ", rig.Controller.Commands.GetRange(sent, rig.Controller.Commands.Count - sent)), "511 blocks, the most a command counts, then one");
        Check.That(Same(rig.Chip.Bus.Memory(0x8000, 32768), bytes), "as given");
        rig.CheckClean();

        Check.Case("A window that was not set");
        rig = WifiRig.Found();
        bus = new BcmBackplane(rig.Bus.Card);
        Check.Equal(SdioStatus.Done, bus.Read32(0x18000000, out _), "a register is read");
        rig.Controller.UnsaidAnswersSkips = 1;
        rig.Controller.UnsaidAnswers = 1 + SdioCard.TimesAgain;
        Check.Equal(SdioStatus.HostStuck, bus.Read32(0x18010040, out _), "the second byte of another window is lost, each time it is sent");
        Check.Equal(SdioStatus.Done, bus.Read32(0x18010040, out uint index), "the register is asked for again");
        Check.That(index == 0 && rig.Chip.Window == 0x18010000, "the window is set again, whole, before it is read");
        rig.CheckClean();
    }

    private static void Transfers()
    {
        Check.Case("Bytes moved through function 1, in the commands the watch's own kernel would send");
        WifiRig rig = WifiRig.Found();
        SdioCard card = rig.Bus.Card;
        Check.Equal(SdioStatus.Done, card.ReadLimits(1), "the card's limits are read");
        BcmBackplane bus = new(card);
        Check.Equal(SdioStatus.Done, bus.Read32(0x18000000, out uint identity), "the chip's first register");
        Check.Equal(0x1A224381u, identity, "reads as before");

        // The memory is the processor's own, written with the processor out of reset and halted.
        Halt(rig, bus);
        Check.Equal(SdioStatus.Done, bus.Read32(0x18000000, out _), "the first register is read again");
        int sent = rig.Controller.Commands.Count;
        byte[] bytes = WifiRig.Bytes(100, 7);
        Check.Equal(SdioStatus.Done, bus.WriteMemory(0x740000, bytes), "100 bytes are written");
        Check.Equal("52:92001400 52:92001674 52:92001800 53:9D000001 53:95008024 52:92001400 52:92001600 52:92001818", string.Join(" ", rig.Controller.Commands.GetRange(sent, rig.Controller.Commands.Count - sent)), "the window's three bytes, a block of 64, 36 bytes more, and the window back");
        byte[] back = new byte[100];
        Check.Equal(SdioStatus.Done, bus.ReadMemory(0x740000, back), "and read back");
        Check.That(Same(back, bytes), "as written");

        bytes = WifiRig.Bytes(4096, 9);
        Check.Equal(SdioStatus.Done, bus.WriteMemory(0x747800, bytes), "4096 bytes across the window's end");
        back = new byte[4096];
        Check.Equal(SdioStatus.Done, bus.ReadMemory(0x747800, back), "and read back");
        Check.That(Same(back, bytes) && Same(rig.Chip.Bus.Memory(0x7800, 4096), bytes), "as written, where they belong");
        Check.Equal(0x18000000u, rig.Chip.Window, "the window is back where the registers have it");

        bytes = WifiRig.Bytes(7, 11);
        Check.Equal(SdioStatus.Done, bus.WriteMemory(0x750000, bytes), "seven bytes");
        Check.That(Same(rig.Chip.Bus.Memory(0x10000, 8), [bytes[0], bytes[1], bytes[2], bytes[3], bytes[4], bytes[5], bytes[6], 0]), "go as eight, the last 0");
        Check.That(Throws(() => bus.ReadMemory(0x750000, new byte[6])), "memory is not read six bytes at a time");
        rig.CheckClean();
    }

    /// <summary>A rig whose chip was found, set up, and given the bench's firmware.</summary>
    /// <param name="setUp">What is set on the models once the chip was found.</param>
    /// <param name="before">What is set on them before anything starts.</param>
    private static WifiRig Loaded(Action<WifiRig>? setUp, out string? failure, Action<WifiRig>? before = null)
    {
        WifiRig rig = WifiRig.Found(before);
        setUp?.Invoke(rig);
        failure = rig.Wifi.StartFirmware(WifiRig.Firmware());
        return rig;
    }

    /// <summary>Takes the model's processor out of reset, halted: the state its memory is written in.</summary>
    private static void Halt(WifiRig rig, BcmBackplane bus)
    {
        BcmCore processor = new(BcmCore.Processor, 13, WifiChipBusModel.ProcessorRegisters, [WifiChipBusModel.ProcessorWrapper]);
        Check.Equal(SdioStatus.Done, processor.Reset(bus, rig.Delay, 0x20, 0x20, out bool reached), "the processor is taken out of reset, halted");
        Check.That(reached && !rig.Chip.Bus.ProcessorInReset && rig.Chip.Bus.ProcessorHeld, "and is");
    }

    private static bool Same(byte[] a, byte[] b)
    {
        return a.AsSpan().SequenceEqual(b);
    }

    private static uint Word(byte[] bytes, int at)
    {
        return bytes[at] | ((uint)bytes[at + 1] << 8) | ((uint)bytes[at + 2] << 16) | ((uint)bytes[at + 3] << 24);
    }

    private static bool Throws(Action action)
    {
        try
        {
            action();
        }
        catch (ArgumentException)
        {
            return true;
        }

        return false;
    }
}
