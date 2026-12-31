# Crown

The Pixel Watch 3's crown turns and is pressed. Turned, it scrolls the screen that is shown. In a dialog that has a time, a date or a length of time picked, it turns the number that is outlined instead, and pressed it goes to the next number, then on with what the dialog asks, as its button does. Held, it asks [whether to restart or to shut down](shell.md#restart-and-shut-down).

**Both work on a watch.** The drivers were written from the watch's own kernel sources and run against models of the hardware, on Linux and in a virtual machine. Two things only a watch could say were put right from it: the sensor counted nothing until its laser was given [its voltage](#the-lasers-voltage), and it counts down when the crown turns towards the end of a list. What it does not say is [below](#what-the-watch-does-not-say).

<p align="center">
  <img src="images/watch-crown.png" width="860" alt="In a virtual machine, whose mouse wheel stands in for the crown: a page of Settings, the same page scrolled, then a time picked, its hours first and its minutes once the crown was pressed">
</p>

## The hardware

The two are apart, and neither is behind the other:

| | What sees it | Where |
|---|---|---|
| It turns | a PixArt PAT9126, an optical sensor that lights the shaft with a laser and counts how far it moved | on the [touch controller's I2C bus](touch.md), at `0x75` |
| It is pressed | the power chip, whose power key it is | on the [power chip's bus](battery.md), register `0x1310`, bit 7 |

## The drivers

| Folder | What is in it |
|---|---|
| `src/Drivers/Rotary/` | the sensor: its protocol, its driver, and what it counted until the kernel's loop takes it |
| `src/Drivers/Power/Pm5100.cs` | the key, beside the battery. It is only read |
| `src/Hardware/Crown.cs` | the two together: how far it turned in notches, and whether it is pressed |
| `src/Drivers/Rpm/` | the line to the RPM, and the driver that has it turn a voltage on |
| `src/Drivers/Power/Pm5100Lines.cs` | what the power chip says of a voltage, which is only read |

The sensor is restarted and set as the watch's own system sets it, but for its sleep: it is kept awake. The answer to the restart is not looked at, and the settings that system goes on without stop nothing here either: they are named in the report. It is then read every 10 ms, without its interrupt line, by whatever reads the touchscreen: the bus takes one caller at a time. The key is read by the kernel's loop, as the battery is, for the same reason.

The crown is not published to Cosmos as a pointer. Cosmos takes the buttons of whichever pointer reported last, so a crown that turned would lift the finger off the panel. The shell gives it to the UI kit as the pointer's wheel (`TouchPointer`).

A notch is a number of a picker, or 40 pixels of a list, and takes 18 of the sensor's steps (`StepsPerNotch` in `Crown.cs`). That was set by feel: 15 was a little fast.

A press counts once the crown is let go, and only when it was not held (`src/Shell/MainButton.cs`): the crown held in a dialog does not also answer it.

## The laser's voltage

The sensor has two voltages. The watch's boot firmware leaves one on, and the sensor answers. The other, line 28 of the power chip, is the laser's, and the watch's own system turns it on when the sensor's driver starts.

The processor does not set it. A small processor of the SoC, the RPM, shares the voltages out, and is asked for one through two queues in a memory of its own, at `0x045F0000`, and a doorbell at `0x0F111008`. `RpmLink` agrees with it on the version of that link, opens its channel `rpm_requests`, and makes the one request the watch's own system makes for that line: on, at 3000 mV, for a full load.

- **What is asked for.** `PixelWatch3Supplies` names it, and the drivers ask for nothing else: this line, which nothing else in the watch is on, the one of [the vibrator's chip](vibrator.md), and the one of the [WiFi chip's bus](wifi.md#the-buss-voltage).
- **Nothing is said on queues in use.** The boot firmware talks to the RPM too, and has it put the queues back to their start as it leaves. If they are not there, the driver writes nothing and says so.
- **The order.** The power chip is read, then the voltages are turned on, then the buses of the sensor and of the WiFi chip start, behind a node of their own (`SimpleBus`). A watch whose RPM does not answer starts all the same, a second later at most, with a crown that is only pressed.

It stays on as long as GlieseOS runs.

## Trying it

In a virtual machine the mouse's wheel stands in for the crown, and its middle button for the press. Cosmos 3.0.109 counts the wheel of QEMU's mouse the other way round than it says it does, which `TouchPointer` puts right.

`tests/TouchBench` has the sensor on the touch controller's bus, and the RPM with the laser's voltage, without which the sensor counts nothing. `tests/WifiBench` has the key. The [bench in a virtual machine](touch.md#trying-them) turns the crown once it is done with the finger.

## What the watch does not say

[The report](wifi.md#the-report) of a build made with `-p:NetworkDiagnostics=true` has `[start: supplies]` for the first and `[crown]` for the second:

- **What the power chip says of the laser's line.** Line 28 is `not read (NoPeripheral)`, and so is line 21, which is always on: the map of the watch's bus has nothing where the lines were looked for. Either they are elsewhere on the chip, or the processor is not given them. That the laser is lit is read from the sensor instead: `light` was 3 to 7 without its voltage, and is 96 to 144 with it.
- **How many steps a turn is.** The watch's sources name 350 as the sensor's usual count and do not say of what. It was not counted yet.

## Where the facts come from

The kernel sources Google publishes for the watch (`android-msm-seluna-5.15-android14-qpr3`), under the GPL: the device tree of the crown, the driver of the sensor, the one of the power key and those of the link to the RPM. The voltages are those of the device tree in the watch's factory image, which differ from the published ones. They were read for the facts; no code of theirs is in this repository.
