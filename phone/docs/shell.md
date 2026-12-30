# The shell

The shell is what the phone shows on its 720x1440 panel: a status bar, a navigation bar with Back and Home, and a home screen with the clock and a tile for each app over a wallpaper. Every tile opens an app. The shell has no screen of its own but Home, and the phone's own apps are built as anyone's would be: [How an app runs](app-architecture.md) has what happens once a tile is opened.

## The components

The shell is built on [Aura.UI](https://github.com/aura-systems/Aura.UI), the UI kit of Aura Operating System: a library with a repository of its own, which other Cosmos kernels can reference too. The touch components (the buttons, the lists, the bars of commands, the dialogs, the keyboard) the reader of the apps' layouts and the view that shows them are the kit's, the same that [GlieseOS](https://github.com/valentinbreiz/GlieseOS) draws on a watch, and the shell adds the phone's own: the two bars, the tiles, the gamepad. All are drawn from a skin in the kit's format: see [The skin](#the-skin).

They are made for a finger: a list follows it and goes on a little after it lifts, a bar of commands is at the bottom of the screen, a dialog asks before anything is deleted, and a keyboard on the screen types in a dialog's field or a text.

Their text is in [Open Sans](https://github.com/googlefonts/opensans), drawn with soft edges by Cosmos's TrueType rasterizer, at the size and in the lines of the bitmap font the screens were laid out with.

## The skin

The phone's components (the buttons, the switches, the tiles, the cards and their rows, the lists, the bars of commands, the dialogs, the keyboard, the two bars) are not drawn in code. Each one asks the shell's skin for its frames by name (`button.normal`) and the UI kit draws them, stretching what has to stretch. The shell reads the skin when it starts and gives it to the kit's touch components (`ShellSkin.Load`). The skin is two files in the kit's format, and a mask, under `src/PegasiOS/Resources/Themes/`:

| File | What it holds |
|---|---|
| `PegasiSheet.bmp` | every picture, on one sheet, in the blue accent |
| `Pegasi.skin.xml` | the frames: where each picture is on the sheet and how it stretches |
| `PegasiAccent.png` | how much of each pixel of the sheet is the accent, and how much the color of a pressed button: the kit paints the sheet again with it when the phone has another accent |

`scripts/make-skin.py` writes the three, and the colors, the sizes and the shapes are in it. To change how a component looks, change the script, run `make skin`, build, and commit the script with the three files. The kernel build does not run the script.

The kit keeps its own skin for its desktop components. A frame a component asks for and the skin does not have stops the shell at boot, with a line on the serial log that names it.

[The settings](app-architecture.md#the-settings) has how the sheet is painted in another accent.
