# About

About shows what the kernel found of the machine it runs on, how the phone's network is set, and who the wallpaper is credited to. It is one of the three apps the phone comes with, behind the About tile, and the shortest to read: 53 lines of C# that make a module of 37 KB.

<p align="center">
  <img src="../../docs/images/about-app.png" alt="About running in PegasiOS" width="320"><br>
  <sub>About, in the PinePhone virtual machine: what the kernel found of the machine, and how its network is set.</sub>
</p>

Its screen is three cards:

| Card | Rows |
|---|---|
| The machine | Display, CPU, Memory, Storage, Touch, Kernel |
| The network | Network, MAC address, IP address, Subnet mask, Gateway, DNS server |
| The wallpaper | who it is credited to |

Every value of the first two cards comes from the system, which read the machine's when it started and reads the network's when it is asked. None is copied from the PinePhone's data sheet, so the screen tells a wrong virtual machine from a right one. A disk, a pointer or a network device the kernel did not find reads `none`, and so does an address the phone does not have. [The virtual machine](../../docs/pinephone.md#the-virtual-machine) has what each row reads there.

The phone takes its address from a DHCP server the first time something needs it: that is About, when nothing was downloaded before it was opened.

## What it reaches

An app reaches nothing of the system but the interfaces its manifest names. About's names one:

| Interface | What About does with it |
|---|---|
| `system` | reads what the kernel found of the machine, and how the network is set |

## Sources

| File | What it holds |
|---|---|
| `package.xml` | the manifest |
| `About.xml` | the screen |
| `Program.cs` | what fills the rows, once, when the app starts |

`make apps` builds the package into the kernel's image, under `src/PegasiOS/Resources/Apps/About/`.

What About stands on in the kernel:

| Path | What it holds |
|---|---|
| [`src/PegasiOS/Hardware/`](../../src/PegasiOS/Hardware) | what the kernel found of the machine when it started |
| [`src/PegasiOS/Network/PhoneNetwork.cs`](../../src/PegasiOS/Network/PhoneNetwork.cs) | the phone's network, and the address it takes from a DHCP server |
| [`src/PegasiOS/Apps/Interfaces/SystemInterface.cs`](../../src/PegasiOS/Apps/Interfaces/SystemInterface.cs) | the `system` interface |
