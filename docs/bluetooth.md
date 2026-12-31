# Bluetooth

A phone can find the Pixel Watch 3, be paired with it by a code, and send it its notifications. The app that does it on Android is [Gadgetbridge](https://gadgetbridge.org), which takes the watch for a Bangle.js.

<p align="center">
  <img src="images/watch-bluetooth.png" width="860" alt="In a virtual machine: the code of a pairing, a notification over the face, the app Notifications, and the page of Bluetooth in Settings">
</p>

## Pairing a phone

1. In Gadgetbridge, add a device and choose "Espruino Gliese". Accept the pairing.
2. The watch vibrates and shows six digits. Type them on the phone within 30 seconds. Cancel, on the watch, tells the phone no.

- One phone at a time. A second one that is paired takes the place of the first.
- The watch forgets the phone when it restarts, since it has nowhere to keep the key yet. Have Android forget the watch too, then pair them again.
- It can be found whenever no phone is on it.
- Gadgetbridge sends no notification while the phone's screen is on, unless its own settings say so ("also when screen is on", off at first). It needs Android's access to notifications too.
- After three pairings that failed in a row, none is taken for a minute.

## Notifications

A notification of the phone makes the watch vibrate once, whatever is shown, and comes over the face: the app it is from, who wrote, and the text. If an app or the list is open, it waits for the face. It goes after 8 seconds and 40 ms for each character of it, or with Back, and stays as long as a finger or the crown is at it. Several that came together show the last one, and how many more there are.

**Dismiss** drops it on the phone too, and one that is dismissed on the phone goes from the watch. The app [Notifications](../apps/Notifications/README.md), from the Store, lists the last 20.

- They are in memory: a restart drops them, and so does forgetting the phone or pairing another.
- 600 characters of a text are kept. Gadgetbridge sends 400.
- The font has no emoji. A sign stands for one, or for several in a row.
- One that is dismissed while the phone is away stays on the phone.
- An app that asks for the `notifications` interface reads what they say, codes and messages included. The Store says so before it installs one.

## In Settings

Settings, then Network, then Bluetooth, on a device that has it:

- the switch. Off, the phone is let go and no phone finds the watch. The chip runs on, silent, and the phone stays known: it comes back once the switch is on;
- how the watch is with its phone, or how to pair one;
- **Forget the phone**, which lets it go and drops its key. The phone has to forget the watch too: Android keeps a key of its own.

Bluetooth is on when the watch starts, whatever the switch was: the watch keeps nothing across a restart. An app reaches the same through the `bluetooth` interface, which never gives the code of a pairing.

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
| `src/Drivers/Bluetooth/Link/PhoneLink.cs` | the watch on the air: how it is found, the phone that is there, its key |
| `src/Drivers/Bluetooth/Link/PhonePairing.cs` | the pairing |
| `src/Drivers/Bluetooth/Link/AttributeServer.cs` | what a phone can read and write |
| `src/Drivers/Bluetooth/Link/PhoneService.cs` | the watch's name, and a line of text each way, the "Nordic UART service" |
| `src/Drivers/Crypto/` | AES-128, its CMAC, and the curve P-256 |
| `src/Shell/PairingScreen.cs` | the code on the panel |
| `src/Notifications/ScriptReader.cs` | reads the lines Gadgetbridge writes, which are JavaScript, and runs nothing |
| `src/Notifications/PhoneFeed.cs` | makes a notification of a line, and tells the phone of one that is dismissed |
| `src/Notifications/NotificationBook.cs` | the last 20 |
| `src/Shell/NotificationScreen.cs` | one over the face |
| `src/Apps/Interfaces/BluetoothInterface.cs` | what an app can ask: how it goes, off or on, the phone forgotten |
| `src/Apps/Interfaces/NotificationsInterface.cs` | the notifications, for an app |
| `apps/Settings/BluetoothPage.cs` | the page of Settings |

**The engine talks to itself first**, its wires joined inside it, and the talk is timed. An engine looks at its line 16 or 32 times for a bit, by its version, and a clock can be another than its settings say. A speed that is wrong by more than a tenth stops the start there, before the chip is turned on. The processor can be held up while it times: it has up to three tries, and the fastest counts.

**The clock stays at 75 MHz or less.** Past it the SoC needs a higher voltage, which nothing asks for. 3000000 bits a second takes 48 MHz.

**The line is read when somebody asks.** Between two reads the engine itself tells the chip to stop, so nothing is lost and no interrupt is needed.

The chip's start and its firmware take a little under two seconds, before the face is shown.

**Only one pairing is taken**, the one Bluetooth calls LE Secure Connections, with a code. Who hears all of it does not find the key. The older pairing, whose key a listener finds in a moment, is refused, and so is a phone that cannot type a code, which would leave nobody to say which phone it is. A notification can hold a code of a bank: this is why.

**A phone that is not paired reads and does not write.** It gets the watch's name and the list of what there is. It cannot write a line nor listen for one, and the watch ends the link after 30 seconds.

**The random numbers come from two places**, the kernel and the chip, mixed. The kernel's rest on the processor's timing alone, where no instruction draws them.

**The address is the chip's own with its two highest bits set**, the form of an address a device takes for itself. The chip's starts with its number, 43:81:A1, as one nobody set does. Whether another watch has the same is not known.

## Trying it

**On Linux.** `tests/BluetoothBench` runs the drivers against models of the engine, whose bytes take the time their speed gives them, and of the chip. With the path of a real firmware the model takes that one too:

```bash
cd tests/BluetoothBench
dotnet run -- <folder>/BCM4381A1_SIP.hcd
```

**With a phone that is not GlieseOS's.** `phone.py` has [Bumble](https://github.com/google/bumble), Google's Bluetooth stack in Python, be the chip and the phone over a virtual radio. It does what Gadgetbridge does, then what must be refused: the older pairing, a wrong code, a phone that was forgotten.

```bash
dotnet build -c Release
pip install bumble
python phone.py bin/Release/net10.0/BluetoothBench.dll
```

With the name of a file after it, it writes a whole link down. `session.txt` is one. The benches play it again, and the watch has to say each byte it said then: a change of what the watch sends needs a new one.

**In a virtual machine.** The [touch bench](touch.md#trying-them) has the chip on its line, and the phone of `session.txt` comes to be paired and sends two notifications. One is dismissed over the face, the other is read in the app when the image has it. Then the finger turns Bluetooth off and on in Settings, and has the phone forgotten. It has to be built with `-p:BluetoothFirmware=<folder>` as well.

**On a watch.** [The report](wifi.md#the-report) has `[bluetooth]`, what the chip said it is, whether a phone is there, how many lines it wrote and how many notifications came, and `[start: bluetooth]`, how the chip started. It holds no code, nothing a phone wrote, and not which phone it is.

It was tried on one watch and one phone, on 31 December 2026. The engine was a UART already, as the boot firmware leaves it. The chip took the 1706 commands of its firmware in 1144 ms, with nothing lost on the line, and named the version the file holds. Gadgetbridge found the watch, was paired with the code at the first try, and wrote the two lines it starts with, the time and a question about the GPS. After a message was sent to the phone, a third line came, of 546 bytes in 28 pieces, with none lost. The report counted the lines alone then. A later image, which reads them, took a message of the same phone for one notification, with no line it could not read. **Forget the phone** let the phone go and dropped its key, and a new code paired it again.

Not seen on the watch yet: a notification that is dismissed on either side, the switch of Settings, and a phone that comes back with no code.

The WiFi, on the same chip, stayed on with no packet lost. Once the phone was connected, an answer to a ping took up to 0.8 s now and then, where it took 0.03 s at most before. Why was not looked for. On another start, with the phone there, 40 pings took 0.04 s at most.

## Where the facts come from

The device tree and the configuration files in the watch's factory image, and the kernel sources Google publishes for it (`android-msm-seluna-5.15-android14-qpr3`), under the GPL, for the pins, the engine, the clocks and the order the chip is started in. The commands every controller has are in the Bluetooth Core Specification, volume 4, part E, and the link, the attributes and the pairing in its volume 3. The lines and the names Gadgetbridge knows are in its sources, under the AGPL. They were read for the facts; no code of theirs is in this repository.
