# Vibrator

The Pixel Watch 3 vibrates, and says five things that way:

| When | What is felt |
|---|---|
| An alarm or the timer rings | a beat each second, as the panel lights, until it is answered |
| The phone paired over Bluetooth has [a notification](bluetooth.md#notifications) | half a beat, once, for all that came together |
| A list or an app scrolls, by the finger or by [the crown](crown.md) | a light tick each 40 pixels, at most one each 40 ms |
| A number is picked, of a time, a date or a length of time | the same tick for each number that goes by |
| The crown was held and [the power menu](shell.md#restart-and-shut-down) is there, or the watch has just started | one knock |

Nothing ticks over a ring, and a notification that comes meanwhile is not felt. The strengths and the lengths are in `src/Hardware/Vibrator.cs`. They were set by feel, on one watch: the first ones were twice as strong, which was too much.

A phone has no driver for its motor yet, and nothing happens there.

## The hardware

| | |
|---|---|
| Chip | Cirrus Logic CS40L26, revision A1 on the watch it was tried on. It makes the vibrator's voltage from the battery's |
| Bus | I2C, address `0x43`, alone on serial engine 0 of the SW5100's first QUP wrapper, registers at `0x04A80000` |
| Bus pins | GPIO 4 (data) and GPIO 5 (clock) |
| Restart | pin 13 of the [power chip](battery.md) |
| Voltage | 1.8 V, line 19 of the power chip, asked of the RPM as [the laser's](crown.md#the-lasers-voltage) is |

The chip has a processor with a program in read-only memory, which is enough to vibrate at a strength for a time. The watch's own system loads a firmware and a set of waveforms into it, which are not free to give away: GlieseOS loads nothing.

## The drivers

| Where | What is in it |
|---|---|
| `src/Drivers/Haptics/Cs40l26.cs` | the chip: how it starts, its limits, its sleep, a vibration |
| `src/Drivers/Haptics/VibratorMotor.cs` | which vibration is felt when several are asked for, when the chip may sleep, and how one that does not answer is left alone |
| `src/Drivers/Power/Pm5100Pin.cs` | the pin that lets the chip run |
| `src/Hardware/Vibrator.cs` | the vibrations, by what they are for |

The I2C bus has the driver of [the touchscreen's](touch.md). In the UI kit, `WatchView.Stepped` is called for each step of what scrolls.

**The limits come first.** As it starts, the chip would draw up to 4.5 A from the battery. The watch's own system holds it to 1.35 A and 10 V, and has it weaken a vibration while the battery is under 3 V. The driver sets the same, reads the two limits back, and vibrates only if they hold. The chip forgets them when it sleeps, so this is done each time it is woken. A vibration of more than 40 ms is also held to a quarter of the chip's strength, which is what it has set by itself for one that lasts.

**It sleeps** once nothing vibrated for five seconds. Waking it takes a few milliseconds.

**The power chip is written to for its pin**, and for nothing else of the vibrator's: see [the battery's page](battery.md).

## Trying it

`tests/TouchBench` has the chip, its bus and its pin as models, which refuse a vibration without the limits, a command over another, and a write anywhere else in the power chip. The [bench in a virtual machine](touch.md#trying-them) turns the crown, holds it, has a timer ring, and says what the chip was told.

[The report](wifi.md#the-report) has `[vibrator]`, how many vibrations there were and what went wrong, and `[start: vibrator]`, how the chip started.

## Where the facts come from

The device tree in the watch's factory image, and the kernel sources Google publishes for it (`android-msm-seluna-5.15-android14-qpr3`), under the GPL, for the pins, the bus and the limits. Cirrus Logic's own driver in Zephyr, under the Apache license, for the vibration without a firmware. They were read for the facts; no code of theirs is in this repository.
