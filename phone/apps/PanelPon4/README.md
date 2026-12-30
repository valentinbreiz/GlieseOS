# panelpon4

[panelpon4](https://wasm4.org/play/panelpon4) is a Panel de Pon game by CanyonTurtle for [WASM-4](https://wasm4.org), a small console whose games are WebAssembly modules that draw on a screen of 160 by 160 pixels in four colors. This app is the console around it. The Store installs it, and it is behind the panelpon4 tile.

<p align="center">
  <img src="../../docs/images/panelpon4.png" alt="panelpon4 running in PegasiOS" width="320"><br>
  <sub>panelpon4, a WASM-4 game by CanyonTurtle, in the PinePhone virtual machine.</sub>
</p>

The game is not ported: its cartridge is the file wasm4.org plays. It comes in an app like [Cosmic Inw4ders](../CosmicInw4ders/README.md), whose own code, in C#, is the console around it: the gamepad, and what has the cartridge run.

Match three blocks or more of a color in a row or a column, before the blocks that rise from the bottom reach the top. The arrows move a cursor two blocks wide, X swaps the two blocks under it, and Z raises the floor by a row. Play with a finger on the gamepad, or swipe a block across the game's screen, or use a keyboard: the arrows, X or the space bar, Z or C. The title screen offers a tutorial, a marathon and a story against the phone; its versus mode needs a second gamepad, which the phone does not have. Home leaves the game, which waits where it was, and Back ends it.

The line under the console's screen says how fast the game runs. A frame of this game costs about ten times one of Cosmic Inw4ders. Its cartridge runs in the engine's fastest interpreter, and in the PinePhone's virtual machine its menus and a game run 51 to 59 frames a second, where it is written for 60. How fast the phone itself runs it is not known yet. When the phone falls behind, the app drops the frames it cannot run instead of running further and further behind, and the line says how many ran.

The app's code is about 180 lines of C#, which make a module of 37 KB beside a cartridge of 63 KB. The console has no sound yet, and what the cartridge saves, the characters it unlocked and the marathon's best chain, is lost when its app ends.

## What it reaches

An app reaches nothing of the system but the interfaces its manifest names. This one's names two:

| Interface | What the app does with it |
|---|---|
| `system` | reads the phone's up time, to count the frames that are due |
| `wasm4` | has the console of its layout run the cartridge's frames |

## Sources

| File | What it holds |
|---|---|
| `package.xml` | the manifest |
| `PanelPon4.xml` | the screen: the console's screen (a `Wasm4` element) and a gamepad under it (a `GamePad`) |
| `Program.cs` | reads the gamepad and has the console run a frame sixty times a second |
| `panelpon4.wasm` | the cartridge |
| [`LICENSE.md`](LICENSE.md) | where the cartridge comes from, and its license |

`make apps` builds the package under `packages/PanelPon4/`, which the Store installs once it is published.

What the app stands on in the kernel:

| Path | What it holds |
|---|---|
| [`src/PegasiOS/Wasm/`](../../src/PegasiOS/Wasm) | the engine: what loads a module, hands it its imports and calls its exports. The rest of the kernel names two interfaces only (`IWasmEngine`, `IWasmInstance`); behind them is [WACS](https://github.com/kelnishi/WACS), an interpreter written in C# |
| [`src/PegasiOS/Wasm4/`](../../src/PegasiOS/Wasm4) | the console: its memory, its drawing functions and its font, over any engine |
| [`src/PegasiOS/Apps/Interfaces/Wasm4Interface.cs`](../../src/PegasiOS/Apps/Interfaces/Wasm4Interface.cs) | the `wasm4` interface |

[A game console in an app](../../docs/app-architecture.md#a-game-console-in-an-app) has how the kernel runs a cartridge, and what holds it.
