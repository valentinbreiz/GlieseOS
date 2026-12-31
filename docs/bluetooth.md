# Bluetooth

The Bluetooth half of the Pixel Watch 3's radio chip starts with the watch: the kernel turns it on, reads what it is and gives it its firmware. That is all for now. Nothing is sent on the air, and no phone can see the watch.

## The hardware

| | |
|---|---|
| Chip | Broadcom (now Synaptics) 4381, revision A1, the one the [WiFi](wifi.md) is on. The two halves are turned on and spoken to apart |
| Line | a UART with flow control, on serial engine 5 of the SW5100's first QUP wrapper, registers at `0x04A94000` |
| Line's pins | GPIO 26 (the chip is ready), 27 (the processor is), 28 (out), 29 (in) |
| Other pins | GPIO 94 turns the chip on, 108 keeps it awake, 25 is for it to wake the processor |
| Speed | 115200 bits a second as it is turned on, then 3000000 |

## The firmware

The chip runs a program of its own, enough to answer. Its firmware is a correction of that program: a file of commands that write pieces of it in the chip's memory, then one that starts it.

It is Broadcom's and is not in this repository. A build is told where it is, a folder with `BCM4381A1_SIP.hcd` from the `vendor` partition of the watch's factory image:

```bash
dotnet build -r linux-arm64 -p:BluetoothFirmware=<folder>
```

There are two such files in that partition. This one is the one the watch's own configuration names. A build that is not told finds the chip, reads what it is, and leaves it as it is.

## The drivers

| Where | What is in it |
|---|---|
| `src/Drivers/Qualcomm/GeniUart.cs` | the serial engine as a UART |
| `src/Drivers/Qualcomm/Sw5100UartClock.cs` | its clock |
| `src/Drivers/Qualcomm/Sw5100Uart.cs` | the line: the clocks, the engine, the pins |
| `src/Drivers/Serial/` | a serial line and the device at its end, as that device's driver sees them |
| `src/Drivers/Bluetooth/HciPort.cs` | the commands of a Bluetooth controller and their answers |
| `src/Drivers/Bluetooth/Bcm4381Bluetooth.cs` | the chip: how it is turned on, its firmware |

**The engine talks to itself first**, its wires joined inside it, and the talk is timed. An engine looks at its line 16 or 32 times for a bit, by its version, and a clock can be another than its settings say. A speed that is wrong by more than a tenth stops the start there, before the chip is turned on.

**The clock stays at 75 MHz or less.** Past it the SoC needs a higher voltage, which nothing asks for. 3000000 bits a second takes 48 MHz.

**The line is read when somebody asks.** Between two reads the engine itself tells the chip to stop, so nothing is lost and no interrupt is needed.

The chip's start and its firmware take a little under two seconds, before the face is shown.

## Trying it

**On Linux.** `tests/BluetoothBench` runs the drivers against models of the engine, whose bytes take the time their speed gives them, and of the chip. With the path of a real firmware the model takes that one too:

```bash
cd tests/BluetoothBench
dotnet run -- <folder>/BCM4381A1_SIP.hcd
```

**In a virtual machine.** The [touch bench](touch.md#trying-them) has the chip on its line. Built with `-p:BluetoothFirmware=<folder>` as well, it is given the real file.

**On a watch.** [The report](wifi.md#the-report) has `[bluetooth]`, what the chip said it is before and with its firmware, and `[start: bluetooth]`, how it started.

It was tried on one watch, on 31 December 2026, one start. The engine was a UART already, as the boot firmware leaves it. The chip answered its first question and took the 1706 commands of its firmware in 1144 ms, with nothing lost on the line. It then named the version the file holds. The WiFi stayed on beside it over the minute it was looked at.

The address the chip gives itself starts with its own number, 43:81:A1. That is the form of an address nobody set: it needs one of its own before it goes on the air.

## Where the facts come from

The device tree and the configuration files in the watch's factory image, and the kernel sources Google publishes for it (`android-msm-seluna-5.15-android14-qpr3`), under the GPL, for the pins, the engine, the clocks and the order the chip is started in. The commands every controller has are in the Bluetooth Core Specification, volume 4, part E. They were read for the facts; no code of theirs is in this repository.
