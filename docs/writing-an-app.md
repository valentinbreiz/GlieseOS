# Writing an app in C#

The sources of an app for GlieseOS are four files in a folder: a project, a manifest, a layout and code in C#. This page says what building one needs, writes one from an empty folder, builds it, puts it on the phone's home screen and opens it in the virtual machine, and says how an app gets to the Store. Then it goes through what the code has to work with: how it is called, the screen, the system's interfaces, what there is of .NET, what stops an app, and what is not there yet.

[How an app runs](app-architecture.md) is the same subject seen from the kernel: what happens to the package between the build and a tap.

<p align="center">
  <img src="images/laps-app.png" alt="The Laps app running in GlieseOS" width="320"><br>
  <sub>Laps, the app this page writes, in the PinePhone virtual machine.</sub>
</p>

## What you need

GlieseOS must build on your machine first: [Building and running](development.md#requirements) lists what that takes, and `make run` should open the phone.

An app's code is compiled by [NetWasm](https://github.com/zion-sati/netwasm), which asks for more:

- A .NET 10 SDK that is 10.0.303 or later. `dotnet --version`, run in the repository, says which one a build uses. With an older one `make apps` stops on `error NWSDK086: NetWasm needs .NET SDK 10.0.303 or newer`. The kernel builds with it too, so one SDK does for both.
- NetWasm itself, which the first `make apps` fetches from nuget.org: 1.2 GB of packages.

NetWasm's compiler is not open source. The NetWasm Community License makes it free of charge for a person, for an open source project that is not commercial and for a small organization, and asks the others for a commercial agreement. Read it (`LICENSE.txt` in the `NetWasm.Sdk` package) before you build an app with it. What the compiler puts in a module is under the MIT and Apache-2.0 licenses.

## The four files

An app's sources are a folder under `apps/`, named as the app. This page makes `apps/Laps/`: an app that shows the phone's up time and keeps the time of each tap on a button.

### The project

The project has the folder's name and imports the SDK. This is `apps/Laps/Laps.csproj`:

```xml
<Project Sdk="NetWasm.Sdk">

  <Import Project="../sdk/App.props" />

</Project>
```

`App.props` sets the rest: the target, the classes an app calls and the system's interfaces. A project needs nothing else.

### The manifest

The manifest names the app, its two other files and the interfaces of the system it uses. This is `apps/Laps/package.xml`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<Package name="Laps" displayName="Laps" version="1.0.0" author="You"
         description="Keeps the time of each tap on Lap."
         main="main.wasm" layout="Laps.xml">
  <Uses interface="system" />
</Package>
```

| Attribute | What it is |
|---|---|
| `name` | the app's name, which its lines in the log start with, and the name of its package in a repository: letters and digits, 64 at most |
| `displayName` | the name under its tile on the home screen. The `name` when it is left out |
| `layout` | the layout's file |
| `main` | the file of the code. `make apps` always writes `main.wasm`, which is also the default |
| `version`, `author`, `description` | what the Store shows of the package. The Store offers an update when the repository's `version` is not the one installed |

Each `Uses` element asks for one interface of the system. Laps reads the up time, which is in `system`. [The system's interfaces](#the-systems-interfaces) lists them.

### The layout

The layout is the app's screen. The system builds it with the phone's components and draws it: the code never draws. This is `apps/Laps/Laps.xml`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<Screen title="Laps">
  <Card>
    <Row id="uptime" label="Up time" />
    <Row id="count" label="Laps" text="0" />
  </Card>
  <ListBox id="laps" rows="5" onChange="select" />
  <Stack orientation="horizontal" spacing="24">
    <Button text="Lap" onClick="lap" />
    <Button text="Clear" onClick="clear" />
  </Stack>
  <Label id="status" color="dim" />
</Screen>
```

An element the code changes has an `id`. An event (`onClick`, `onChange`) has a name of your choice, which the code answers.

### The code

The code starts in the `Start` method of a class named `Program`, in the namespace that has the project's name: that is the method the SDK calls. This is `apps/Laps/Program.cs`:

```csharp
using System.Collections.Generic;
using GlieseOS.Sdk;

namespace Laps;

internal static class Program
{
    private const string Hint = "Tap Lap to keep the time.";

    // The up time at each tap on Lap, in milliseconds.
    private static readonly List<uint> s_laps = [];

    private static Element s_uptime;
    private static Element s_count;
    private static Element s_list;
    private static Element s_status;

    // The system calls it once, when the app is loaded.
    public static void Start()
    {
        s_uptime = App.Find("uptime");
        s_count = App.Find("count");
        s_list = App.Find("laps");
        s_status = App.Find("status");

        App.On("lap", OnLap);
        App.On("clear", OnClear);
        App.On("select", OnSelect);
        App.Every(1000, ShowUptime);

        ShowUptime();
        s_status.SetText(Hint);
    }

    private static void OnLap()
    {
        s_laps.Add(Phone.Uptime);
        ShowLaps();
        s_status.SetText($"Lap {s_laps.Count} kept.");
        App.Log($"lap {s_laps.Count} at {Clock(s_laps[^1])}");
    }

    private static void OnClear()
    {
        s_laps.Clear();
        ShowLaps();
        s_status.SetText(Hint);
    }

    private static void OnSelect()
    {
        int row = s_list.SelectedIndex;
        if (row < 0 || row >= s_laps.Count)
        {
            return;
        }

        // The list shows the last lap first.
        int lap = s_laps.Count - 1 - row;
        s_status.SetText(lap == 0
            ? $"Lap 1, {Clock(s_laps[0])} after the phone started."
            : $"Lap {lap + 1}, {Clock(s_laps[lap] - s_laps[lap - 1])} after lap {lap}.");
    }

    private static void ShowUptime()
    {
        s_uptime.SetText(Clock(Phone.Uptime));
    }

    private static void ShowLaps()
    {
        List<string> rows = [];
        for (int i = s_laps.Count - 1; i >= 0; i--)
        {
            // A tab separates the left of a row from its right.
            rows.Add($"Lap {i + 1}\t{Clock(s_laps[i])}");
        }

        s_list.SetItems(rows);
        s_count.SetText($"{s_laps.Count}");
    }

    // Minutes, seconds and tenths: "1:05.3".
    private static string Clock(uint milliseconds)
    {
        uint seconds = milliseconds / 1000;
        return $"{seconds / 60}:{seconds % 60:D2}.{milliseconds % 1000 / 100}";
    }
}
```

## Build it and open it

An app gets on a phone in one of two ways. The phone comes with the packages of the kernel's image, and the Store installs every other from an online repository. To try an app, put it in the image: add its package's folder to the image's list, in `src/Packages/BuiltInPackages.cs`:

```csharp
private static readonly string[] s_folders = ["Apps/About", "Apps/Store", "Apps/Settings", "Apps/Laps"];
```

`make apps` compiles every app under `apps/`, has the kernel's engine validate each module, and writes each package: under `Resources/Apps/<Name>/`, which the kernel embeds, for an app that line names, and under `packages/<Name>/` for the others. For each app it prints a line of the validator, which starts with the module's full path, then a line for the package. These are the lines of the packages and the last two, for the notices of what the modules carry:

```
Resources/Apps/About: main.wasm 43750 bytes, About.xml main.wasm package.xml
packages/CosmicInw4ders: main.wasm 37131 bytes, cosmic-inw4ders.wasm CosmicInw4ders.xml main.wasm package.xml
packages/Files: main.wasm 111925 bytes, Files.xml main.wasm package.xml
Resources/Apps/Laps: main.wasm 65969 bytes, Laps.xml main.wasm package.xml
packages/PanelPon4: main.wasm 37172 bytes, main.wasm package.xml panelpon4.wasm PanelPon4.xml
Resources/Apps/Settings: main.wasm 105861 bytes, main.wasm package.xml Settings.xml
Resources/Apps/Store: main.wasm 67085 bytes, main.wasm package.xml Store.xml
packages/TaskManager: main.wasm 73902 bytes, main.wasm package.xml TaskManager.xml
packages/TextEditor: main.wasm 59164 bytes, main.wasm package.xml TextEditor.xml
packages/NOTICES.txt: the notices of NetWasm's runtime 0.16.1, 857 lines
Resources/Apps/NOTICES.txt: the notices of NetWasm's runtime 0.16.1, 857 lines
```

`make run` builds the kernel and boots it. The Laps tile comes after Settings'. Tap it, then tap Lap a few times and tap a row of the list. The terminal has the kernel's log. Among its lines, the shell says what it loaded, and each `App.Log` of the app is a line after its name:

```
[GlieseOS] screen Laps
[GlieseOS] app Laps: 65969 bytes, loaded by WACS in 195 ms
[GlieseOS] app Laps: started in 39 ms
[Laps] lap 1 at 0:07.5
[Laps] lap 2 at 0:09.1
[Laps] lap 3 at 0:10.5
```

The kernel's own build compiles no app: the built package is a part of the repository. Commit `Resources/Apps/Laps/` with the sources, each time `make apps` changed it.

`scripts/vm-drive.py` plays the same taps without a window, which is how a change is checked again and again. The finger starts at the center of the panel and `move` is relative. The picture at the top of this page and the lines above come from this command, which opens Laps, taps Lap three times, selects the first row and saves the screen as `out/laps.png`, beside the log, `out/uart.log`:

```bash
python3 -I scripts/vm-drive.py --out out sleep=1 move=0,-76 sleep=0.4 tap sleep=4 \
    move=-174,176 sleep=0.4 tap sleep=1.5 tap sleep=1.2 tap sleep=1 \
    move=174,-428 sleep=0.4 tap sleep=0.8 shot=laps
```

### An app for the Store

An app the phone does not come with is left out of `BuiltInPackages.cs`. `make apps` then writes its package under `packages/Laps/`, and `scripts/publish-apps.sh` publishes what is under `packages/`:

```bash
scripts/publish-apps.sh <destination> <base-url>
```

The destination is a folder, or an rsync target, that a web server serves at the base address. The script zips each package to `packages/<Name>.pkg` there and writes `repository.json`, the list, from the manifests. The Store reads the list of the one repository whose address is in the kernel (`DefaultUrl`, in `src/Packages/PackageRepository.cs`), shows each app with what its manifest says, and installs one on the phone's storage. Before it does, it tells the phone's owner what the app can reach: the interfaces the manifest asks for, in a few words each. [Packages and the Store](app-architecture.md#packages-and-the-store) has what the kernel checks of a package on its way in.

## How the code runs

An app never runs on its own. The system calls it, and each call returns:

- `Start` runs once, when the app's tile is opened for the first time. It finds the elements it will change, says which events and timers it answers, and fills the screen.
- After that the system runs what `Start` gave it: the action of `App.On` each time the layout raises that event, the action of `App.Every` on its period.
- Between two calls the app keeps what its static fields hold, as `s_laps` here.

What follows from it:

- Return soon. The phone has one loop and waits for the call, so nothing else moves on the screen until it returns. A call that runs past 20 million instructions stops the app. That is a little over two seconds in the virtual machine.
- A timer runs only while the app is on the screen, since the system calls no other app. One that came due several times while another screen was shown runs once when the app is back.
- A timer runs for the first time one period after `App.Every`. Call the action yourself in `Start`, as `ShowUptime()` here, for a screen that is filled at once.
- Home leaves the app where it is: opened again, it has kept its fields and its screen. Back from its main page ends it, as the Task Manager's End task does, and an app that ended, or one that stopped, starts again from `Start`. An app can have Back for itself: see [Back](#back).
- An event of the layout the code gave no action for does nothing, and leaves a line in the log: `[Laps] the event 'clear' has no action`.

## The screen

A layout is in the format of Aura's layout files, with a `Screen` where Aura has a `Window`, and its elements are stacked from top to bottom:

| Element | Attributes | Event | What the code does with it |
|---|---|---|---|
| `Screen`, the root | `title` | `onBack`, `onOpen` (the system gave the app a file to open: see [Opening a file](#opening-a-file)), `onShow` (the screen is shown again, after Home or another app: not when the app starts) | `App.Leave()`, `App.OpenedFile` |
| `Page`, of elements of the screen | `id`, `title` (what the top of the screen says while the page is shown) | | `Show`, `ScrollToTop`, and `SetText`, which sets its title |
| `Label` | `id`, `text`, `color` (`text` or `dim`), `size` (`large`), `wrap` (`true`: a long text goes on several lines), `fill` (`true`: it takes the height the screen has left) | | `SetText` |
| `Button` | `id`, `text`, `quiet` (`true`: in the color of a card and not in the accent) | `onClick` | `SetText`, `Show`, `Hide` |
| `Card`, of `Row` elements, or of none for the code to fill | `id` | | `SetCardRows`, `SelectedIndex` |
| `Row` | `id`, `label` (on the left), `text` (the value, on the right); or a `Switch` in it, in the place of its text | `onClick`: the row lights up under the finger and shows an arrow | `SetText`, which sets the value |
| `Switch`, in a `Row` | `id`, `checked` (`true`: on at the start) | `onChange` | `Checked` |
| `Swatches`, a grid of colors, five a row | `id`, `rows` (how many rows of colors it has room for, 2 when left out) | `onChange` | `SetColors`, `SelectedIndex` |
| `ListBox` | `id`, `rows` (how many it has room for, 4 when left out) or `fill` (`true`: it takes the height the screen has left) | `onChange`, `onTap`, `onHold`, `onMark`, `onEnd` | `SetItems`, `SetRows`, `AddRows`, `SelectedIndex`, `ShowRow`, `Marking`, `SetMark`, `SetAllMarks`, `GetMarks`, `SetText` |
| `CommandBar`, of one to five `Command` elements | `id`, `hidden` (`true`: not shown until the code shows it) | | `Show`, `Hide` |
| `Command` | `id`, `icon`, `text` | `onClick` | `SetText`, `Enabled` |
| `Dialog` | `id`, `title`, `text`, `accept`, `cancel` | `onAccept`, or the `onClick` of each `Button` in it | `Show`, `Hide`, `SetText` |
| `TextField`, in a `Dialog` | `id` | | `GetText`, `SetText`, `SetHint`, `SetKeys` |
| `TextArea`, a text of many lines, which takes the height the screen has left | `id` | `onChange`: keys changed the text | `GetText`, `SetText`, and `Storage.LoadText`, `Storage.SaveText` |
| `Stack`, of labels and buttons | `orientation` (`vertical` or `horizontal`), `spacing` | | |
| `GamePad` | `id`, `a` and `b` (what its two action buttons say, `A` and `B` when left out) | | `Buttons` |
| `Wasm4` | `id`, `cartridge` (a `.wasm` file of the app's folder), `scale` | | `RunFrames` |

A button takes the screen's width, or its share of a horizontal `Stack`. The screen's `title` is also the app's name in the Task Manager.

The phone's keyboard, on its screen, types in the `TextField` of a `Dialog`, see [A dialog](#a-dialog), and in a `TextArea`. A tap on the text of a `TextArea` puts the caret where the finger lands and brings up the keyboard at the bottom of the screen, under the app's `CommandBar`, which goes up with the rest of the screen, and Back hides it. A finger scrolls the text, and a keyboard plugged into the phone moves the caret with its arrows, Home, End, Page Up and Page Down.

`App.Find("id")` gives an `Element`. Keep it in a field: the layout does not change while the app runs.

- `SetText(text)` sets what a `Label`, a `Button` or a `Command` says, the value of a `Row`, the text a `TextField` or a `TextArea` holds, what a `Dialog` says under its title, what a `ListBox` says while it has no row, or the title of a `Page`. A text is 4096 bytes of UTF-8 at most, and 64 KiB for a `TextArea`.
- `GetText()` gives the same text back as it is now: in a `TextField` or a `TextArea`, what was typed. A long text costs the code its length: see [Texts](#texts).
- `SetItems(rows)` replaces the rows of a `ListBox` and clears its selection. In a row, a tab separates the left from the right. [A list](#a-list) has the rows with a picture, the marks and the rest.
- `SelectedIndex` is the selected row of a `ListBox`, or the color chosen in a `Swatches`, from 0, or -1 for none. Setting it raises no event, and an index the element has no row or color for selects none.
- `Checked` is whether a `Switch` is on. Setting it raises no event.
- `SetCardRows(rows, tapped, turned)` gives a `Card` its rows, 64 at most, in place of the ones it has: each a `CardRow`, a title, a value and a `RowSwitch` (`None`, `Off` or `On`). A tap on a row raises the event `tapped`, one on its switch the event `turned`, and `SelectedIndex` is then the row. A phone's page does not scroll: a card of more than 12 rows runs off it.
- `ScrollToTop()` shows a `Page` from its top on a watch, where a page scrolls.
- `SetColors(colors)` gives a `Swatches` its colors, each `0xRRGGBB`, and chooses none. It has room for five a row: more than its rows hold stops the app.
- `Buttons` is the buttons of a `GamePad` that are held now, by a finger or by a key. [A game from another console](#a-game-from-another-console) has the rest.

An event carries no value: the code reads the element. `onChange` is raised when a tap selects another row of a `ListBox`, turns a `Switch` or chooses another color of a `Swatches`. A `ListBox` has room for `rows` rows and a finger scrolls the others into it. Laps puts the last lap first, where it shows without a finger.

The loader refuses what it does not know, so that a mistyped name is not ignored: an element or an attribute it does not have, two elements with the same `id`, a `Stack` that holds something other than labels and buttons, a `Command` that is not in a `CommandBar`. The app is then not loaded, and its screen says why. This is Laps with `onclick` written for `onClick`:

```
Not loaded: Laps.xml: <Button> has no attribute 'onclick'.
```

### A list

A `ListBox` has room for `rows` rows of one line, or takes the height the screen has left with `fill="true"`. A finger scrolls it: the rows follow the finger and go on a little after it lifts, and a thumb on the right says where the list is.

`SetItems` gives rows of one line. `SetRows` gives each row what a `ListRow` has: one of the system's pictures (a `RowIcon`: `Folder`, `File`, `Document`, `Music`, `Picture`, `Text`, `Video`, `App`, a WiFi network's strength, or `None`), a title, a note under it and a detail on the right. An empty text leaves its place empty.

```csharp
s_list.SetRows(
[
    new ListRow(RowIcon.Folder, "Documents", "Folder", string.Empty),
    new ListRow(RowIcon.Music, "Night drive.mp3", "Music", "4.2 MB"),
]);
```

Beside `onChange`, a list has four events:

| Event | When | What the code reads |
|---|---|---|
| `onTap` | a row was tapped, the selected one or another | `SelectedIndex` |
| `onHold` | a finger stayed half a second on a row | `SelectedIndex` |
| `onMark` | a tap turned a row's mark, while the list is marking | `GetMarks()` |
| `onEnd` | the list is within its own height of its last row | |

A list that is marking has a box on each row, and a tap marks a row where it would select it. `Marking = true` starts it and `Marking = false` ends it, and both clear the marks. `SetMark(row, marked)` and `SetAllMarks(marked)` mark from the code, and `GetMarks()` gives the rows that are marked, in order. The list does not say whether it is marking: the code keeps that, as `s_selecting` here.

```csharp
App.On("hold", () =>
{
    s_selecting = true;
    s_list.Marking = true;
    s_list.SetMark(s_list.SelectedIndex, true);
});
App.On("delete", () =>
{
    foreach (int row in s_list.GetMarks())
    {
        App.Log($"row {row} is marked");
    }

    s_selecting = false;
    s_list.Marking = false;
});
```

A list takes 1024 rows in one call, and a row costs the code time: a call that fills a list of a thousand may not return within what a call may run. So a long list is filled a part at a time. `onEnd` says the finger is near the last row, and `AddRows` adds rows after the ones the list has, and leaves the selection, the marks and the place the list is scrolled to. This adds the 48 entries of a folder that follow the ones read, with [`Storage`](#the-systems-interfaces):

```csharp
App.On("more", () =>
{
    FolderListing next = Storage.ReadFolder("/Music", FolderOrder.Name, s_read, 48);
    List<ListRow> rows = [];
    foreach (FolderEntry entry in next.Entries)
    {
        rows.Add(new ListRow(entry.Folder ? RowIcon.Folder : RowIcon.Music, entry.Name, string.Empty, string.Empty));
    }

    s_list.AddRows(rows);
    s_read += rows.Count;
});
```

`ShowRow(row)` scrolls no further than it takes to show a row whole, and `SetText` sets what the list says in its middle while it has no row.

### A bar of commands

A `CommandBar` is a row of one to five `Command` elements, each a picture over a word. Put it last, under a list that fills the screen, and it is at the bottom, where a thumb reaches. The pictures are the system's: `new-folder`, `select`, `select-all`, `sort`, `rename`, `delete`, `cancel`, `set-up` and `refresh`.

```xml
<CommandBar id="bar">
  <Command icon="new-folder" text="New" onClick="new" />
  <Command id="delete" icon="delete" text="Delete" onClick="delete" />
</CommandBar>
```

`Enabled = false` dims a command, which then does not answer a tap. A screen can have several bars and show one at a time: a bar with `hidden="true"` is not shown until the code calls `Show()`, and `Hide()` gives its place to the other elements.

### Pages

A screen can have several pages and show one at a time: a list, and what a row of it opens. A `Page` holds elements as a `Screen` does. The first page of the file is the one shown when the app starts, and `Show()` on another puts it in its place. A page with a `title` has it at the top of the screen while it is shown, in place of the screen's, and `SetText` changes it. An element that is in no page shows with every page.

```xml
<Screen title="Notes" onBack="back">
  <Page id="notes">
    <ListBox id="list" fill="true" onTap="open" />
  </Page>
  <Page id="note" title="Note">
    <Label id="text" wrap="true" fill="true" />
    <CommandBar>
      <Command icon="delete" text="Delete" onClick="delete" />
    </CommandBar>
  </Page>
</Screen>
```

```csharp
App.On("open", () =>
{
    s_note.SetText(s_titles[s_list.SelectedIndex]);
    s_text.SetText(s_texts[s_list.SelectedIndex]);
    s_note.Show();
});
```

A `Label` with `wrap="true"` puts a text longer than the screen is wide on several lines, twelve at most. One with `fill="true"` takes the height the screen has left, as a list does: the bar after it is at the bottom. A page is not hidden: another is shown, and [Back](#back) is the place to show the first one again.

### A dialog

A `Dialog` is not on the screen until the code opens it, with `Show()`. It then covers the screen: a card with its `title`, its `text` and two buttons. The first says `cancel`, or `Cancel` when the attribute is left out, and closes the dialog. The second says `accept`, closes the dialog and raises `onAccept`. A dialog with no `accept` has one button and only tells. `SetText` changes what a dialog says, and Back closes it as its first button does.

A question with more than one way to go on has a `Button` for each in the `Dialog`, with its `text` and its `onClick`, in place of `accept`. A tap on one closes the dialog and raises its event.

Or a `Dialog` can hold one `TextField`. The phone's keyboard then shows under the dialog and types in the field, and Enter does what the second button does. A watch has no keyboard for a text: `SetKeys` says what the field takes (`FieldKeys.Address`, `Password`, `Time`, `Date` or `Duration`), and the watch shows keys for an address and a small keyboard for a password, and has the numbers of the others picked with its crown or a finger. A picker starts on the field's text, or on its hint while it is empty, and gives a text that is always right: `18:42`, `26/12/2026`, `5:00` or `1:30:00`, and an empty one for a length of nothing. A field without it cannot be typed in there. `SetHint` is what the field shows, dimmer, while it is empty.

```xml
<Dialog id="name-dialog" title="New note" accept="Create" onAccept="create">
  <TextField id="name" />
</Dialog>
```

```csharp
App.On("new", () =>
{
    s_name.SetText(string.Empty);
    s_dialog.Show();
});
App.On("create", () => App.Log($"create {s_name.GetText()}"));
```

The dialog is closed by the time `create` runs. To ask again, for a name that will not do, set what the dialog says and show it again: the field has kept what was typed.

### Back

Back leaves an app's screen and ends the app. A `Screen` with `onBack="back"` gets that event in place of it, and its code says what Back does: `App.Leave()` leaves the screen and ends the app, once the action has returned, so an app of several pages calls it from its first one. A dialog that is open takes Back first. Home always leaves, and the app waits where it was.

```csharp
App.On("back", () =>
{
    if (s_selecting)
    {
        s_selecting = false;
        s_list.Marking = false;
    }
    else
    {
        App.Leave();
    }
});
```

## A game from another console

An app can be a game console: the game is a cartridge for [WASM-4](https://wasm4.org), a WebAssembly module as its author built it, and the app's code is the console around it. `apps/CosmicInw4ders/` is one, in about 170 lines, and `apps/PanelPon4/` another. What it takes:

- The cartridge, a `.wasm` file in the app's folder. `make apps` validates it and puts it in the package.
- A `Wasm4` in the layout, which names the cartridge: it is the console's screen, 160 by 160 pixels of the console, as large as the phone's screen has room for unless `scale` says otherwise. The system loads the cartridge when it builds the layout.
- A `GamePad` in the layout: four directions and two action buttons, which a finger holds. On a keyboard they are the arrows, X or the space bar, and Z or C.
- `<Uses interface="wasm4" />` in the manifest.

The system runs the cartridge, and only when the code says so. `RunFrames(frames, buttons)` runs that many frames of it with those buttons held on the console's gamepad, then shows its screen:

- A cartridge is written for 60 frames a second. A timer runs once a pass of the phone's loop at most, which is less often: count the frames that are due with `Phone.Uptime`, as `Program.cs` of the game does, and run them in one call.
- One call runs six frames at most. More stops the app.
- The buttons are `Wasm4Buttons`: `X`, `Z`, `Left`, `Right`, `Up`, `Down`. The gamepad gives `PadButtons`, with `A` and `B` for its two action buttons: the code says which is which.
- A cartridge that stops stops the app. One that never returns from a frame holds the phone: a cartridge has no budget, so test it on your machine first. What it traces goes to the log, after the app's name.

## The system's interfaces

Everything an app does outside its own code goes through the classes of `GlieseOS.Sdk`. `App` and `Element` are every app's. Each of the others stands for an interface of the system, which the manifest has to ask for:

| Class | `Uses interface` | What it gives |
|---|---|---|
| `App` | none, every app has it | `Find(id)`, `On(event, action)`, `Every(milliseconds, action)`, `Log(text)`, `Leave()`, `Kept` |
| `Element` | none for what the system draws; `wasm4` for `RunFrames` | [The screen](#the-screen) lists what each element has |
| `Phone` | `system` | `Uptime`, milliseconds since the phone started, `Time`, the date and the time, `TimeOffset` and `Clock24`, how its clock counts, what the system found of the machine when it started: `Panel`, `Cores`, `Ram`, `Disk`, `Pointer`, `Kernel`, whether it is a watch or a phone, `Form`, and what changes: `Battery`, `Link` and `Network`, how the network is set now |
| `Settings` | `settings` | the phone's settings: `Accents`, `Current`, `Address`, `Kept`, and `SetAccent(index)`, `SetAccentTiles(on)`, `SetWallpaper(shown)`, `SetTimeOffset(minutes)`, `SetClock24(on)`, `SetAutomaticAddress()` and `SetManualAddress(address, subnetMask, gateway, dnsServer)` |
| `Bluetooth` | `bluetooth` | the phone paired with the device: `Status`, `Turn(on)` and `Forget()` |
| `Notifications` | `notifications` | the notifications of the phone paired with the device: `Revision`, `All()`, `Dismiss(id)` and `DismissAll()` |
| `Alarms` | `alarms` | what rings with the app closed: `All()`, `Add(minutes)`, `SetTime(id, minutes)`, `SetDays(id, days)`, `SetEnabled(id, on)` and `Remove(id)` for the alarms, `Timer`, `StartTimer(milliseconds)`, `PauseTimer()`, `ResumeTimer()`, `ExtendTimer(milliseconds)` and `CancelTimer()` for the timer |
| `Wifi` | `wifi` | the WiFi networks around: `Networks()`, `Status`, `Look()`, `Join(id, password)`, `Leave()` and `Forget(id)`. A call returns at once, and `Status` says what came of it |
| `Memory` | `memory` | the kernel's page allocator and its collector in figures: `TotalPages`, `FreePages`, `PageSize`, `Collections` |
| `Processes` | `processes` | what the phone runs: `All()`, `MemoryOf(id)`, `Clock`, `ThreadCount`, and `End(id)` and `SwitchTo(id)`, which end an app and show one |
| `Storage` | `storage` | the folders and the files of the phone's storage: `State`, `ReadFolder(path, order, first, count)`, `CreateFolder(path)`, `Rename(path, name)`, `Delete(path)`, `ReadText(path)`, `WriteText(path, text, replace)`, `LoadText(path, area)`, `SaveText(path, area, replace)`, `Open(path)`, and `SetUp()`, which makes a volume on a blank disk |
| `Packages` | `packages` | the apps the online repository offers and the ones the phone has: `Repository`, `Refresh()`, `All()`, and `Install(name, button)`, `Remove(name)` and `Open(name)` |

`Processes.All()` gives an array of `Process` (`Id`, `Name`, `App`, `Running`, `CpuTime`), `MemoryOf` is the memory one holds, in kilobytes, 0 for an app that just started, and `End` and `SwitchTo` answer a `RequestResult` (`Done`, `NotFound`, `PartOfSystem`). The Task Manager, in `apps/TaskManager/`, uses all of it.

`Phone.Panel` is a `PanelInfo`: the `Width` and the `Height` of the phone's panel in pixels, and `Display`, the name of the display that drives it. `Phone.Disk` is a `DiskInfo`: the `Name` of the first disk and its size in `Megabytes`. `Phone.Ram` is in megabytes too. A name is the one a driver gave, and it is empty for a part the system did not find, as `Phone.Pointer` is on a phone with nothing that stands for the finger.

`Phone.Form` is `DeviceForm.Watch` or `DeviceForm.Phone`. The system draws a layout for the panel it is on, so an app rarely needs it: Clock does, for how many alarms fit on a page.

`Phone.Battery` is a `BatteryInfo`: `Present`, false where the system knows of no battery, `Percent`, `Charge` (`OffCharger`, `Charging`, `Full` or `NotCharging`), `Millivolts` and `Milliamperes`, which are under 0 while it charges. `Phone.Link` is a `LinkInfo`, how far the device is on its network: `State` (`NoCard`, `Off`, `Asking`, `NoAddress` or `On`), the network's `Name`, and the `Problem` when it is on none and the system knows why. Both change while an app runs, so read them on a timer.

`Phone.Network` is a `NetworkInfo`, six texts: the network `Device` and its `MacAddress`, and the `Address`, the `SubnetMask`, the `Gateway` and the `DnsServer` the phone has. A text is empty for what the phone does not have: all six with no network device, the last four while the phone has no address. It is read when the app asks, not when the phone started. The system asks a DHCP server for the address by itself, and a read waits for nothing. A later read waits for nothing. About, in `apps/About/`, reads all of `Phone` but the up time.

`Phone.Time` is a `LocalTime`: the `Year`, the `Month` (1 to 12), the `Day`, the `Hour` (0 to 23), the `Minute`, the `Second` and the `Weekday` (0, Sunday, to 6), in the phone's time zone, which Settings sets.

`Settings` reads the settings and changes them. `Wallpaper` is a `WallpaperKind` (`None`, `Picture` or `Animated`), which `SetWallpaper(kind)` changes. `Clock` is a `TimeSettings`, where the time comes from: `Automatic`, `FromNetwork`, `ByHand` and the `Server` that gave it. `SetAutomaticTime(on)`, `SetTime(minutes)` and `SetDate(year, month, day)` change it until the system restarts, and answer `NotSaved` for that. `Accents` gives the colors the phone has for its accent, each an `AccentColor` (`Name`, and `Color` as `0xRRGGBB`), and `Current` is a `PhoneSettings`: `Accent`, its place in `Accents`, `AccentTiles`, `Wallpaper`, `TimeOffset`, the difference with UTC in minutes, and `Clock24`. `Address` is an `AddressSettings`: `Automatic`, and the `Address`, the `SubnetMask`, the `Gateway` and the `DnsServer` set by hand, which stay while a DHCP server gives the address. A change is in force when it returns, and answers a `SettingResult`: `Saved`, `NotSaved` when the storage has no volume to keep it or refused it, or `Invalid` for a value the setting does not take, with nothing changed. A time zone is a whole number of quarters of an hour, from -720 to 840 minutes. Settings, in `apps/Settings/`, uses all of it. An app with this interface changes how the phone takes its network address: the Store's dialog says so of any package that asks for it.

`Bluetooth.Status` is a `BluetoothStatus`: `State` (`Absent`, `Failed`, `Off`, `Waiting`, `Joining` or `Connected`), the `Name` phones see, the `Problem` when it failed, and `Known`, whether the device has the key of a phone, which comes back with no code. The device does what `Turn` and `Forget` ask on its own time, so read the status on a timer. Bluetooth is on again when the device restarts. Settings, in `apps/Settings/`, uses all of it.

`Notifications.All()` gives an array of `NotificationInfo`, the last that came first: `Id`, `App`, the app of the phone it is from, `Title`, `Text`, which can be empty, and `Age`, how many seconds ago it came. There are 20 at most. `Revision` is another number each time they change: look at it on a timer, and read them again when it moved. `Dismiss` drops one on the phone too, and answers false when no notification has that id any more, since the phone can take one back at any time. The system shows each as it comes, with no app. The app Notifications, in `apps/Notifications/`, uses all of it.

`Alarms.All()` gives an array of `AlarmInfo`: `Id`, `Minutes`, the time in minutes of the day, `Days`, a set of `WeekDays`, with none for an alarm that rings once, `Enabled`, `RingsIn`, in how many minutes it rings, and `Snoozed`, how many milliseconds an alarm that was put off waits. `Add` answers the new alarm's id, 0 when there is no room for a 21st, and the other changes answer false for an id no alarm has. `Alarms.Timer` is a `TimerInfo`: `State` (`Idle`, `Running` or `Paused`), `Length` and `Left`, in milliseconds. The system shows what rings, over everything else. The alarms and the timer are the device's: an app sees the ones another app set. They last until the device restarts, and go when the last package that asks for the interface is removed. This has the timer ring in five minutes, whether the app is open then or not:

```csharp
Alarms.StartTimer(5 * 60 * 1000);
```

`App.Kept` is a text the system keeps for the app, 4096 bytes of UTF-8 at most. An app that ends loses all it had, and finds the text when it starts again. The device keeps it until it restarts: what has to last longer goes in a file, with `Storage`. Clock, in `apps/Clock/`, uses both.

`Packages.All()` gives an array of `PackageInfo`: `Name`, `DisplayName`, `Description`, `Author`, `Version` (the one the repository offers), `InstalledVersion`, `State` (`Available`, `Installed` or `BuiltIn`), `Size` in bytes and `Uses`, the interfaces the package asks for. `Refresh`, `Install`, `Remove` and `Open` answer a `PackageResult`: `Done`, `NoNetwork`, `Unreachable`, `Invalid`, `NotFound`, `PartOfSystem`, `NoStorage` or `Failed`. `Refresh` and `Install` download, and the phone waits until they return: say on the screen what is about to happen, return, and do it from a timer. While it reads the list the phone draws nothing. An install takes seconds, and `Install` takes a `Button` of the layout with the name: the system fills it from the left as the install goes, and the button takes no tap until it is over. The Store, in `apps/Store/`, uses all of it. An app with this interface installs and removes apps: the Store's dialog says so of any package that asks for it.

`Storage` is the phone's volume. A path names a place of it from its root, `/`, with one `/` before each name: `/Documents/Notes`. This writes the first hundred entries of a folder in the log, then how many of them there are:

```csharp
FolderListing listing = Storage.ReadFolder("/Documents", FolderOrder.Name, 0, 100);
if (listing.Result == FileResult.Done)
{
    foreach (FolderEntry entry in listing.Entries)
    {
        App.Log(entry.Folder ? $"{entry.Name}/" : $"{entry.Name}, {entry.Size} bytes");
    }

    App.Log($"{listing.Entries.Length} of {listing.Total}");
}
```

- Nothing of `Storage` throws. What goes wrong on a volume is an answer, which the code reads: a `FileResult` is `Done`, `NotFound`, `AlreadyExists`, `BadPath`, `NotReady`, `Failed`, `TooLarge`, `NotText` or `NoApp`.
- `ReadFolder` gives a part of a folder. The system lists the folder by name (`FolderOrder.Name`) or with its largest files first (`FolderOrder.Size`), the folders before the files in both, and gives the entries from the place `first`, from 0, `count` of them at most. `Total` is how many the folder holds in all. A `FolderEntry` has a `Name`, `Folder`, which is false for a file, and a file's `Size` in bytes.
- The system gives 1024 entries at most in one answer, and an app does well to ask for far fewer: an entry costs its code time. Files reads 48, then the 48 that follow when its list raises `onEnd`.
- `Rename(path, name)` gives a file or a folder another name in the folder it is in: `name` is one name, with no `/` in it. It answers `AlreadyExists` when something else in the folder has that name.
- `Delete` removes a file, or a folder with all it holds. Ask before calling it: Files says what will be deleted in a dialog.
- A name has 255 characters at most. The volume is FAT, which finds a name whatever its case (`/documents` is `/Documents`) and keeps none with one of `" * : < > ? |` in it, with a space at either end or with a dot at the end: `CreateFolder` and `Rename` answer `BadPath` for those.
- `Storage.State` says what there is to work with: `Ready`, `NoDisk`, `Blank` for a disk that holds nothing, or `Unreadable` for one that holds something the phone does not read. The other members answer `NotReady` until the state is `Ready`. `SetUp()` is the one that wants a blank disk: it makes the phone's volume on it, and touches no other disk.

Files, in `apps/Files/`, uses all of it but the texts.

### Texts

A text file is read and written as a text, 64 KiB at most, in UTF-8. `ReadText(path)` gives a `TextFile`, a `Result` and the `Text`: `TooLarge` for a larger file, `NotText` for one whose bytes are not UTF-8. `WriteText(path, text, replace)` writes a text, in place of the file of that path when `replace` is true, and answers `AlreadyExists` otherwise.

A text that goes through the app's code costs it: about 115 instructions a character each way, so 7.5 million for 64 KiB, of the 20 million a call may run. A text meant for the screen goes straight into a `TextArea`, and the code never holds it:

```csharp
Element text = App.Find("text");
FileResult opened = Storage.LoadText("/Documents/notes.txt", text);
// ... the keyboard changes the text, and onChange says so ...
FileResult saved = Storage.SaveText("/Documents/notes.txt", text, true);
```

`LoadText` and `SaveText` cost the code some ten thousand instructions whatever the text's length. The `TextArea` keeps the ends of the file's lines: a file written on Windows shows line feeds alone, and is written back with a carriage return before each. The Text Editor, in `apps/TextEditor/`, works that way.

### Opening a file

A manifest names the endings of the files its app opens, letters and digits after the last dot of a name:

```xml
<Opens ending="txt" />
<Opens ending="md" />
```

`Storage.Open(path)` asks the system to open a file in the app that opens its kind: the first package whose manifest names the file's ending, the ones the phone comes with first. The system shows that app once the action that asked returns, and raises the event its `Screen` names in `onOpen`. Its code reads the file's path in `App.OpenedFile`:

```xml
<Screen title="Text Editor" onBack="back" onOpen="open">
```

```csharp
App.On("open", () => Storage.LoadText(App.OpenedFile, s_text));
```

`Open` answers `NoApp` when no app opens the file. Files calls it when a file is tapped, and shows the file's details when no app opens it.

An interface is a permission. The list in the manifest is everything the app can reach outside its own screen, and anyone can read it before running the app. Code that calls a class whose interface the manifest does not name is not loaded. Without its `Uses` line, Laps has this in place of its screen, where the last words name the function it was refused, `uptime` of `system`:

```
Not loaded: The module could not be loaded: The imported Function was not provided by the environment: cm32p2|pegasi:os/system@0.1.uptime [] -> [(i32)]
```

A manifest that asks for an interface the system does not have is not loaded either:

```
Not loaded: The system has no interface named 'camera'.
```

The screen has room for four lines of a reason. The log has all of it, after `[GlieseOS] app Laps:`.

## What there is of .NET

The code is C# with .NET's own types: `string`, `List<T>`, `Dictionary<TKey, TValue>`, LINQ, exceptions, lambdas, string interpolation, `Random`, and a garbage collector. NetWasm compiles it ahead of time into one module, which carries what the app uses of the library and of the runtime, and nothing more.

So an app weighs what it calls, and a larger module takes longer to open:

| App | Module |
|---|---|
| one that sets a text and writes a line in the log | 19 KB |
| the console of Cosmic Inw4ders, without its cartridge | 37 KB |
| About | 44 KB |
| Laps | 66 KB |
| the Task Manager | 74 KB |
| an app with one LINQ query over an array | 90 KB |
| Settings | 106 KB |
| Files | 112 KB |
| Clock | 143 KB |
| an app with one call to `Regex.IsMatch` | 376 KB |

Part of .NET is not there, because a module has nothing under it but the system's interfaces:

| What | What happens |
|---|---|
| The time: `DateTime.Now`, `Environment.TickCount64`, `Stopwatch` | throws when it is called. Use `Phone.Uptime`, and `Phone.Time` for the date and the time of day |
| A thread: `new Thread(...).Start()` | throws when it is called |
| `Thread.Sleep` | a build error, `NW1009` |
| The console and files: `Console.WriteLine`, `File.Exists` | throws when it is called. Use `App.Log` for a line in the log, and `Storage` for the phone's folders |
| Reflection that looks members up: `typeof(T).GetMethods()` | throws when it is called |
| Unsafe code | a build error, `CS0227`: an app's project compiles with it off |

What throws does so with an exception the code can catch, a `PlatformNotSupportedException` for a thread. Not caught, it stops the app, and the log has what the exception said. This is what Laps leaves there with a thread started in `OnLap`:

```
[Laps] not caught: Thread creation is not supported on this NetWasm platform.
[GlieseOS] app Laps: Stopped: run: the module threw an exception it did not catch.
```

A member NetWasm does not have at all stops the build: an app's project turns the warning NetWasm gives for it, `NW1016`, into an error, so that the code does not fail on the phone later.

NetWasm is not at its version 1.0. Its own pages say what it has: [its limitations](https://github.com/zion-sati/netwasm/blob/main/docs/LIMITATIONS.md) and [its support status](https://github.com/zion-sati/netwasm/blob/main/docs/support-status.md).

## When an app stops

An app that goes wrong is stopped, and the phone goes on. Its last picture stays, with the reason under it and in the log, and opening it again starts it again from `Start`.

| What happened | What the screen says |
|---|---|
| An exception the code did not catch | `Stopped: run: the module threw an exception it did not catch.` The log has the exception's message on the line before |
| A call that ran too long | `Stopped: run: the call ran past the 20000000 instructions one may run.` |
| An element the layout does not have | `Stopped: start: app.find: the layout has no element with the id 'total'.` |
| A property an element does not have, here the rows of a `Label` | `Stopped: run: app.set-items: Label 'status' has no items.` |

The word after `Stopped:` is where it happened: `start`, or `run` for an event or a timer.

An app has 4 MiB of memory. Past it the code gets an `OutOfMemoryException`, which stops the app like any other exception when nothing catches it.

The other limits are far from what a screen needs, and going past one stops the app too:

| Limit | |
|---|---|
| Events an app answers | 64 |
| Timers | 8 |
| A text given to the system | 4096 bytes |
| The rows a list takes in one call | 1024 |
| Frames of a cartridge in one call | 6 |

## Not there yet

- The keyboard on the screen anywhere but in a dialog's field and a `TextArea`.
- Bytes: `Storage` reads and writes texts of 64 KiB at most, and no picture or other file of bytes.
- The network: the system downloads packages for the app that has `packages`, tells the app that has `system` how the network is set, and gives an app nothing else of it. An app opens no connection.
- Work while another screen is shown: an app that is not on the screen waits.

## Summary

| Task | Call |
|---|---|
| Find an element of the layout | `App.Find("id")` |
| Set a text | `element.SetText(text)` |
| Read a text, as what was typed in a dialog's field | `element.GetText()` |
| Say what a field takes, and what it shows while it is empty | `element.SetKeys(FieldKeys.Time)`, `element.SetHint(text)` |
| Fill a list | `element.SetItems(rows)` |
| Fill a list with pictures and notes, and add the rows that follow | `element.SetRows(rows)`, `element.AddRows(rows)` |
| Read or set the selected row, or the color chosen | `element.SelectedIndex` |
| Read or turn a switch | `element.Checked` |
| Give a grid its colors | `element.SetColors(colors)` |
| Mark rows of a list, and read the ones marked | `element.Marking`, `element.SetMark(row, marked)`, `element.GetMarks()` |
| Show or hide a bar of commands, open or close a dialog | `element.Show()`, `element.Hide()` |
| Show another page of the screen | `element.Show()` |
| Dim a command | `element.Enabled = false` |
| Leave the app's screen, which ends the app | `App.Leave()` |
| Answer an event of the layout | `App.On("name", action)` |
| Run an action on a period | `App.Every(milliseconds, action)` |
| Write a line in the log | `App.Log(text)` |
| Read the buttons held on a gamepad | `element.Buttons` |
| Run frames of a cartridge | `element.RunFrames(frames, buttons)` |
| Read the up time | `Phone.Uptime` |
| Read the date and the time | `Phone.Time` |
| Read the settings, and change one | `Settings.Current`, `Settings.Address`, `Settings.SetAccent(index)` and the other `Set` methods |
| Read what the system found of the machine | `Phone.Panel`, `Phone.Cores`, `Phone.Ram`, `Phone.Disk`, `Phone.Pointer`, `Phone.Kernel`, `Phone.Form` |
| Read the battery | `Phone.Battery` |
| Read how the network is set, and whether the device is on it | `Phone.Network`, `Phone.Link` |
| Read the memory's figures | `Memory.TotalPages`, `Memory.FreePages`, `Memory.PageSize`, `Memory.Collections` |
| List what the phone runs | `Processes.All()` |
| Read the memory of an app | `Processes.MemoryOf(id)` |
| End an app, or show one | `Processes.End(id)`, `Processes.SwitchTo(id)` |
| Read what the storage is ready for | `Storage.State` |
| List a part of a folder of the storage | `Storage.ReadFolder(path, order, first, count)` |
| Make a folder | `Storage.CreateFolder(path)` |
| Rename a file or a folder | `Storage.Rename(path, name)` |
| Delete a file, or a folder with all it holds | `Storage.Delete(path)` |
| Read the repository's list, and list the apps | `Packages.Refresh()`, `Packages.All()` |
| Install an app, with how far the install is on a button, remove one, show one | `Packages.Install(name, button)`, `Packages.Remove(name)`, `Packages.Open(name)` |
