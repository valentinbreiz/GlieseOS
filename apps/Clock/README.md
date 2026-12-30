# Clock

Clock has alarms, a timer, a stopwatch and the time in other cities. The Store installs it, on the watch and on the phone.

<p align="center">
  <img src="../../docs/images/clock-app.png" alt="Clock running in GlieseOS" width="640"><br>
  <sub>Clock, in the PinePhone virtual machine: its first page, and its timer ringing over About with Clock closed.</sub>
</p>

Its first page says what each part is doing, and a tap opens one. [Clock](../../docs/apps.md#clock) has what each does, how it rings and what it looks like on the watch.

An alarm and the timer ring with the app closed: they are the system's, and Clock only sets them. The stopwatch and the cities are Clock's own. It has the system keep them, so the stopwatch goes on while Clock is closed. All of it lasts until the device restarts. Removing Clock drops the alarms and the timer.

Its code is about 1,600 lines of C#, which make a module of 143 KB.

## What it reaches

An app reaches nothing of the system but the interfaces its manifest names. Clock's names two:

| Interface | What Clock does with it |
|---|---|
| `alarms` | reads, adds, changes and removes the alarms; reads, starts, pauses and cancels the timer |
| `system` | reads the date and the time, how the clock counts, the up time the stopwatch counts on, and whether it is a watch or a phone |

## Sources

| File | What it holds |
|---|---|
| `package.xml` | the manifest |
| `Clock.xml` | the screen: eight pages and five dialogs |
| `Program.cs` | the first page, and what calls the part that is shown |
| `ClockPart.cs` | what a part is |
| `AlarmsPart.cs`, `TimerPart.cs`, `StopwatchPart.cs`, `WorldPart.cs` | the four parts |
| `KeptState.cs` | what the system keeps for it while it is closed |
| `LapTimer.cs` | the stopwatch |
| `WorldClock.cs`, `WorldCity.cs`, `SummerTime.cs` | the cities, and the rules of their summer times |
| `TimeText.cs`, `LengthText.cs` | how it writes and reads a time of the day and a length of time |

`make apps` builds the package under `packages/Clock/`, which the Store installs once it is published.

What Clock stands on in the kernel:

| Path | What it holds |
|---|---|
| [`src/Timekeeping/`](../../src/Timekeeping) | the clock, the alarms, the timer, and what rings |
| [`src/Apps/Interfaces/AlarmsInterface.cs`](../../src/Apps/Interfaces/AlarmsInterface.cs) | the `alarms` interface |
| [`src/Shell/RingScreen.cs`](../../src/Shell/RingScreen.cs) | what the device shows while an alarm or the timer rings |
| [`src/Apps/KeptText.cs`](../../src/Apps/KeptText.cs) | the text the system keeps for an app |
