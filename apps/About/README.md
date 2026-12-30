# About

About shows what the kernel found of the machine it runs on, its battery, how its network is set, and who the wallpaper is credited to. It comes with the system, on the watch and on the phone, and is the shortest to read: about 100 lines of C# that make a module of 44 KB.

<p align="center">
  <img src="../../docs/images/about-app.png" alt="About running in GlieseOS" width="320"><br>
  <sub>About, in the PinePhone virtual machine: what the kernel found of the machine, and how its network is set.</sub>
</p>

Its screen is four cards:

| Card | Rows |
|---|---|
| The machine | Display, CPU, Memory, Storage, Touch, Kernel |
| The battery | Battery, Charge, Voltage, Current. Not shown where the system knows of no battery |
| The network | Network, MAC address, IP address, Subnet mask, Gateway, DNS server |
| The wallpaper | who it is credited to |

Every value of the first three cards comes from the system. The battery and the network are read again every two seconds. None is copied from a data sheet, so the screen tells a wrong virtual machine from a right one. A disk, a pointer or a network device the kernel did not find reads `none`, and so does an address the device does not have. [The virtual machine](../../docs/pinephone.md#the-virtual-machine) has what each row reads there.

## What it reaches

An app reaches nothing of the system but the interfaces its manifest names. About's names one:

| Interface | What About does with it |
|---|---|
| `system` | reads what the kernel found of the machine, the battery, and how the network is set |

## Sources

| File | What it holds |
|---|---|
| `package.xml` | the manifest |
| `About.xml` | the screen |
| `Program.cs` | what fills the rows |

`make apps` builds the package into the kernel's image, under `Resources/Apps/About/`.

What About stands on in the kernel:

| Path | What it holds |
|---|---|
| [`src/Hardware/`](../../src/Hardware) | what the kernel found of the machine when it started, and its battery |
| [`src/Network/NetworkLink.cs`](../../src/Network/NetworkLink.cs) | the network, and the address it takes from a DHCP server |
| [`src/Apps/Interfaces/SystemInterface.cs`](../../src/Apps/Interfaces/SystemInterface.cs) | the `system` interface |
