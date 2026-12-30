# Crown

The Pixel Watch 3's crown turns and is pressed. Turned, it scrolls the screen that is shown. In a dialog that has a time, a date or a length of time picked, it turns the number that is outlined instead, and pressed it goes to the next number, then on with what the dialog asks, as its button does.

**Pressing it works on a watch. Turning it was not seen to yet.** The drivers were written from the watch's own kernel sources and run against models of the hardware, on Linux and in a virtual machine. On their first start on a watch the sensor said what it is, then left one of the first two writes without an acknowledgement, and the driver stopped there. It goes on now, as the watch's own system does. What only a watch can say is [below](#to-be-seen-on-a-watch).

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
| `src/Drivers/Power/Pm5100.cs` | the key, beside the battery. Nothing is written to that chip |
| `src/Hardware/Crown.cs` | the two together: how far it turned in notches, and whether it is pressed |

The sensor is restarted and set as the watch's own system sets it, but for its sleep: it is kept awake. The answer to the restart is not looked at, and the settings that system goes on without stop nothing here either: they are named in the report. It is then read every 10 ms, without its interrupt line, by whatever reads the touchscreen: the bus takes one caller at a time. The key is read by the kernel's loop, as the battery is, for the same reason.

The crown is not published to Cosmos as a pointer. Cosmos takes the buttons of whichever pointer reported last, so a crown that turned would lift the finger off the panel. The shell gives it to the UI kit as the pointer's wheel (`TouchPointer`).

A turn is meant to count for 24 notches: a day's hours in a picker, 960 pixels of a list. That takes the sensor to count 350 steps a turn, which is a guess: the watch's sources name 350 as its usual count and do not say of what.

## Trying it

In a virtual machine the mouse's wheel stands in for the crown, and its middle button for the press. Cosmos 3.0.109 counts the wheel of QEMU's mouse the other way round than it says it does, which `TouchPointer` puts right.

`tests/TouchBench` has the sensor on the touch controller's bus and `tests/WifiBench` the key. The [bench in a virtual machine](touch.md#trying-them) turns the crown once it is done with the finger.

## To be seen on a watch

[The report](wifi.md#the-report) of a build made with `-p:NetworkDiagnostics=true` answers each, under `[crown]`:

- **Whether the laser has power.** Its supply (L28 of the power chip) is turned on by the sensor's own driver in the watch's system, through a processor GlieseOS does not talk to. If the firmware leaves it off, the sensor answers and counts nothing: `light` then stays near 0.
- **Which way it turns.** Towards the end of a list should be `steps forward`.
- **How many steps a turn is.** One full turn, read on the same line: `StepsPerTurn` in `Crown.cs` if it is not 350.

## Where the facts come from

The kernel sources Google publishes for the watch (`android-msm-seluna-5.15-android14-qpr3`), under the GPL: the device tree of the crown, the driver of the sensor and the one of the power key. They were read for the facts; no code of theirs is in this repository.
