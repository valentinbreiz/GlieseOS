# Battery

The watch's battery is measured by its power chip, a PM5100 from Qualcomm, which also charges it. Two drivers read it, written on Cosmos's driver kit like the [touch](touch.md) and [WiFi](wifi.md) ones:

- **The bus** (`src/Drivers/Qualcomm/SpmiArbiter*.cs`). The chip is on SPMI, a bus of two wires that the SW5100 shares between its processors through an arbiter. The driver finds the channel of each part of the chip and reads through it. `src/Drivers/Spmi/` is what the bus publishes: a chip, its number, its registers.
- **The chip** (`src/Drivers/Power/Pm5100*.cs`). Its gauge gives the battery's voltage and current, its charger what it is doing and whether the watch is on its cradle.

The chip also has the watch's keys, and [the crown](crown.md) is one: it is read there too.

What has to do with the battery is only read. The chip also makes the voltages the watch runs on, so the bus refuses a write anywhere but in the parts of the chip `PixelWatch3Driver` names, and those are two: pin 13, which lets [the vibrator's chip](vibrator.md) run, and the memory that has [the reason of a restart](shell.md#fastboot).

## The percentage

The chip gives no percentage. `BatteryEstimate.cs` works it out:

1. The voltage of a battery at rest says how full it is. The current moves that voltage, so what it moves is put back first, from the battery's resistance.
2. A battery takes minutes to come to rest: taken off its cradle, the watch reads several percent too full. So the charge is counted from the current and the time, and drawn slowly to what the voltage says.
3. The last 3 percent are not shown: at 0% the watch is about to turn off.
4. The number does not go up while the watch draws on its battery, nor down while it charges, unless it was wrong by 3 or more.

The watch comes with one of two batteries, 307 and 286 mAh, told apart by a resistor. The watch's own system notes which one in a memory of the chip, and the driver reads the note. `BatteryProfile.cs` has the voltages of both, halfway between their maker's curves for a charge and a discharge at 25 degrees. A cold battery, or a worn one, is not accounted for.

## Where it shows

<p align="center">
  <img src="images/watch-battery.png" width="720" alt="In a virtual machine: the face with the percentage and its bolt, About's card for the battery, and the face with its picture on a clock of 12 hours">
</p>

The picture is of a virtual machine, on a model of the chip. The face has the percentage at the top, with a bolt on the cradle. About has the percentage, what the charger does, the voltage and the current, which any app can read (`Phone.Battery`). The report on the network ([wifi.md](wifi.md#the-report)) has it all, with the registers as they were read. On a machine without the chip, the face shows nothing.

## What the watch read

On a Pixel Watch 3 of 41 mm, with the face on:

| | On its cradle | Just off it | 46 seconds later |
|---|---|---|---|
| Voltage | 4427 mV | 4266 mV | 4192 mV |
| Current | 340 mA in | 107 mA out | 110 mA out |
| Charger | charging | off | off |

These are what the drivers read. The percentage itself was not read on the watch yet: on these readings it comes to 79%, before and after the watch leaves its cradle.

`tests/WifiBench/BatteryChecks.cs` runs the estimate on these readings, on whole charges and discharges of a model battery, and the drivers against a model of the bus and of the chip.

## Where the facts come from

The numbers of the registers and the batteries' curves were read in the kernel sources Google publishes for the watch (`android-msm-seluna-5.15-android14-qpr3`). They are under the GPL: the facts were read there, no code was copied.
