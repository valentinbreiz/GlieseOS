# How an app runs

An app on GlieseOS is a package: a manifest, a layout and a WebAssembly module. The system comes with three, About, Settings and the Store, which the kernel embeds in its image. The Store installs the others on the storage, from an online repository. A package is the same on a phone and on a watch. This page tells it as it goes on the phone, and [Apps on the watch](apps.md) has what differs there. This page follows a package from its sources to a tap on one of its buttons. It covers the three choices the design stands on, the parts and where each is in the tree, what a package holds, the build, the loading, the contract between a module and the system, the permissions, how the code is called, what holds an app within bounds, the processes, the storage, the settings, what rings, the packages and the Store, a game console in an app, the engine, what all of it costs, and what is not there yet.

[Writing an app in C#](writing-an-app.md) is the same subject seen from an app's author.

## Three choices

### An app is a module in an interpreter

A Cosmos kernel is one program in one address space: there is no user mode for an app to be shut in. So the border is drawn by WebAssembly. A module reads and writes its own memory and calls the functions it imports, and it has no way to name anything else. The kernel runs it in an interpreter and compiles nothing to machine code.

### The system draws, the app reacts

An app's screen is a layout file, which the kernel builds with the phone's components and draws itself. The code never draws and never runs on its own: the kernel calls it for an event or a timer, and each call returns. The phone has one loop, so a call has to be short, and this keeps it short: the app changes what a few elements show, and the kernel does the rest.

### An interface is a permission

The system's functions are grouped in interfaces, and a package's manifest names the ones the app uses. The module is given those and no other, so the manifest is the whole list of what the app can do outside its own screen.

## The parts

```mermaid
flowchart TB
    subgraph build["Where the kernel is built"]
        sources["apps/Laps/<br/>the code in C#, the layout, the manifest"]
        sdk["apps/sdk/<br/>pegasi.wit and the classes an app calls"]
        netwasm["NetWasm<br/>(make apps)"]
        validator["WasmValidator<br/>the kernel's engine"]
        package["Resources/Apps/Laps/<br/>main.wasm, the layout, the manifest"]
        sources --> netwasm
        sdk --> netwasm
        netwasm --> validator
        validator --> package
    end
    subgraph kernel["In the kernel"]
        screen["AppScreen<br/>the app on the screen"]
        layout["ScreenLayout<br/>the UI kit's touch components"]
        app["WasmApp<br/>the loaded app: events, timers, limits"]
        interfaces["app, which every app has<br/>system, settings, bluetooth, notifications, alarms, wifi, memory, processes, storage, packages, wasm4,<br/>which the manifest names"]
        engine["IWasmEngine<br/>WACS"]
        module["the module<br/>its code, its runtime, its memory"]
        screen --> layout
        screen --> app
        app --> engine
        app --> interfaces
        engine --> module
        module -.->|imports| interfaces
    end
    package -->|embedded in the image| screen
```

| Path | What it holds |
|---|---|
| `apps/sdk/wit/pegasi.wit` | the contract: every function the system gives an app, and the two it calls in one |
| `apps/sdk/` | the app's side of the contract: `App.props`, which an app's project imports, and the classes its code calls |
| `apps/<Name>/` | an app's sources |
| `scripts/build-apps.sh` | `make apps`: compiles each app and writes its package |
| `scripts/publish-apps.sh` | publishes the packages the phone does not come with to the online repository |
| `tools/WasmValidator/` | validates a module with the kernel's engine, on the machine that builds |
| `Resources/Apps/<Name>/` | the built package of an app the phone comes with, which the kernel embeds |
| `packages/<Name>/` | the built package of any other app, which is published |
| `src/Apps/AppPackage.cs` | reads a manifest, from the image or from an installed package's file |
| `src/Packages/` | the phone's packages: the ones of the image, the ones installed, the repository's list, and what installs and removes one |
| `src/Network/` | what gets the address (`NetworkLink.cs`), what downloads (`SystemNetwork.cs`), how the network is set (`NetworkConfiguration.cs`), which `system` hands out, and the WiFi networks the device knows (`WifiNetworks.cs`, `WifiBook.cs`) |
| `src/Aura.UI/Screens/`, in the UI kit's repository | reads a layout and builds its components (`ScreenLayout.cs`), shows it with its dialogs and its keyboard (`PhoneView.cs`), and under `Elements/` the elements the code reaches by `id`. `IScreen.cs` is the app's screen as its code reaches it |
| `src/Shell/Phone/Layout/` | the two elements the kit does not have, those of the games: `Wasm4` and `GamePad` |
| `src/Shell/Phone/Screens/AppScreen.cs` | an app on the screen: loads it, stops it, unloads it |
| `src/Apps/WasmApp.cs` | a loaded app: its events, its timers and its limits |
| `src/Apps/Abi/` | the border: the names on a module (`AppAbi.cs`), and how a text or a list crosses (`AppReader.cs`, `AppWriter.cs`) |
| `src/Apps/Interfaces/` | what a module imports: `AppInterface.cs`, the `app` interface every app has, and the `*Interface.cs` a manifest can ask for, which `InterfaceFactory.cs` makes by name |
| `src/Hardware/` | what the kernel found of the machine when it started (`MachineFacts.cs`, which `MachineFactsReader.cs` reads), which `system` hands out |
| `src/Apps/Interfaces/SystemServices.cs` | what of the phone the interfaces work on, in one object: the processes, the machine's facts, the settings, the network, the storage |
| `src/Settings/` | the phone's settings, which `settings` reads and changes, and the file they are kept in (`SystemSettings.cs`) |
| `src/Timekeeping/` | the clock (`SystemClock.cs`), and the alarms and the timer (`Timekeeper.cs`), which `alarms` reads and changes |
| `src/Processes/` | the phone's processes |
| `src/Storage/` | the volume over Cosmos's file systems (`DiskStore.cs`), the files a device with no disk keeps in memory (`MemoryStore.cs`), what `storage` asks of a volume (`IFileStore.cs`) and what a path is (`FilePath.cs`) |
| `src/Wasm4/` | the WASM-4 console a `Wasm4` of a layout runs a cartridge in |
| `../Aura.UI/src/Aura.UI/Touch/` | the touch components a layout is built of, in the UI kit's repository |
| `src/Wasm/` | the engine: two interfaces the rest of the kernel names, and WACS behind them |

## A package

An app is a package: a folder of three files, laid out as [Aura's packages](https://github.com/aura-systems/Aura-Operating-System/tree/main/SRC/Packages) are, with a WebAssembly module where Aura has a Lua file. The game's has a fourth, its cartridge.

| File | What it holds |
|---|---|
| `package.xml` | the manifest: the app's name, its two other files, and the interfaces of the system it uses |
| a layout (`TaskManager.xml`) | the app's screen: cards of rows, switches, lists, buttons, labels, bars of commands, dialogs |
| `main.wasm` | the app's code |
| a cartridge (`cosmic-inw4ders.wasm`) | for an app that is a game console: the game, a module of its own that a `Wasm4` of the layout names |

## From the sources to the image

`make apps` goes through each folder of `apps/` that has a `package.xml`, in two steps:

1. `dotnet publish` with [NetWasm](https://github.com/zion-sati/netwasm). It writes the C# of the system's interfaces from `pegasi.wit`, compiles the app with the SDK's classes, and links one module. The module carries what the app uses of a core library, of a runtime and of a garbage collector.
2. `WasmValidator` validates the module with the engine the kernel runs it in, and the cartridges the app comes with: the other `.wasm` files of its folder. A module that is not valid stops here.

The package is then written: the module as `main.wasm`, the layout, the manifest and the cartridges. The package of an app the phone comes with goes under `Resources/Apps/<Name>/`: those apps are the ones `BuiltInPackages.cs` names, and the script reads that list. Every other package goes under `packages/<Name>/`, which `scripts/publish-apps.sh` publishes: see [Packages and the Store](#packages-and-the-store). A build that fails leaves the package that was there. The packages are committed, so the kernel's own build needs neither NetWasm nor the SDK it asks for.

The kernel's build embeds every file under `Resources/`. Before it does, it validates each one named `*.wasm` again, whatever put it there, and stops on one that is not valid.

Validation is what makes a module safe to run: it proves, before any of its code runs, that the code stays on its own stack and within the functions and the memory the module declares. It is also most of the time a module takes to load, and its result is the same every time. So the kernel does it once, where it is built, and loads the modules of its image without validating them again. Bytes that did not come through the build are validated on the phone: the modules of an installed package are, before the package is written to the storage, and again the first time each is read after the phone starts.

## Opening an app

When the phone starts, the kernel reads the manifest of each package of its image (`s_folders` in `BuiltInPackages.cs`: About, the Store and Settings) and of each package installed on the storage, and the shell gives each a tile: the image's first, then the installed ones by the name under their tile. A package whose manifest cannot be read gets no tile and a line in the log. A package the Store installs or removes while the phone runs gets or loses its tile at once.

Nothing else happens until the tile is opened. Then `AppScreen` loads the app, in this order:

1. It builds the layout: the components, and an element for each `id`. A component is one of the UI kit's touch components (a button, a row, a list, a bar of commands, a dialog) or one of the shell's own (a gamepad, a console's screen). A `Wasm4` gets its console here, with the cartridge it names loaded in it.
2. It reads the module: from the image, or from the installed package's file, which the kernel holds in its memory. The module of an installed package is validated here the first time, which makes the opening wait (136 and 151 ms for panelpon4's app module in the virtual machine, against 1,032 and 2,070 ms with WACS 0.16): the screen says `Opening Files...` in a frame of its own first.
3. It gathers what the module may import: the `app` interface, which every app gets, and one set of functions for each interface the manifest names.
4. The engine instantiates the module with those imports. An import nobody gave stops the load here, and so does a module that starts with more memory than an app may have.
5. It calls `cm32p2_initialize`, where the module's runtime sets itself up.
6. It puts the components on the screen and lists the app as a process.
7. It calls `start`, the app's own code: the app fills its screen and says which events and timers it answers.

A failure before `start` leaves the screen with `Not loaded:` and the reason, which is also in the log. The shell goes on, and the next time the tile is opened the load is tried again. A fault in `start` itself stops the app as a fault in any later call does: see [Within bounds](#within-bounds).

An app that is loaded stays loaded when Home is pressed or another app is shown over it. It keeps its module and its memory and waits. Back from its main page ends it, as End task in the Task Manager does: its module and its memory go, and the next time its tile is opened it is loaded again.

## The contract

`apps/sdk/wit/pegasi.wit` is written in [WIT](https://github.com/WebAssembly/component-model/blob/main/design/mvp/WIT.md), the interface language of WebAssembly's component model. It declares twelve interfaces (`app`, `system`, `settings`, `bluetooth`, `notifications`, `alarms`, `wifi`, `memory`, `processes`, `storage`, `packages`, `wasm4`) and one world, `program`, which imports the twelve and exports two functions. This is the world, without its comments:

```wit
world program {
  import app;
  import system;
  import settings;
  import bluetooth;
  import notifications;
  import alarms;
  import wifi;
  import memory;
  import processes;
  import storage;
  import packages;
  import wasm4;

  export start: func();
  export run: func(action: u32);
}
```

Both sides are written from that file. NetWasm generates the app's side in C#. The kernel's side is written by hand, under `src/Apps/Interfaces/`.

NetWasm builds a plain module, not a component, and gives the world's parts these names on it:

| In the world | On the module |
|---|---|
| the function `find` of the interface `app` | an import named `find`, from `cm32p2\|pegasi:os/app@0.1` |
| `start` | the export `cm32p2\|\|start` |
| `run` | the export `cm32p2\|\|run` |
| what the caller calls once an export has returned, for the module to tidy up | the exports `cm32p2\|\|start_post` and `cm32p2\|\|run_post` |
| the module's memory | the export `cm32p2_memory` |
| the module's allocator | the export `cm32p2_realloc` |
| what sets the runtime up | the export `cm32p2_initialize` |

A module knows numbers only. The other values cross the border laid out as the component model's [canonical ABI](https://github.com/WebAssembly/component-model/blob/main/design/mvp/CanonicalABI.md) says:

| Value | How it crosses |
|---|---|
| a number, a boolean or a case of an enum, as an argument or a result | one 32-bit integer |
| a set of flags, as the buttons held on a gamepad | one 32-bit integer, a bit for each flag |
| a text | an address in the module's memory and a length in bytes, in UTF-8 |
| a list | an address and a count |
| a record | its fields one after the other, each at a multiple of its own size. A process is 20 bytes: its id, the address and the length of its name, two bytes for `app` and `running`, its CPU time. An entry of a folder is 24: the address and the length of its name, a byte for `folder`, then its size, 64 bits, from the sixteenth byte. A row of a list is 28: a byte for its picture, then the address and the length of its title, of its note and of its detail |
| a text, a list or a record a function returns | the function takes one more argument, the address where the kernel writes it: a text's address and its length, a list's address and its count, a record's fields |

Two things cross as numbers that mean nothing outside the app:

- An element of the layout. `app.find` answers a number, from 1, that only this app's `AppInterface` resolves. A number the app was never given stops it.
- An action. `App.On` and `App.Every` keep the app's delegate in a list of the SDK and give the system its place in it. The kernel calls `run` with that number.

### What the kernel checks

The kernel trusts nothing a module hands it:

- Every address and length is checked against the module's memory before a byte is read.
- A text of more than 4096 bytes and a list of more than 1024 rows in one call are refused, which stops the app. What is read is copied into the kernel's own memory.
- To return a text or a list, the kernel needs room in the module's memory, and it hands back a text of any length: what was typed in a text box, the name of a process. It calls the module's allocator, from inside the function the module called, and checks the address it answers before writing there. The allocator is the app's code, so it is believed no more than the rest.
- The memory is asked for again after each call into the module, which may have grown it.

## Permissions

The `Uses` elements of a manifest are the app's permissions. The Task Manager's manifest has three:

```xml
  <Uses interface="system" />
  <Uses interface="memory" />
  <Uses interface="processes" />
```

For each one the kernel makes the functions of that interface and hands them to the engine under the interface's import name. The engine matches every import of the module against what it was handed. A module that imports a function of an interface its manifest does not name has an import nobody gave: it is not loaded.

This check is the engine's own, and it is made each time a module is loaded, validated at build or not.

NetWasm leaves out an import the code never reaches. So a module's imports are what its code can call, and an app that does not use `Processes` imports nothing of it.

| Interface | What it gives | Who has it |
|---|---|---|
| `app` | the elements of the app's own layout, its events, its timers, a line in the log, leaving its own screen | every app |
| `system` | the phone's up time, the date and the time in its time zone, what the kernel found of the machine when it started (the panel's size and its display, the cores online, the memory, the first disk, the pointer, the kernel's version), whether it is a watch or a phone, the battery, how far the device is on its network, and how that network is set now: its device and its hardware address, and the address, the subnet mask, the gateway and the DNS server | an app whose manifest names it |
| `settings` | the settings: the accents there are, the accent, the tiles, the wallpaper, the time zone, the clock, the time from the network or by hand, and an address from a DHCP server or one set by hand; changing each | an app whose manifest names it |
| `bluetooth` | the phone paired with the device: how far the device is with it, turning Bluetooth off and on, forgetting the phone. The code of a pairing is the system's to show | an app whose manifest names it |
| `notifications` | the last 20 notifications of the phone paired with the device, with what they say; dismissing one or all, on the phone too | an app whose manifest names it |
| `alarms` | the alarms, 20 at most, and the timer, which ring with the app closed; adding, changing and removing them | an app whose manifest names it |
| `wifi` | the WiFi networks around, which one the device is on, is joining or did not join, and why; looking around again, joining one, leaving it, forgetting one. No function gives a password back | an app whose manifest names it |
| `memory` | the page allocator and the collector, in figures | an app whose manifest names it |
| `processes` | what the phone runs, the CPU time and the memory of each; ending an app, showing one | an app whose manifest names it |
| `storage` | the folders and the files of the phone's volume: what a folder holds, a part at a time; making one, renaming, deleting; reading and writing a text file, in the app's memory or in a TextArea; opening a file in the app that opens its kind; setting up a blank disk. The file of the WiFi networks' keys is refused to every app | an app whose manifest names it |
| `packages` | the apps the online repository offers and the ones the phone has; installing one from the repository, removing one, opening one | an app whose manifest names it |
| `wasm4` | the WASM-4 consoles of the app's layout: running the frames of a cartridge of its package | an app whose manifest names it |

## Calling the code

The kernel has one loop, and everything runs in it. On each pass the shell lets the screen shown take the finger and the keys, then gives it its turn, then draws if something changed.

A tap on a button of an app goes this way:

```mermaid
sequenceDiagram
    participant C as The components
    participant L as ScreenLayout
    participant A as WasmApp
    participant I as AppInterface
    participant M as The module
    C->>L: a tap on Lap, its Click
    L->>A: Raise("lap")
    A->>M: run(0)
    M->>I: app.set-items(3, rows)
    I->>C: the list's new rows
    M-->>A: returns
    Note over A: a fault, an end the app asked for or a component<br/>that changed size is dealt with now
```

1. The button calls the handler the layout gave it for `onClick="lap"`.
2. `WasmApp.Raise` looks up the action the app gave for `lap` and calls `run` with it. An event the app gave no action for is a line in the log.
3. The app's code runs. Each of its calls to the system is a function of the kernel, which changes a component or answers a figure. An event carries no value: the code asks the component, for a list which row was tapped and which are marked (`app.selected-index`, `app.marks`), for a field what was typed (`app.text`).
4. The call returns. Only then does the screen act on what happened during it: the app stopped, the app asked for its own end, a component wants another size and the others have to move, another page of the layout was shown, a dialog was opened or closed, or the app asked to leave its screen.

A timer goes the same way from step 2. The screen shown ticks its app on each pass, and a timer that is due calls `run` with its action.

Only the app on the screen is called. An app that waits gets no event and no tick, and a timer that came due several times while it waited runs once when it is shown again.

### Dialogs, the keyboard and Back

A `Dialog` of a layout has no place among the screen's elements. The app's code opens it (`app.show`), and the screen then puts a layer over all it shows: the screen as it was, dimmed, the dialog in the middle, and the keyboard under it when the dialog has a `TextField`. While the layer is there, nothing under it takes the finger. The dialog's first button closes it and raises nothing. Its second button, or Enter in its field, closes it and raises its `onAccept`: the code then reads what was typed (`app.text`). One that holds `Button`s closes and raises the `onClick` of the one tapped.

The keyboard on the screen types as a keyboard on the dock does. A tap on a key queues a key where the UI kit keeps the keys of the kernel's keyboards, and the field reads it there, so a field does not know which keyboard typed.

A `TextArea` takes the keys while it edits, from a tap on its text. The screen then shows the keyboard at its bottom, on the navigation bar, where a dialog's is, and places the layout above it: the `CommandBar` goes up over the keys, and the text area is shorter, its caret still in sight. Back hides the keyboard, and the layout goes down again.

Back is the shell's, and an app can take it. A `Screen` with `onBack` has that event raised in place of being left, and the app leaves when its code says so (`app.leave`): Files goes to the folder above, and leaves from the top one. A dialog that is open takes Back first, which closes it, then a `TextArea` that edits, which hides its keyboard. An app whose code stopped takes it no more: Back leaves its screen. Leaving that way, by the shell or by `app.leave`, ends the app: Back goes out of the app from its main page, where Home leaves it where it was. An app that waited is told when its screen comes back, by the event its `Screen` names in `onShow`: the Store reads the repository's list again.

## Within bounds

A module cannot reach outside itself, but it could still take all the memory or never return. Two limits hold it, both constants of `WasmApp`:

| Limit | Value | What happens past it |
|---|---|---|
| The module's memory | 64 pages, 4 MiB | growing fails as it does when memory runs out, and the app's runtime throws an `OutOfMemoryException` |
| One call into the app | 20 million instructions | the call is stopped, and the app with it |

The module declares its own memory, and what it declares is not believed. The Task Manager's module says its memory may grow to 2 GiB: the engine sets the maximum to the kernel's figure whatever the module says, and refuses a module that starts above it.

An app also answers 64 events, has 8 timers and holds 256 elements at most.

A cartridge is a module too. It is held to its memory as an app is, and not to a budget: [A game console in an app](#a-game-console-in-an-app) says what holds it and what does not.

An app is stopped by anything it cannot go on from:

- a trap in its code;
- an exception its code did not catch. The kernel sees only that one was thrown, so the SDK writes the exception's message to the log before it leaves the module;
- a call past its budget;
- a call the system refused: an element the layout does not have, a property an element does not have (the rows of a label, the marks of a button), an address outside the memory, a text too long;
- a cartridge of its own that stopped;
- an allocator that answers an address that is not room in the module's memory.

A stopped app is never called again. Its screen keeps its last picture with `Stopped:` and the reason under it, its process ends, and the shell goes on. Opening the tile again loads it afresh.

## Processes

Every app whose module is loaded is a process, and so is the shell. `ProcessTable` lists them: the shell first, then the others in the order they started. A cartridge has no process of its own: it runs inside a call of its app, and its time is the app's.

They all run on the one loop, which tells the table where its time went. What a pass spends in the screen shown (its components, its app's code, the drawing of its screen) is that app's. The rest of the pass is the shell's. The time the loop waits is nobody's.

Memory is told apart the same way. Only the app shown runs, so what the heap grows by while it is shown is its own: its module, what the engine makes of it, the memory of the module, what its screen is drawn with. The kernel reads the heap right after each collection, when no garbage is left in it, and collects at once when an app is opened, left or ended (`ProcessTable.CountMemory`). The shell has the rest of the memory in use, with the room the collector keeps free. So the processes together make the `Memory` the Task Manager shows. In the PinePhone virtual machine most apps hold 8 to 12 MB, of which the picture of the screen is 3.6 MB and the module's own memory 0.3 MB once started.

The `processes` interface reads that table (`processes.all`, and `processes.memory` for one process) and does two things to a process: end it and show it. The shell cannot be ended. An app that asks for its own end is running at that moment, and a module cannot be dropped under its own code: it goes once the call returns.

## The storage

The phone's storage is one volume: the first partition of the first disk the kernel found, in FAT, which any other system reads. `DiskStore` mounts it when the kernel starts, at a place of the kernel's own tree that nothing else knows, and the `storage` interface is how an app reaches it. Files and the Text Editor are the apps of the phone that do.

### What the kernel does with a disk

The kernel never writes to a disk on its own. It looks at the disk once, when it starts, and the storage is in one of four states, which `state` answers:

| State | The disk | What the kernel did |
|---|---|---|
| `ready` | has a FAT volume in its first partition | mounted it |
| `blank` | has no partition, and nothing but zeros in its first mebibyte | nothing |
| `unreadable` | holds anything else: a partition table with no partition, a first partition that is not FAT, a file system laid on the disk with no table | nothing |
| `no-disk` | there is none | |

The zeros are what tells a blank disk from one that was laid out with no partition table. A file system or an encrypted container keeps what names it within the first mebibyte, and so does a partition table.

`set-up` is the one function that writes where no volume is, and it answers `not-ready` unless the state is `blank`. It makes a partition table with one partition, from the first mebibyte to the end of the disk, formats it in FAT32, mounts it and makes five folders: Documents, Downloads, Music, Pictures and Videos. Files asks in a dialog before it calls it. That care is Files' own, and any app with the interface can call the function: what the kernel holds to is that nothing but a blank disk is ever set up.

### Paths

An app names a place by a path from the volume's root: `/`, or names with one `/` before each, as `/Documents/Notes`. `FilePath.IsValid` checks every path before the store sees it. A name is not empty, is not made of dots alone, has 255 characters at most, and holds no `\` and no control character. So no path names the folder above the root, the kernel's own tree or another volume. A text that tries is no path, and is answered `bad-path` without the volume being asked.

FAT has rules of its own, which the store applies, because Cosmos's driver writes any name it is given. FAT does not keep a name as it is written when it has one of `" * : < > ? |` in it, a space at either end or a dot at the end: `create-folder` and `rename` answer `bad-path` for such a name. A name is found whatever its case and listed in the case it was made with, so `/documents` is `/Documents`.

### Answers, not faults

A folder that is gone, a name that is taken, a name the volume does not keep: on a volume these happen to an app that made no mistake. So they are answers. Every function but `state` gives a `file-result`, and the app goes on:

| `file-result` | When |
|---|---|
| `done` | |
| `not-found` | nothing has that path, or the folder it would be in is not there |
| `already-exists` | something has the path a folder was to be made at, or the name an entry was to take |
| `bad-path` | the text is no path, names the root where a root cannot be, or ends with a name the volume does not keep |
| `not-ready` | the storage is not in the state the function needs |
| `failed` | the volume or the disk refused. The log says why when the kernel knows |
| `too-large` | a file, or a text to write, is larger than 64 KiB |
| `not-text` | a file holds something else than a text in UTF-8 |
| `no-app` | no app of the phone opens a file whose name ends that way, or the path is a folder's |

What stops an app here is what stops it with any interface: a text outside its memory or longer than 4096 bytes (64 KiB for `write-text`), an answer it gave no room for, or an element that is no `TextArea` where one is asked for.

### A folder's listing

`read-folder` answers a part of a folder. The app gives an order, by name or by size, the folders first in both, then a place in the folder listed that way and a count. The answer is a record: the result, the entries from that place, 1024 at most, and how many the folder holds in all. An entry is a name, whether it is a folder, and a file's size in bytes.

The kernel sorts and the app takes a part at a time, because the two do not pay the same price. Sorting a thousand names costs the kernel little: a part of a folder of 1100 files takes some 10 ms more to read than a part of a folder of 42. To an app's code, an entry read, sorted and given a row with a picture and a note is some twenty thousand instructions, and a call may run 20 million: a folder of 1024 entries taken whole stopped the app. So Files reads 48 entries, then the 48 that follow each time its list nears its last row, which the list's `onEnd` tells it.

The kernel reads the folder whole and sorts it before it writes a byte in the app's memory, because the app's allocator runs between two entries, and it is the app's code. It does so for each part and keeps nothing between two calls: a folder that changed between two parts is listed as it is at each.

### Renaming and deleting

`rename` gives an entry another name in the folder it is in. The new name is one name, checked as the names of a path are, and never a path: it moves nothing. A name that differs from the old one by its capitals alone is the same name to the volume, which finds the entry itself in the way, so the store gives the entry a name aside first and then the one asked for.

`delete` removes a file, or a folder with all it holds, the deepest first. When it answers `failed` for a folder, a part of what the folder held may be gone. Files says what will be deleted in a dialog and waits for its answer: as for `set-up`, that care is the app's.

### Texts

A file is read and written as a text, not as bytes. `read-text` checks that a file's bytes are UTF-8 with no zero among them, and answers `not-text` when they are not: an app never has to tell a text from a picture. A byte order mark at the start of a file is not part of its text. `write-text` writes a text in UTF-8, in place of the file of that path when the app says so, and answers `already-exists` otherwise. A text is 64 KiB at most each way, and the kernel tells `too-large` before it reads a byte of a text that is longer.

A text that goes into the app's memory costs the app's code: NetWasm turns UTF-8 into the UTF-16 of a C# string and back one character at a time, some 115 instructions a character. Counted on Linux with the kernel's own files, a text of 64 KiB opened in a text area through the app (`read-text`, then `set-text`) took 15.1 million instructions of the 20 million a call may run, and saved (`text`, then `write-text`) 15.0 million; with the ends of lines of a Windows file turned to line feeds and back, 16.8 and 18.6 million. A call of 20 million instructions is 2.3 s in the virtual machine.

So `load-text` and `save-text` move the text between a file and a `TextArea` of the app's layout without it passing through the app: the app names the file and the element. The same text then costs the app 11,000 to 18,000 instructions a call. The text area keeps the ends of the file's lines: a file whose lines end with a carriage return and a line feed shows line feeds alone, and `save-text` writes a carriage return before each again. An app that sets the area's text itself (`set-text`) has line feeds.

### Opening a file in another app

A manifest can name the endings of the files its app opens, `<Opens ending="txt" />`: letters and digits after the last dot of a name, 16 at most. `open` asks the system to show the app that opens a file, with that file. The system takes the first package whose manifest names the file's ending, whatever its case, the ones the phone comes with first, then the installed ones in the order they were read. It shows that app once the action that asked has returned, and has it read the path (`app.opened-file`) in the event its `Screen` names for it (`onOpen`). A name that starts with its only dot, as `.profile`, has no ending.

The choice is the system's and not the asking app's: Files asks for a file to be opened, and does not know which app will. Any app with the `storage` interface can ask, and any app can name endings. `open` answers `no-app` when no app opens the file, and Files then tells of the file in a dialog. The app that opens a file stays loaded until Back ends it, as any app: a second file opened meanwhile reaches it where it was.

### What it leaves out

- Bytes. A file is read and written whole, as a text of 64 KiB at most: no function reads a picture, copies a file or moves one to another folder.
- A choice of the app a file opens in. The first package that names the ending takes the file.
- Dates. Cosmos's driver stamps none on what it makes, and the interface gives none.
- The room left on the volume. The driver counts the free clusters each time it is asked, which takes 1.3 to 2.1 s on the 32 GB volume.
- The case of some names. A name another system wrote in lower case in a short entry, as `note.txt`, is listed in capitals: the driver does not read the two bits that say so. A longer name, or one in mixed case, is listed as it was written.

## The settings

The phone's settings are the kernel's (`src/Settings/SystemSettings.cs`), and the `settings` interface is how an app reads and changes them. Settings is the app of the phone that does.

| Setting | What it takes | Where it shows |
|---|---|---|
| The accent | one of ten colors, by its place in the list `accents` gives | the skin: the buttons, the switches, the pictures of the lists, what is selected |
| The tiles | the accent on every tile, or three colors in turn | Start |
| The wallpaper | the picture, nothing, or the fractals | Start, or the watch's face |
| The time zone | a difference with UTC, a whole number of quarters of an hour from -12:00 to +14:00 | the clocks of the status bar and of Start, and `system.time` |
| The clock | 24 or 12 hours | the clocks of the status bar and of Start |
| The time | from a time server of the network, or a time and a date set by hand. It lasts until a restart | every clock |
| The address | from a DHCP server, or an address, a subnet mask, a gateway and a DNS server set by hand | the network, at once |

A change is checked, then in force when the function returns, then written to the storage: `/System/Settings.txt`, a line a setting, which the kernel reads when it starts, before the shell draws anything. It answers `saved`, `not-saved` when the storage has no volume or refused to write the file, and `invalid` for a value the setting does not take, which changes nothing. An app that asks for something no setting takes goes on: what it gave is an answer, not a mistake of the border. A line of the file the kernel does not read is left out with a line in the log, and an address set by hand that is no address leaves the phone asking a server.

The shell does not wait for a call to draw a change. A setting that changed moves a revision of the settings, and the shell compares it with its own at the end of each pass: when they differ, it paints the skin's sheet in the accent, makes Start again and writes the clock. The skin is drawn once, in blue, by `scripts/make-skin.py`, which also writes `PegasiAccent.png`: for each pixel of the sheet, how much of it is the accent (red) and how much the color of a pressed button (green). Painting the sheet in another accent moves each pixel by those shares of the difference between the two colors, channel by channel (`Theme.UseAccent`, in the UI kit). For each of the three other accents tried (green, red, slate), the script's own drawing in that accent and the blue sheet painted with the mask differ by one level of a channel at most, on 583 to 699 of the sheet's 88,894 pixels that are drawn.

The machine's clock is taken as UTC, and moved to the time a server of the network gives (`src/Timekeeping/SystemClock.cs`). A time zone is only a difference with it: the phone has no table of the world's zones and of their summer times.

## What rings

An app that is closed has no code to run, and an alarm has to ring. So the alarms and the timer are the system's (`src/Timekeeping/`): the kernel's loop looks at them at each pass, and a shell shows what rings over everything else (`src/Shell/RingScreen.cs`). An app sets them through the `alarms` interface, as [Clock](../apps/Clock/README.md) does.

- They are the device's and not one app's: every app that asks for `alarms` sees them all, and the Store's dialog says that a package does.
- They are in memory. They last until the device restarts.
- When the last package that asks for `alarms` is removed, they go with it (`PackageManager.cs`): no app is left to stop one that rings every day.

What an app needs to find again and that does not ring, it has the system keep: a text of 4096 bytes at most (`app.keep`), which is its package's (`src/Apps/KeptText.cs`), goes with it, stays when the Store updates it, and lasts until the device restarts too. Clock's says when its stopwatch was started, its laps and the cities chosen.

## Packages and the Store

The phone comes with the packages of its image, and gets the others from an online repository. The Store is the app that does it, and it is an app like the others: what it reaches is the `packages` interface.

### The repository

A repository is an address, `https://aura.valentin.bzh/pegasi` in the kernel (`PackageRepository.DefaultUrl`), with two things under it, as in Aura's:

- `repository.json`, the list: an array of objects whose values are texts. `name`, `display-name`, `description`, `author` and `version` are what each package's manifest says, `link` is the address of the package, `size` its size in bytes, and `uses` the interfaces it asks for, with a space between two.
- `packages/<Name>.pkg`, a package: a zip archive with the package's files at its root, the notices of what its module carries (`NOTICES.txt`) and the license files of its sources. The files are stored in the archive as they are, not compressed: the kernel has nothing to inflate them with.

`scripts/publish-apps.sh <destination>` writes both from the folders of `packages/`, into a folder or over rsync. An archive depends on its files alone, so publishing twice gives the same bytes. The script replaces `packages/` and `repository.json` and nothing else, and refuses a destination whose list links to another address.

### What the kernel takes of a download

Nothing on its word. A download is an http or https GET (`SystemNetwork`, over [Cosmos.Network.Http](https://github.com/CosmosOS/Cosmos.Network.Http)), with a bound on what it takes: 256 KiB for a list, 4 MiB for a package. Over https the server proves itself with a certificate that leads to one of Mozilla's roots, which the library carries, and names the host. The network device takes its address from a DHCP server as soon as the kernel starts, on a thread of its own, which asks again until one answers. A download waits five seconds for that address at most, and an app that reads how the network is set waits for nothing.

Of the list, an entry is left out when its name is not a package's (letters and digits, 64 at most), or when its link is not under the repository's own address.

Of a package (`PackageArchive`, `PackageManager`), in this order:

1. The archive: every place and every size it gives is checked against the bytes there are before a byte is read, each file against the CRC-32 the archive keeps of it, and a file's name is one name, with no folder in it. An archive that is compressed, encrypted, in several parts or of more than 32 files is refused.
2. The manifest: it is read as any package's, and names the files the archive holds.
3. The list: the package has the name the list gave, and asks for the interfaces the list said and no other. So what the Store's dialog showed before the install is what the app gets.
4. The code: the engine validates every module of the package, its cartridges with its code.

Then the package's file is written to the phone's volume, `/Apps/<Name>.pkg`, under another name first: the package that was there stays until the new one is whole. A package that fails anywhere leaves the phone as it was, and the log says why:

```
[GlieseOS] packages: /Apps/BadCrc.pkg: 'main.wasm' is damaged: it is not the file the archive was made with.
[Store] install BadCrc: invalid
```

Packages are not signed. The phone trusts the one repository whose address is built in its kernel, as far as TLS proves it, and a disk as far as whoever wrote it: when the phone starts, each `.pkg` file of `/Apps` is read as an installed package, with the interfaces its own manifest asks for. Nothing written beside a module is taken as proof that it was validated: the kernel validates it itself, the first time it reads it after each start, and keeps the bytes it validated.

### The interface

| Function | What it does |
|---|---|
| `repository` | the repository's address, to show |
| `refresh` | downloads the list |
| `all` | the packages: the list's, each with what the phone has of it, then the installed ones the list does not have |
| `install` | downloads a package of the list, checks it and installs it, in place of the one of that name, and shows how far it is on a `Button` of the app's layout |
| `remove` | takes an installed package off the storage: its app ends, and its tile goes |
| `open` | shows the app of a package the phone has |

An app names a package by its name, and gives no address: the system downloads from the repository it has. A package of the image is neither installed over nor removed. What goes wrong is the answer of a request (`no-network`, `unreachable`, `invalid`, `not-found`, `part-of-system`, `no-storage`, `failed`), not a fault of the app.

The phone waits while the system downloads and validates, as it waits for any call. So the Store says what it is about to do on its screen, returns, and does it from a timer, once a frame has shown the words.

### How far an install is

An install takes seconds, and the kernel's loop draws nothing while a call runs. So `install` takes a `Button` of the app's layout with the package's name, and the system fills that button from the left as the install goes. The button takes no tap meanwhile, and is as it was once the call returns. An element that is no button stops the app, as any call the system cannot make sense of.

Each time the install is further, `InstallProgress` has the shell put the screen on the panel from inside the call (`PhoneShell.ShowFrame`): what changed is drawn, and nothing else of a pass happens. No pointer and no key is read, and no code of the screen runs. A frame takes the install the time it takes to draw, so one is shown when the progress moved, and a quarter of a second at least after the one before.

What the progress is made of:

| Part of an install | Hundredths | What moves it |
|---|---|---|
| The download | 50 | the bytes received, of the bytes the server said: the HTTP library hands a body over four kilobytes at a time |
| The check | 45 | the bytes of the modules the engine has validated, of those of every module of the package |
| The write | 5 | nothing: it is done in one step |

The shares are what each part takes of an install in the virtual machine, over five installs (Files, Cosmic Inw4ders and the Task Manager once, panelpon4 twice): downloaded in 269 to 391 ms, checked in 193 to 354 ms, written in 17 to 65 ms.

The engine does not say how far a validation is: WACS validates with rules of its own, which say nothing until a module is done. So the check moves a module at a time. Those checks took 193 to 354 ms, where WACS 0.16, which said which function it was at, took 2.0 to 5.5 s for the same packages: a frame of the install comes a quarter of a second at least after the one before, so a finer measure would show one frame more at most.

An app that asks for `packages` can install and remove apps without a word: the Store asks in a dialog, and nothing makes another app ask. The dialog the Store shows before an install names it, as it names every interface a package asks for.

### The network

The virtual machine has a network device (virtio-net, behind QEMU's own NAT), and the phone itself has none the kernel can drive: no driver for its Wi-Fi or its modem. Without a device, or without an address, `refresh` and `install` answer `no-network`, and the Store lists what is installed.

## A game console in an app

Cosmic Inw4ders is a game for [WASM-4](https://wasm4.org), a small console whose cartridges are WebAssembly modules. The phone runs the cartridge as its author built it, in an app that is the console around it.

```mermaid
flowchart LR
    subgraph package["The package"]
        code["main.wasm<br/>the app's code, in C#"]
        cartridge["cosmic-inw4ders.wasm<br/>the cartridge"]
    end
    subgraph kernel["In the kernel"]
        app["WasmApp"]
        pad["GamePad<br/>a component of the shell"]
        console["Wasm4Console<br/>the memory, the drawing functions"]
        view["Wasm4View<br/>the console's screen on the panel"]
    end
    code -->|runs in| app
    cartridge -->|runs in| console
    app -->|app.buttons| pad
    app -->|wasm4.run| console
    console --> view
```

Three things are in the app's package for it:

- The cartridge, a `.wasm` file beside the app's own module.
- Two elements in the layout: `<Wasm4 id="console" cartridge="cosmic-inw4ders.wasm" />`, the console's screen, and `<GamePad id="pad" a="X" b="Z" />`, four directions and two action buttons.
- `<Uses interface="wasm4" />` in the manifest. A layout with a `Wasm4` in a package that does not ask for the interface is not loaded.

The kernel loads the cartridge when it builds the layout, into a console of its own (`src/Wasm4/`): 64 KiB of memory, which the console gives the cartridge, and the functions a cartridge imports to draw. The cartridge is in another instance of the engine than the app, and neither reaches the other's memory.

The console does nothing until the app says so. On a timer, the app's code reads the buttons held on its gamepad (`app.buttons`) and has the console run the frames that are due (`wasm4.run`), with those buttons held. The kernel runs the cartridge's `update` for each frame, inside that call, then copies the console's screen to the panel. So the app keeps the time and maps the buttons. The cartridge's code runs in the kernel's engine, and what it draws is drawn by the kernel's own code.

What holds a cartridge:

| Limit | Value | What happens past it |
|---|---|---|
| The cartridge's memory | 1 page, 64 KiB, which the console gives it | a cartridge that defines a memory of its own is not loaded |
| Frames in one call of `wasm4.run` | 6, a tenth of a second of the game | the app is stopped |

A cartridge that traps, or that hands the console an address outside its memory, is stopped. The app then stops, and its reason says `wasm4.run: the cartridge stopped:` and why.

A cartridge has no budget: it runs in the engine's fastest interpreter, which counts nothing ([The engine](#the-engine)). One that never returns from a frame, or from its start, holds the phone: the kernel has one loop, and nothing else runs until the phone is started again. An app's own code still has its budget, and the frames a call may run are still six. In the interpreter that counts, panelpon4's game ran at 21 frames a second in the virtual machine, about a third of its speed; it runs at 58 in the register interpreter ([The engine](#the-engine) has the measures).

What a cartridge traces goes to the log after the app's name. A finger on the console's screen is the cartridge's pointer. The console has no sound yet, and what a cartridge saves is lost when its app ends.

## The engine

The kernel names two interfaces, `IWasmEngine` and `IWasmInstance`, and nothing of what is behind them. Today that is [WACS](https://github.com/kelnishi/WACS), an interpreter written in C#. The seam is there so that the engine can change, to an interpreter of Cosmos's own when there is one.

A module runs in one of two of WACS's interpreters, and a host picks one by what it asks for in `WasmLoadOptions`:

| | The register interpreter | The other one |
|---|---|---|
| Speed | the fastest of WACS's | slower |
| A function of the kernel calls the module back | no | yes, one call back at a time |
| Counts instructions | no | yes |
| Runs | the cartridges | the apps |

An app needs both of what the first one lacks. The kernel calls the module's allocator while the module waits for the function it called, and a call has a budget. A cartridge needs neither: the console never calls it back, and it has no budget. So the apps run in the slower interpreter and the cartridges in the faster one.

The register interpreter turns each function of the module into code for registers when the module is loaded, and runs a function it leaves alone (one with exceptions or SIMD, for one) in WACS's switch interpreter, which it stands on. Loading a cartridge takes longer for it: panelpon4's took 215 to 345 ms in the virtual machine, against 149 to 200 ms in the other interpreter. Its frames then run about four times as fast:

| A frame of panelpon4 in the virtual machine, the cartridge's code alone | The other interpreter, with a budget | The register interpreter |
|---|---|---|
| The title | 51.3 ms, 16 frames a second | 11.6 ms, 54 frames a second |
| The menus | 12.0 ms, 52 | 3.2 ms, 59 |
| A marathon | 39.7 ms, 21 | 9.0 ms, 58 |

Medians of three boots of each, taken in turn, with WACS 0.18.1; the frames a second are those the app counts, where the game is written for 60. On Linux a frame of the marathon takes 2.1 ms in the first and 0.47 ms in the second, and every frame of Cosmic Inw4ders and panelpon4 is the same in both.

## What it costs

Measured on the Task Manager in the PinePhone virtual machine, which emulates the phone's CPU. Nothing here was measured on a real PinePhone.

| | |
|---|---|
| The module | 74 KB, from about 350 lines of C# |
| Loading it | 140 to 210 ms |
| Its `start` | 10 to 60 ms |
| A refresh of its screen, once a second | 7 ms |
| The longest refresh | 240 ms, about one in 1350: one in which the app's collector runs |
| Its memory | 320 KiB once started, 1.3 MiB at most |
| A call of 20 million instructions | 2.3 s |

On About, the smallest app of the phone, on Cosmos 3.0.101, eight boots or more of each kind:

| | |
|---|---|
| The module | 37 KB, from 53 lines of C#, before it had the battery: 44 KB since |
| Loading it, as the first module after a boot | about 140 to 220 ms |
| Loading it, after another module | about 90 to 140 ms |
| Its `start` | about 10 to 20 ms |

On Files, the largest, on Cosmos 3.0.97:

| | |
|---|---|
| The module | 112 KB, from 904 lines of C# |
| Loading it, as the first module after a boot | 220 to 245 ms |
| Its `start`, which reads the top folder | 64 to 73 ms |
| Opening a folder, or reading the 48 entries that follow | 85 to 95 ms in a folder of 42 entries, 97 to 103 ms in one of 1100 |
| All in a folder of 1100, which reads 432 entries more and marks 480 | 0.9 s |
| Its longest calls, counted on Linux with the kernel's own files: 288 entries read at once, and 480 files deleted at once with 192 entries read again | between 1.5 and 2.5 million instructions, and between 3.5 and 5 million, of the 20 million a call may run |
| Looking at the disk when the phone starts | nothing that shows: 7.2 to 7.9 s to the home screen with a volume to mount or a blank disk, 7.4 to 7.7 s for the kernel before it, three boots each |

On the Store, and on the apps it installs from the online repository, on Cosmos 3.0.97, over three runs of its scenario:

| | |
|---|---|
| The Store's module | 69 KB, from 708 lines of C# |
| Loading it, as the first module after a boot | 202 to 254 ms |
| Its `start` | 58 to 59 ms |
| Downloading a package of 111 to 151 KB, over https | 264 to 317 ms |
| Checking it: the archive, the manifest, and the engine's validation of its modules, with the frames that show how far it is | 2.3 to 2.7 s for the game's and the Task Manager's, 4.3 to 4.4 s for Files', the first of the three |
| Writing it to the volume | 17 to 34 ms |
| Opening Files for the first time after a boot, behind `Opening Files...`: the validation of its module | 3.2 to 3.8 s |
| The kernel's image | 68.3 MB, where it was 56.9 MB: the HTTP client, TLS, and the roots a certificate is checked against |
| Booting to the home screen | 7.4 to 8.0 s, and 7.5 to 7.6 s for the kernel before it, three boots each in turn |

About was a screen the shell built when it started, and showed at once. As an app it takes about a fifth of a second to open as the first after a boot, its load and its start together, and about a tenth after another app. The phone boots to its home screen in 7.3 to 7.6 s, three boots. With About as a screen of the shell it took 7.2 to 7.5 s, and a run moves by 0.2 s with the host's load.

And on Cosmic Inw4ders, the console and its cartridge. These come from a kernel built against Cosmos with the fix of its collector for types built at runtime ([CosmosOS/Cosmos#3437](https://github.com/CosmosOS/Cosmos/pull/3437)), which a cartridge needs and Cosmos has since 3.0.101: see [On Cosmos 3.0.109](#on-cosmos-30109).

| | |
|---|---|
| The app's module | 37 KB, from 167 lines of C# |
| The cartridge | 33 KB |
| Loading the cartridge | 117 to 190 ms, 49 to 88 ms when the app is opened again; 171 and 131 ms since cartridges run in the register interpreter, which compiles their functions as it loads them |
| Loading the app's module | 70 to 87 ms |
| Its `start` | 34 to 44 ms, 1 ms when the app is opened again |
| A frame of the cartridge | about 22,000 instructions, 92,000 at most, counted on Linux with the kernel's own files |
| The app's own code in a call | about 600 instructions |
| The game's rate | 60 frames a second, run in 39 to 47 calls a second: over four minutes of play |
| Their memory | 320 KiB for the app, 64 KiB for the cartridge |

### On Cosmos 3.0.109

`global.json` pins Cosmos 3.0.109, and the watch needs 3.0.106 or later: [WiFi](wifi.md#what-it-needs-of-cosmos) says why. On a phone the oldest one is 3.0.101, the first release whose collector sees an object whose type was built at runtime. The releases before it do not, and free what only that object still holds: [CosmosOS/Cosmos#3437](https://github.com/CosmosOS/Cosmos/pull/3437) is the fix. The engine has such objects, so the defect reached whatever loaded a module. The kernel was built against 3.0.97 until then, and on that release:

- A cartridge halted the kernel at the first collection after it was loaded: opening the game did, each time.
- One sequence opens an app and then seven packages made to fail, one after the other. An earlier tree, whose fourth app is no longer in the phone, halted in each of four boots of it, at the load of a module, inside the engine.

A kernel built against a release older than 3.0.101 has the defect again. A halt can then come from any app, not from the game alone, and which sequence meets it changes from one build of the kernel to the next.

On 3.0.109, in the PinePhone virtual machine, no boot halted:

- With every app in its image, About, the game and the Task Manager ran in one boot: the game was played, the Task Manager listed the two others, switched to the game and ended both, and both were opened again, through 29 collections.
- Files ran its scenario once, seven boots, through 5 to 33 collections each.
- The Store ran its scenario once, two boots: a blank disk set up and Files installed from the online repository, then the phone started again with it, through 46 collections and 10.
- The sequence of an app and seven packages made to fail ran once, through 33 collections.

On 3.0.101 no boot halted either, and more were made. The kernel before the Store, with every app in its image:

- About, the game and the Task Manager ran in each of three boots: the game was played, the Task Manager listed the two others, switched to the game and ended both, and both were opened again, through 25 collections each.
- About and the Task Manager ran in each of three boots that opened both, switched to About from the Task Manager, ended it and opened it again, through 23 collections each.
- Files ran in each of fourteen boots, its scenario played twice: a blank disk set up and a folder made under a name typed on the screen, Files left for the Task Manager and opened again, folders of 42 and of 1100 files scrolled and sorted, entries renamed and deleted, and two disks it could do nothing with, through 5 to 33 collections a boot.
- The sequence of an app and seven packages made to fail ran in each of three boots, through 31 collections each.

It booted to its home screen in 7.4 to 7.7 s, three boots, where it took 7.3 to 7.6 s on 3.0.97: a run moves by 0.2 s with the host's load.

The kernel with the Store:

- The Store ran its scenario, two boots: a blank disk set up, three apps of the online repository installed from their pages, the Task Manager and Files opened, an app removed, then the phone started again and Files opened from the storage, through 40 or 41 collections and 9 to 11. The scenario installs the game and does not open it, and it ran three times more on 3.0.97, through 40 collections and 8 or 9.
- The sequence of an app and seven packages made to fail ran once, through 30 collections.

The kernel steers clear of a second defect, which 3.0.101 still has and 3.0.109 no longer shows. On ARM64, a method that catches an exception returned to a wrong address when it also makes a call with an argument passed on the stack: a ninth argument, `this` counted. The call need not be the one that throws, nor be inside the `try`. The kernel then halts on `CPU EXCEPTION: Synchronous`. The screen that loads an app catches what goes wrong in the load, and it met the defect when the storage gave `WasmApp`'s constructor a ninth argument: the first package that failed to load halted the phone. The same kernel with nothing changed but a call of nine arguments in that method, opened on a package that fails to load:

| Cosmos | With the call | Without it |
|---|---|---|
| 3.0.101 | halted, three boots of three | ran, three of three |
| 3.0.109 | ran, three of three | ran, one of one |

So what the interfaces work on comes in one object, `SystemServices`, and no method of the kernel that catches an exception passes an argument on the stack. The rule stays: which change of Cosmos ended the defect was not looked for, and the releases between the two were not tried.

## Not there yet

- Packages are not signed, and a package has no picture: every app's row in the Store has the same one, and its tile a letter.
- The network is the virtual machine's: the kernel has no driver for the phone's Wi-Fi or its modem.
- An app that is not on the screen does no work.
- The system has no interface that gives an app the network: the system downloads packages, tells how the network is set and takes an address set by hand, and nothing else. `storage` stops at folders and texts: [What it leaves out](#what-it-leaves-out) has what is missing.
- The storage is one volume. A second partition has no path, and neither has a memory card.
- The keyboard on the screen types in a dialog's field and in a `TextArea` only.
- A list's thumb shows where the list is and is not dragged: the end of a long folder is many flicks away.
- Only the module's own memory is limited. What the kernel holds for an app (its components, its module once decoded) is not counted.
