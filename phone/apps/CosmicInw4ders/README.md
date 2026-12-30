# Cosmic Inw4ders

[Cosmic Inw4ders](https://wasm4.org/play/cosmic-inw4ders) is a game by Pierro for [WASM-4](https://wasm4.org), a small console whose games are WebAssembly modules that draw on a screen of 160 by 160 pixels in four colors. This app is the console around it. The Store installs it, and it is behind the Inw4ders tile.

<p align="center">
  <img src="../../docs/images/cosmic-inw4ders.png" alt="Cosmic Inw4ders running in PegasiOS" width="320"><br>
  <sub>Cosmic Inw4ders, a WASM-4 game by Pierro, in the PinePhone virtual machine.</sub>
</p>

Apps on PegasiOS are WebAssembly modules: code the kernel can run without trusting it, because a module reaches nothing but the functions its host hands it. So a game written for another machine runs as its author built it.

The game is not ported: its cartridge is the file wasm4.org plays. It comes in an app like any other, whose own code, in C#, is the console around it: the gamepad, and what has the cartridge run.

Play with a finger on the gamepad, or on a keyboard: the arrows, X or the space bar, Z or C. Home leaves the game, which waits where it was, and Back ends it. The line under the console's screen says how fast the game runs.

The app's code is about 170 lines of C#, which make a module of 37 KB beside a cartridge of 33 KB. The console has no sound yet, and what a cartridge saves is lost when its app ends.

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
| `CosmicInw4ders.xml` | the screen: the console's screen (a `Wasm4` element) and a gamepad under it (a `GamePad`) |
| `Program.cs` | reads the gamepad and has the console run a frame sixty times a second |
| `cosmic-inw4ders.wasm` | the cartridge |
| [`LICENSE.md`](LICENSE.md) | where the cartridge comes from, and its license |

`make apps` builds the package under `packages/CosmicInw4ders/`, which the Store installs once it is published.

What the app stands on in the kernel:

| Path | What it holds |
|---|---|
| [`src/PegasiOS/Wasm/`](../../src/PegasiOS/Wasm) | the engine: what loads a module, hands it its imports and calls its exports. The rest of the kernel names two interfaces only (`IWasmEngine`, `IWasmInstance`); behind them is [WACS](https://github.com/kelnishi/WACS), an interpreter written in C# |
| [`src/PegasiOS/Wasm4/`](../../src/PegasiOS/Wasm4) | the console: its memory, its drawing functions and its font, over any engine |
| [`src/PegasiOS/Apps/Interfaces/Wasm4Interface.cs`](../../src/PegasiOS/Apps/Interfaces/Wasm4Interface.cs) | the `wasm4` interface |

[A game console in an app](../../docs/app-architecture.md#a-game-console-in-an-app) has how the kernel runs a cartridge, and what holds it.

## Another cartridge

Another cartridge is another app of the same shape: a folder under `apps/` with the `.wasm` file in it, which `make apps` makes a package of. [A game from another console](../../docs/writing-an-app.md#a-game-from-another-console) has what it takes.
