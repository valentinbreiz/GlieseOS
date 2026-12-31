# The phone's shell

The shell is what the phone shows, drawn for the 720x1440 panel of [its virtual machine](fairphone.md#the-virtual-machine): a status bar, a navigation bar with Back and Home, and a home screen with the clock and a tile for each app over a wallpaper. A tile opens an app, which is a package: [How an app runs](app-architecture.md) has what happens then. The shell has two screens of its own, Home and the one [an alarm rings on](apps.md#clock).

## The components

The shell is built on [Aura.UI](https://github.com/aura-systems/Aura.UI), the UI kit of Aura Operating System: a library with a repository of its own, which other Cosmos kernels can reference too. The touch components (the buttons, the lists, the bars of commands, the dialogs, the keyboard) the reader of the apps' layouts and the view that shows them are the kit's, the same [the watch](apps.md) has, and the shell adds the phone's own: the two bars, the tiles, the gamepad. All are drawn from a skin in the kit's format: see [The skin](#the-skin).

They are made for a finger: a list follows it and goes on a little after it lifts, a bar of commands is at the bottom of the screen, a dialog asks before anything is deleted, and a keyboard on the screen types in a dialog's field or a text.

Their text is in [Open Sans](https://github.com/googlefonts/opensans), drawn with soft edges by Cosmos's TrueType rasterizer, at the size and in the lines of the bitmap font the screens were laid out with.

## Restart and shut down

The device's main button held for 0.8 s opens a menu over whatever is shown, on the watch and on the phone: **Restart**, **Shut down**, or **Cancel**. The watch has a third choice, [**Fastboot**](#fastboot). It [vibrates](vibrator.md) once it is there. Back leaves it too, and Home on the phone, and the screen under it comes back as it was. While an alarm rings the button opens nothing, and an alarm that rings takes the menu's place: it is to be answered first.

<p align="center">
  <img src="images/power-menu.png" width="560" alt="The menu on the watch, which has the whole panel and Fastboot, and on the phone, a card over the home screen">
</p>

| | The main button | In a virtual machine |
|---|---|---|
| Watch | [the crown](crown.md) | the mouse's middle button |
| Phone | the power key, which [has no driver yet](fairphone.md#what-the-real-phone-needs) | the mouse's middle button |

The menu is one class and one layout for both (`src/Shell/PowerMenu.cs`, `Resources/Power.xml`). Nothing has to be saved first: a file is on the disk by the time what wrote it goes on.

The machine's firmware does the rest, when it is asked (`src/Hardware/MachinePower.cs`). Cosmos 3.0.109 asks with the instruction QEMU's machine takes, `HVC`. The watch's firmware takes the other one, `SMC`, which its device tree, its ACPI table and its UEFI firmware's own restart all say, so the kernel has that call itself. A firmware that refuses leaves the menu there, with its answer.

> **On the watch, Restart does not come back to GlieseOS.** Its UEFI firmware is started from a computer for now (`fastboot boot`), and lasts until the watch restarts: the bootloader then starts the system it has, which is Google's.

**On a watch**, the call that restarts was seen to work, through [Fastboot](#fastboot), which makes the same one. **Shut down was not tried there yet.** In QEMU both instructions were seen to restart the machine and to turn it off, each on a machine that takes it.

### Fastboot

On the watch, **Fastboot** restarts it into its bootloader, which waits there for a computer to flash it, as after `adb reboot bootloader`. The buttons and the corners of the screen are then not needed to get there.

The bootloader reads why the watch restarted in a memory of the [power chip](battery.md), which outlives the restart: register `0x7148`, whose seven upper bits are the reason. 2 is fastboot. The kernel writes it, reads it back, then restarts the watch as **Restart** does (`src/Drivers/Power/Pm5100RestartReason.cs`). When either does not go well the byte is put back as it was, and the menu says why. A device whose power chip does not have that memory, a phone or a virtual machine, does not have the button.

The place of the byte is in the device tree of the watch's factory image, and the reasons are in the kernel sources Google publishes for it (`android-msm-seluna-5.15-android14-qpr3`), under the GPL: the facts were read there, no code was copied. The bootloader's own log, on the watch, gives the reason 2 for a start that went to fastboot.

It was tried once on a watch, of 41 mm: it was in fastboot 12 seconds at most after the button was pressed, and answered the computer. `tests/TouchBench` checks what is written on a model of the chip, and the [bench in a virtual machine](touch.md#trying-them) presses the button, sees the byte written and the machine start again.

## The skin

The phone's components (the buttons, the switches, the tiles, the cards and their rows, the lists, the bars of commands, the dialogs, the keyboard, the two bars) are not drawn in code. Each one asks the shell's skin for its frames by name (`button.normal`) and the UI kit draws them, stretching what has to stretch. The shell reads the skin when it starts and gives it to the kit's touch components (`ShellSkin.Load`). The skin is two files in the kit's format, and a mask, under `Resources/Themes/`:

| File | What it holds |
|---|---|
| `PegasiSheet.bmp` | every picture, on one sheet, in the blue accent |
| `Pegasi.skin.xml` | the frames: where each picture is on the sheet and how it stretches |
| `PegasiAccent.png` | how much of each pixel of the sheet is the accent, and how much the color of a pressed button: the kit paints the sheet again with it when the phone has another accent |

`scripts/make-skin.py` writes the three, and the colors, the sizes and the shapes are in it. To change how a component looks, change the script, run `make skin`, build, and commit the script with the three files. The kernel build does not run the script.

The kit keeps its own skin for its desktop components. A frame a component asks for and the skin does not have stops the shell at boot, with a line on the serial log that names it.

[The settings](app-architecture.md#the-settings) has how the sheet is painted in another accent.
