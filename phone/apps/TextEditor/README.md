# Text Editor

The Text Editor writes and changes the texts of the phone's storage. Its tile starts a new text, and a tap on a text in [Files](../Files/README.md) opens that text in it. The Store installs it, as it does Files.

<p align="center">
  <img src="../../docs/images/text-editor-app.png" alt="The Text Editor running in PegasiOS" width="640"><br>
  <sub>The Text Editor, in the PinePhone virtual machine: a text tapped in Files, then the same text with the keyboard out and a change to save.</sub>
</p>

The text fills the screen, under the name of its file. A finger scrolls it and throws it. A tap puts the caret where the finger lands and brings up the keyboard at the bottom of the screen, under Save and New, and Back hides the keyboard. A keyboard plugged into the phone types too, and its arrows, Home, End, Page Up and Page Down move the caret.

Save writes the file again. A new text has no file yet: Save asks for a name and puts the text in Documents, with `.txt` at the end of a name that has no ending of its own. New starts a new text. Back, New and a file opened from Files ask first when the text has changes that were not saved.

A text is UTF-8 and 64 KiB at most. A file whose lines end with a carriage return and a line feed, as on Windows, keeps them when it is saved. A file that holds something else than a text, or is larger, is not opened, and a dialog says why.

Its code is about 330 lines of C#, which make a module of 59 KB. The text itself never passes through it: the system puts a file's text in the screen's text area and writes it back, and the app only says which file. A text of 64 KiB would otherwise cost the app 15 million instructions to open and as many to save, of the 20 million a call may run, some 2 s in the virtual machine. Opened and saved by the system, it costs the app 11,000 to 18,000.

## Which files it opens

Its manifest names the endings of the files it opens:

```xml
<Opens ending="txt" />
<Opens ending="md" />
```

and so on for `log`, `ini`, `cfg`, `conf`, `json`, `xml`, `csv`, `yaml`, `yml`, `htm` and `html`. A tap on a file in Files asks the system to open it (`Storage.Open`). The system looks for the first package whose manifest names the ending of the file's name, the ones the phone comes with first, then shows that app and gives it the file. It is a choice of the system, not of Files: any app can name endings in its manifest, and any app with the `storage` interface can ask for a file to be opened.

The app learns of the file through the event its screen names for it, `onOpen="open"`, and reads the path with `App.OpenedFile`. An app left with Home stays loaded, so a second file opened from Files then reaches the same app, which asks first when its text has changes. Back ends the app, once its changes are saved or discarded.

## What it reaches

An app reaches nothing of the system but the interfaces its manifest names. The Text Editor's names one:

| Interface | What the Text Editor does with it |
|---|---|
| `storage` | reads a text file, and writes one |

The Text Editor is an app like the others, with nothing of its own in the kernel. It calls `load-text` and `save-text`, which move a text between a file and a `TextArea` of the app's layout. The system checks that a file is UTF-8 before it shows it, and writes a text in UTF-8. Any app with the interface can call them, or `read-text` and `write-text` to have the text in its own memory.

## Sources

| File | What it holds |
|---|---|
| `package.xml` | the manifest, with the endings it opens |
| `TextEditor.xml` | the screen: a `TextArea`, a bar of two commands, and three dialogs |
| `Program.cs` | what opens a file, saves it, and asks before changes are lost |
| `TextEditor.csproj` | the project |

`make apps` builds the package under `packages/TextEditor/`, which `scripts/publish-apps.sh` publishes for the Store.

What the Text Editor stands on in the kernel:

| Path | What it holds |
|---|---|
| [`src/PegasiOS/Apps/Interfaces/StorageInterface.cs`](../../src/PegasiOS/Apps/Interfaces/StorageInterface.cs) | `load-text`, `save-text`, `read-text`, `write-text` and `open` |
| [`src/PegasiOS/Packages/PackageManager.cs`](../../src/PegasiOS/Packages/PackageManager.cs) | the app a file opens in |
| [`Screens/Elements/TextAreaElement.cs`](https://github.com/aura-systems/Aura.UI/blob/main/src/Aura.UI/Screens/Elements/TextAreaElement.cs), in the UI kit | the `TextArea` of a layout, which keeps the ends of a file's lines |
| [`src/PegasiOS/Shell/Screens/AppScreen.cs`](../../src/PegasiOS/Shell/Screens/AppScreen.cs) | a file given to an app once it is loaded |
| [`Screens/PhoneView.cs`](https://github.com/aura-systems/Aura.UI/blob/main/src/Aura.UI/Screens/PhoneView.cs), in the UI kit | the keyboard that comes and goes with the text, and Back that hides it |

The text area is the UI kit's: `TextArea`, in [Aura.UI](https://github.com/aura-systems/Aura.UI)'s `src/Aura.UI/Touch/Typing/`.
