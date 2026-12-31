# WiFi

The Pixel Watch 3's WiFi chip has drivers in the kernel, written on the driver kit of [Cosmos](https://github.com/CosmosOS/Cosmos). They bring up the SD controller the chip is soldered on, find the chip as an SDIO card, load its firmware into it, ask the firmware what it is, and give the chip to the kernel as its network card. A thread of the card's then looks for the networks around and joins one: a network the device knows, the one chosen in [Settings](#choosing-a-network), or the one a build was told. WPA2's exchange of keys is done in the kernel. The device then asks the network's DHCP server for an address.

**This needs Cosmos 3.0.106 or later.** `GlieseOS.csproj` names 3.0.109. With 3.0.105 a kernel of this tree builds and stops before it shows the watch face, on an interrupt controller like the watch's: see [What it needs of Cosmos](#what-it-needs-of-cosmos). On the watch these drivers ran on 3.0.105 with those changes added. The kernel on 3.0.109 runs on the watch too.

**Choosing a network in Settings ran on the watch once**, on 31 December 2026: the card's own thread, looks at the networks while on one, leaving the network, two passwords the access point refused, then one typed on the small keyboard that it took. A network with no password was joined on the benches only.

On a Pixel Watch 3 of 41 mm, the one watch they were tried on, they started the firmware, its scan found the access point beside the watch on two bands, the watch joined it, and it got its address there. Like the [touch drivers](touch.md), they were written from the watch's own kernel sources and are also run against a model of its hardware, on Linux and in a virtual machine. The model of the clocks, the pins and the controller starts from what that watch read, and the drivers must name there, figure for figure, the stages they named on the watch up to the chip's number. The model of the chip's inside is not set yet to what the watch read of it. The model of the firmware was written from the watch's kernel sources, then set to what the watch's firmware did where the two differed: how it answers about its mask of events, a frame with nothing in it, the events of a join, and frames sent in groups.

## The hardware

| Part | On the Pixel Watch 3 |
|---|---|
| WiFi chip | Broadcom (now Synaptics) 4381, with Bluetooth beside it on a UART. Its first register reads `0x10214381`: revision 1, package 2 |
| Firmware | The chip has none of its own. It is given one at each start, with the settings of the board and a regulatory table: three files that ship with Wear OS |
| Chip's memory | 1.5 MB, from `0x00740000` on the chip's own bus |
| Bus | SDIO, on the SW5100's second SD controller, registers at `0x04784000` |
| Bus pins | GPIO 79 (clock), GPIO 78 (command), GPIO 74 to 77 (data) |
| Chip pins | GPIO 33 turns the chip on, GPIO 42 wakes it, GPIO 8 is the line it wakes the processor with |
| Clocks | two of the SoC's clock controller (GCC, at `0x01400000`): the controller's bus clock, and its core clock, which is also the card's. Both are off when the kernel starts |
| Power | the bus's 1.8 V is line 17 of the power chip, which only the RPM, the SoC's power processor, can switch. It is on when the kernel starts, and the kernel [asks for it](#the-buss-voltage) |

The chip is a card with two functions. Function 1 is a window on the chip's own bus: three registers say where the window is, and the chip's first register, at `0x18000000`, holds its number. The chip's registers and its memory are both reached through that window. Function 2 carries frames to the firmware and back, once it runs.

On its bus the chip has a table of its blocks: 12 on the watch, at `0x18105000`. The drivers use three of them, the common registers, the processor and the chip's SDIO side.

## The drivers

They are under `src/Drivers`, beside the touch ones, and bind the same way, each to a node the one above it published:

```
synthetic:pixel-watch-3        PixelWatch3Driver   the machine: publishes its devices
  platform:soc@0               SimpleBusDriver     the buses that start once the voltages are on
    platform:sdhci@4784000     SdhciMsmDriver      the SD controller: clocks, pins, power, the card
      sdio:4784000-02d0:4381   Bcm4381Driver       the chip behind the card: its firmware, the network, the kernel's card
```

| Folder | What is in it |
|---|---|
| `Qualcomm/` | The SD controller's two clocks, the SW5100's pins, and the controller itself: a standard SD host controller with Qualcomm's registers beside it |
| `Sdio/` | An SDIO card: found, given its address, selected, then read and written a register at a time or many bytes in a command, in blocks when the card takes them. Also what Cosmos's kit has no word for yet, a card's identity and a match on its maker |
| `Wifi/` | The 4381: its clock, the window on its bus, the table of its blocks, the firmware written and started, the frames that carry a question to it and its answer back, alone or in groups, the events it sends of itself, a scan of the networks around, a join, leaving a network, and the network card Cosmos's stack is given, with its thread (`WifiCard`) and what the kernel asks of it (`WifiRadio`) |
| `Wifi/Wpa/` | WPA2's exchange of keys, and the arithmetic it needs and the kernel has no library for: SHA-1 and its HMAC, the keys worked out of a passphrase, AES and the unwrapping of a key |
| `Bench/` | Models of the clocks, the pins, the controller and the chip, only in a bench build |

What they do, in the order they do it, which is the point: a register of a controller whose bus clock is off stops the machine.

1. **Clocks.** The controller's bus clock is turned on and waited for, the core clock's generator is set to 400 kHz from the crystal, then the core clock is turned on. The block's reset is never pulsed.
2. **Pins.** The chip is held off, and the six pins of the bus are given to the controller, as the watch's own system sets them.
3. **Controller.** Reset, power on the bus, clock to the card. Powering the bus makes the controller ask for the regulators to be switched and wait for an answer. The one there is was asked for before the bus started, so the answer is always that it is done.
4. **Chip.** GPIO 33 goes high, and the chip is given 200 ms to start.
5. **Card.** The questions the SDIO specification has for a card, then its revision and who made it. A first question the controller says nothing of is asked again, alone.
6. **Chip, behind the card.** Function 1 is turned on, the chip's clock is asked for and waited for, and the first register is read through the window.
7. **Speed.** The card says how long a block each of its functions takes, and whether it takes several blocks in one command. The card's clock then goes to the crystal's own 19.2 MHz, and the chip's first register is read again there: at 400 kHz the firmware is some twenty seconds of bits alone.
8. **The chip's blocks.** The table is read: where the processor and the chip's SDIO side are, and where their wrappers are, the registers that reset a block. The processor says how much memory it has.
9. **Firmware.** The processor is halted. The firmware is written at the start of the memory in pieces of 2048 bytes, and its two ends are read back. The settings are written at the end of the memory, under a word that says how long they are. The firmware's first word goes where the processor starts, and the processor is let go.
10. **The firmware's start.** The chip's fast clock is waited for, then the card's second function is turned on and waited for.
11. **Questions.** The firmware is asked its address and its version, the number it keeps of itself is read in the chip's memory, and it is sent the regulatory table.
12. **Radio.** The firmware is told to send a scan's results, beside the events it sends of itself, and its radio is brought up. It says which layout of a scan's order it takes, what it can do and which country it keeps to.
13. **Scan.** One scan of every channel is ordered, for any network, with the firmware's own times. Each network comes back in an event, a packet the firmware sends without being asked, and a last event says the scan is over. An access point heard several times is kept once, as it was heard best.
14. **Join.** Only when the device knows a network, or once one is chosen. The access points the scan heard under its name that take WPA2 with a passphrase are tried, the strongest first, three at most. An open network is joined with no security set and no exchange of keys, and only under a name known as open: an access point that asks for nothing under the name of a network with a passphrase is somebody else's. The security is set in the firmware in the order the watch's own system sets it, the join is ordered, and the event that says the link is up is waited for.
15. **Keys.** The firmware names no supplicant of its own, so the exchange is the kernel's to do. The access point's first message comes through the firmware as a packet. The kernel works the keys out of the network's key, which comes of its passphrase and its name, the two addresses and the number each side drew, answers, checks the access point's third message, unwraps the key of what the network broadcasts, and sends the last message. The two keys are given to the chip, which does the encrypting, and the firmware is told to let the network's packets through.
16. **Listening.** For three seconds the driver counts the packets that come. It asks the network for nothing.
17. **The card.** The chip is given to Cosmos's network stack as a card (`WifiCard`) before its radio is up, and a thread of the card's alone speaks to the chip from there on: steps 12 to 16 are its own, and the start waits for none of them. What the stack sends is copied and left for the thread, which is woken at once. It asks the chip for frames every ten milliseconds while the chip is on a network, and looks once a second at what the kernel asks while it is on none. When the access point changes the key of what it broadcasts, the thread gives the chip the new one and answers.
18. **The address.** `src/Network/NetworkLink.cs` asks for one with Cosmos's DHCP client, again until a server gives it, on a thread of its own: the client waits for its answers, and neither the watch face nor the card's thread may. It also takes the address [Settings](apps.md) sets by hand.

None of the controller's interrupts is used: it is told to raise none, and its status is read until a command is over. The card is talked to on one data line, at 400 kHz until the chip is read and at 19.2 MHz after. During a scan the chip is asked for frames every two milliseconds, for twelve seconds at most. A join asks the same way: ten seconds for a link, eight for the keys.

Data goes through the controller's buffer one block at a time: the controller says the buffer is ready, that is acknowledged, and one block is moved. A first version of that loop moved further blocks without waiting to be told, and the watch lost the first command of several blocks it was ever given.

When several frames wait at once the firmware sends them as a group: a frame that lists their lengths, then one that holds them all. The group is read with the list's total, in whole blocks, every frame in it is checked before any is taken, and a group that does not check is asked for again, three times at most.

A lost command does not end the start. One that reads or writes a register of the card is sent again after a millisecond, twice at most, as the watch's own driver of the chip does. The card is asked for up to three times, the chip turned off and on between two. A first question the controller says nothing of, its line free, is asked again alone, then after the command that comes before it and a millisecond. If the card is still not found, the second try puts the delay line on the card's clock at rest first, and the third resets the whole controller. When a command is lost on the firmware's way in, the log says what the controller read of it and the whole is done again with one block a command, then at 400 kHz.

### Choosing a network

Settings > Network > WiFi lists the networks around, each name once, by its nearest access point. A network that hides its name is not listed. The one the device is on comes first, then the ones it knows, then the others by how strong they are heard. A tap on one joins it, once its password is typed the first time. A tap on a known one joins it or forgets it, and on the one the device is on, leaves it or forgets it.

<p align="center">
  <img src="images/watch-wifi.png" width="860" alt="In a virtual machine, among the bench's made-up networks: the list of the networks around, a letter held on the small keyboard, a password typed, and what a tap on the network the watch is on asks">
</p>

The app asks through the [`wifi` interface](app-architecture.md#an-interface-is-a-permission), and nothing there waits: `src/Network/WifiNetworks.cs` leaves what is asked to the card's thread, and the app looks at the status for what came of it. While the device looks around on a network, the network's packets still go both ways between two results.

A network joined is known from then on, 32 at most, and the device joins the one of them it hears best when it starts. `src/Network/WifiBook.cs` keeps them in `/System/WiFi.txt`: each network's name, and the key its password gives. The password is not kept, but the key opens that network as well as the password does, so the `storage` interface refuses that file to every app. Leaving a network does not forget it, and the device joins none by itself until it restarts.

**The watch has no storage the kernel can write yet.** What it learns there lasts until it restarts: the password is then to be typed again, unless the network is the one the build was told.

### The bus's voltage

The watch's own system asks the RPM for line 17 before it uses the bus: 1800 mV, for a full load. The drivers did not at first, since the boot firmware leaves the line on. The kernel now speaks to the RPM for [the crown's laser](crown.md#the-lasers-voltage), and makes that request too, before the bus starts.

**Why it has to is not proven.** The first two kernels that spoke to the RPM started once each on the watch, and had no network card. The two flashed before them did not speak to it, and were on the network. The first one that asks for line 17 too was on the network, on 31 December 2026. The next start with that request, the same night, was not, and Settings said why: the controller had lost a command, after the card had answered several. That is no bus without a voltage. An RPM that lets go of what the boot firmware had asked for, once the kernel opens the link, fits that: a bench whose model does so loses its card the same way, and finds it again when the line is asked for. Nothing read on the watch says that its RPM does.

A lost command fits those two starts as well, since nothing was read of them: kernels that did not speak to the RPM have also started [without a network](#what-is-not-settled). The request is kept because the watch's own system makes it.

[The report](#the-report) has the request and the RPM's answer under `[start: supplies]`: on the watch, `line 17 on at 1800 mV`, then `the RPM did it`. It does not say whether the line was off before. The power chip was to say so, but its lines are [not read on the watch](crown.md#what-the-watch-does-not-say). When the card is not found there is no report, and Settings > Network says which step did not pass.

## What the watch read

The figures below are those a diagnostics build of that time wrote over the watch's face, a page at a time and shortened to fit. They are of the start that first read groups, on Cosmos 3.0.105, before the watch had interrupts or an address. It showed `5 devices bound` (the machine, the touch bus and its controller, the SD controller, the card) and six pages of figures:

```
chip 4381 r1 p2 68
card 02D0:4381 A0FFFF00
cmd 7611 lost 1 wake low
irq 0 inline thr 1
```

```
fw 20.27.12101.18
mac 00:90:4C:C5:15:39
id F2623A84 ram 180000
up 0+215 ms 19200 kHz
```

The chip's number, revision and package; the card's maker and its answer when asked what it is; 7611 commands sent and one lost, the first question to the card. Then the firmware: its version, the address it gave, the number it keeps of itself, which is the one its file is named by, and the size of the chip's memory. The last line is how it came up: its fast clock was there at the first look, the card's second function 215 ms later, on a bus at 19.2 MHz. The address is the one the settings file carries, not the watch's own, which nothing reads yet.

Then the radio and what its scan found:

```
scan 2 nets 3154 ms
ev 23 scan 7 bad 0
v3 XV/0 sup no sae yes
pk 33 dr 0 ot 4 em 2
```

```
net 1/1 of 2
-48 100 wpa2 (its name)
-62 11 wpa2 (its name)
```

The scan ended by itself after 3154 ms of waiting and kept 2 networks, both the owner's access point: on 5 GHz (channel 100, at -48 dBm) and on 2.4 GHz (channel 11, at -62 dBm), each read as WPA2 with a passphrase, which is what a PC beside the watch reads of them. The second line counts the events the firmware sent over the whole start: 23, 7 of them the scan's, none that did not check. The third: the layout of a scan's order the firmware takes (version 3), the country it keeps to with its revision, and whether its list of what it can do names a supplicant of its own (it does not) and WPA3 (it does). The last: 33 frames carried a packet, none was of a kind that is dropped, 4 packets came before the keys that were no message of the exchange, and 2 frames carried nothing.

That PC sees the same access point on a third band, 6 GHz with WPA3, and no other network. The watch did not report it.

Then the join:

```
join on try 1 ch 100
ev 87 3 52 52 88 16+ 7 52 52
key 1/1 out 2 port yes
rx 4 arp 3 ip 0 -50
```

The watch joined on its first try, on channel 100. The second line is the events of that try, by the numbers the firmware gives them: `16+` is the link coming up, 78 ms after the order. The third: one first message and one third message taken from the access point, two messages sent, and the port open. The last: in the three seconds after the keys 4 packets came decrypted, 3 of them questions about an address and none an IPv4 packet, and the firmware gives the link at -50 dBm. So the keys the kernel worked out are the ones the access point has. Nothing was sent to the network but the two messages of the exchange.

Then the bus and the frames:

```
found alone, try 1
dll 6000642C 0
fn F88218A8 c2 0
a ok p -
```

```
gl 2 fr 7 bad 0
dr 0
no fault
last 4 in 1088
```

The first question to the card was lost on that start and answered when it was asked again alone. The next two lines are what the controller read before anything was written to it: the delay line's settings and status, then Qualcomm's second settings and the second control register. The last says how the question went asked alone (`ok`) and after a pause (not asked). On the other page: 2 groups came with 7 frames in them, none that did not check; nothing was dropped; and the last group held 4 frames and gave its own length as 1088 bytes.

The line that starts with `irq` is about the kernel, not the chip: its timer called back 0 times, the kit has no worker and the kernel one thread. The drivers up to the join need no interrupt. The address does, and that start had none.

A later start, on a Cosmos with the changes below, showed `irq 1420 worker` and `on 18`: the timer calls back, on line 18, and the kit has its worker. On the last start the watch was on its network with an address, and another machine there pinged it: three answers of three. The start after that sent [its report](#the-report) to that machine over TCP, whole 21 times of 21, with no packet lost.

## What it needs of Cosmos

Cosmos 3.0.105 gets no interrupt on the watch, so no thread but the first runs there and nothing can wait for an address. These changes to Cosmos are what the watch ran. They are [CosmosOS/Cosmos#3505](https://github.com/CosmosOS/Cosmos/pull/3505), in 3.0.106 and later:

- **A GICv3 with no ITS** is set up through its registers. 3.0.105 trusts the firmware to have done it, and the watch's leaves everything off.
- **The interrupt controller and the timer's line come from the device tree** when it names them. The ACPI tables of the watch's UEFI name another chip's controller, and another line. `Bootloader/trees/pixel-watch-3.dtb` names the watch's own.
- **The TLB is emptied when the kernel starts.** Without it the watch stopped in an exception that fits a translation the UEFI left behind.
- **The scheduler's own interrupt is number 7, not 8.** On the watch 8 to 15 belong to the secure side.
- **The DHCP client** asks for its answer as a broadcast, and names the server it chose. Without the first the stack drops the offer, without the second a strict server does not answer. Both were found on the bench. Whether the owner's access point needs them is not known.

### The starts before that one

The join was first flashed without the two fixes that followed, and what those starts showed is why they were written.

- **Three starts of the join alone.** Two never found the card: the first question was lost. The third found it and joined on its second try, on channel 11, its link up 40 ms after the order. Its first try, on channel 100, got no link, and the access point let the station go after four seconds.
- **One start that asks the lost question again.** The question was lost and found again alone. The join then got no link on either channel, though the firmware's own console said the station was associated. That start and the one before it had each dropped four frames of a kind the drivers did not read, the kind groups come in.
- **The start above**, which reads groups.

## What is not settled

- **A start with no network.** Of thirteen starts of kernels that ask for an address and did not speak to the RPM, three did not answer on the network: two on 26 December 2026, and one on the 31st that was followed for 66 seconds only. Two of the three were of an image that answered on another start. What Settings > Network said on those starts was not read. It was on the 31st, of a kernel that asks for the voltage of the bus: `the card's limits failed (HostStuck)`, a command that reads one of the card's registers and that the controller never said was done. The drivers gave up on the first. They now send such a command again, and the page says what the controller read of the last one lost. That the starts before went the same way is likely and not known.
- **A first question that is sometimes lost.** On six of eleven starts in two days, the controller said nothing of the first question to the card, not even that the card did not answer, with code that found the card on the five others. The cause is not known. Asked again alone, the question was answered on every start that lost it and was read since that retry, eleven of thirteen. The two others had their answer at once. Why is not known either: the second asking has no command 0 right before it, and comes 100 ms later. The delay line is not the cause: its settings read `6000642C` before anything was written, held in reset and powered down, and the question was lost with it so. The asking after a pause, the delay line put at rest and the controller's reset have never run on the watch.
- **What makes the controller lose a command.** Every one it said nothing of was sent at 400 kHz. At 19.2 MHz none was, of the 22,000 to 75,000 commands of the starts that were followed longest. Time between two commands is not the answer, or 100 microseconds is not enough of it: an image that waited that long before each one at 400 kHz lost its first question all the same, on the one start it made, and the wait was taken out. A lost register command sent again has not been seen on the watch yet: that start lost none. On the bench it is what brings the card back. The report counts them, as `asked again`.
- **Groups.** One start has read them, and it joined at once on the channel where three tries of four had got no link. One join does not prove the cause. It does show that the firmware sends groups and that nothing was dropped. How the reading takes a group laid out another way is run on the bench only.
- **Packets before the keys.** On each try a few packets come before the keys that are no message of the exchange, and the first reads as no packet of a network where one is looked for. What they are is not known.
- **The number a station draws.** The exchange of keys needs from each side a number it never draws twice. The watch has no source of random numbers driven yet, so the number is made of the times and the counts of what came before it. Nothing proves it is never drawn twice.
- **A new key for what is broadcast.** The answer to an access point that changes it was run on the bench only.
- **The buffer.** The loop that moves one block at a time is what changed between the start that lost the firmware's first piece and the start that loaded it: one start each way. A model whose buffer holds two blocks loses the same command with the first loop, which fits what the watch showed. Nothing read on the watch says its buffer is such.
- **The mask of events.** The firmware's answer about its mask starts with `65` where a version of 1 was expected, and says 26 bytes where the watch's kernel sources give 27. The driver says so (`wl: events' mask reads 65 1A`) and goes on as the watch's own kernel does, which writes the version back itself; the firmware took the mask. `65` is also the first byte of what was sent, so a firmware that leaves that byte alone would read so. That is not proven.
- **6 GHz.** Why the watch did not report the access point's third band was not looked at: the country the firmware keeps to, or a radio that has no 6 GHz.
- **Other networks.** The scan and the join were tried where one access point is heard, the owner's, with WPA2 and a passphrase, which with an open network is all the join takes. An open network is joined on the bench only. WPA3 alone, a hidden name and the rest are read right there, and joined nowhere.

## What is missing

- **Coming back.** When the access point lets the watch go, it does not join again by itself: the network is to be chosen in Settings, or the watch restarted.
- **The lease.** The address is asked for once and never renewed.
- **Keeping a network on the watch.** It needs a driver for the watch's disk.
- **A hidden network.** Settings has no place to type a network's name.
- **The watch's own hardware address.** It uses the one of the settings file, which two such watches on one network would share.

## Trying them

**On Linux.** `tests/WifiBench` compiles the files that talk to hardware and runs them against the models, about 4900 checks: the bus coming up from nothing, from what a firmware may leave and from what the watch read, clocks that do not start, a controller that asks nothing, a bus with no chip, cards that answer oddly, commands a card refuses, then a firmware going in and answering, commands lost at each step of its way, buffers of one to three blocks, then a scan of made-up networks of each kind, events and results that do not check, and scans the firmware refuses, gives up or never ends, then a join of a made-up network whose access point checks the keys, joins that fail at each step, frames that come in groups, the card's packets both ways, a new key for what is broadcast, a network that is left for another, a look around while on one, the list Settings shows, the file of the known networks, and the addresses Settings takes by hand. The arithmetic of the keys is checked alone as well, against what its standards give and against .NET's own library. The firmware there is made up for the bench: no file of Broadcom's is needed.

```bash
cd tests/WifiBench
dotnet run
```

**In a virtual machine.** A bench build has the models in the kernel, in the place of the registers:

```bash
dotnet build -r linux-arm64 -p:WifiBench=true -p:NetworkDiagnostics=true -p:CosmosEnableUART=true
```

Started with `Bootloader/trees/wifi-bench.dtb` as its device tree, it runs the two drivers as on the watch, the scan included: the model's firmware reports made-up networks, of which the scan keeps fifteen. The serial log says how each node fared, each stage the drivers named and what the models refused. With `Bootloader/trees/wifi-bench-lost.dtb`, the controller says nothing of the first question until it is reset whole, the last thing the drivers try, and its buffer holds two blocks. Built with `-p:WifiFirmware=<folder>` as well, the kernel loads the real files into the model. Without it the drivers find the chip and leave it without firmware. Built with `-p:WifiNetwork=tests/WifiBench/bench-network.txt` too, it joins the bench's own network, whose access point is a model as well, with a router behind it that gives an address, answers an echo, then reads [the watch's report](#the-report) over TCP, which the serial log shows. The part after the join needs the Cosmos above when the machine's interrupt controller is like the watch's (`-M virt,gic-version=3,its=off`).

**On a watch.** `-p:NetworkDiagnostics=true -p:WifiFirmware=<folder>` makes a kernel for the watch that loads the firmware and says what the drivers found [on the network](#the-report). It has to join one for that, with `-p:WifiNetwork` below.

The folder holds `fw_bcmdhd.bin`, `bcmdhd.cal` and `bcmdhd_clm.blob`, as the watch's Wear OS has them under `/vendor/firmware/`. Google's factory image of the same build has them in its `vendor.img`. They are Broadcom's: they are not in this repository, and a kernel built with them carries them.

With `-p:WifiNetwork=<file>` as well, the kernel knows a network at its start. The file is text, with a line `ssid=` and a line `passphrase=`. A kernel built so holds the passphrase in clear: it is for the watch of whoever owns the network, and the file stays out of the repository. A build that is not told joins what is chosen in Settings.

### The report

The watch has no serial port. A kernel built with `-p:NetworkDiagnostics=true` listens on port 2323, and sends a report of what its drivers found to whoever connects, as text, then closes the connection:

```bash
nc <the watch's address> 2323
```

Settings shows the address. The report has a part for the devices and why one has no driver, the kernel's timer and threads, the watch's clock, what the face costs, the network, the [battery](battery.md), the [crown](crown.md), the [vibrator](vibrator.md), the [touchscreen](touch.md), the chip and its firmware, the scan with the networks heard, the join, the frames, the card's bus, the [Bluetooth](bluetooth.md) chip, and the stages the drivers named as they started. Its last line is `end`: without it the report was cut. It is made when a connection comes, so another connection reads newer figures. The watch reads nothing of what it is sent.

Anyone on the network can read it. It holds the names of the networks heard, the chip's Bluetooth address, and no passphrase. A build that is not told listens on nothing.

A watch that is on no network cannot say it there: Settings shows why it is not. If it stops while the drivers start, the last line on the panel is the stage it stopped at.

The devices are drawn as a tree: each is under the one whose driver published it.

## Where the facts come from

The registers and their bits were read in the kernel sources Google publishes for the watch (`android-msm-seluna-5.15`) and in the chip's driver there, which are under the GPL. They were read for the facts; no code of theirs is in this repository.
