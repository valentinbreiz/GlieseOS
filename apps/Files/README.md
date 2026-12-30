# Files

Files is the phone's file manager: it shows the folders and the files of the phone's storage, makes a folder, renames, and deletes what is selected. The Store installs it, and it is behind the Files tile.

<p align="center">
  <img src="../../docs/images/files-app.png" alt="Files running in PegasiOS" width="320"><br>
  <sub>Files, on a folder of the phone's storage, in the PinePhone virtual machine.</sub>
</p>

It lists a folder with its folders first, by name or by size, each entry with a picture of its kind, and a finger scrolls the list. A tap on a row opens a folder, or a file in the app that opens its kind: a text in the [Text Editor](../TextEditor/README.md). A file no app opens has its details told in a dialog. Back goes to the folder above. New folder asks for a name, which the keyboard on the screen types. A finger that stays on a row, or Select, starts a selection: a tap then marks a row, and the bar under the list renames what is marked or deletes it, a folder with all it holds. Nothing is deleted before a dialog has said what will be and was answered.

Its code is about 900 lines of C#, which make a module of 112 KB.

## The storage

The phone's storage is the first partition of its disk: a FAT volume, which the kernel mounts when it starts. FAT32 is what a memory card is sold with and what every other system reads, so what is on the phone is not shut in it. This puts a file in the phone's Pictures from Linux, with [mtools](https://www.gnu.org/software/mtools/), while the virtual machine is off (`emmc.img` is the phone's disk, at the root of the repository):

```bash
mcopy -i emmc.img@@1M Sunset.jpg ::/Pictures/
```

The kernel never writes to a disk on its own. What it does depends on what the disk holds:

| The disk | What the phone does |
|---|---|
| has a FAT volume in its first partition | mounts it |
| is blank: no partition, and nothing but zeros in its first mebibyte | leaves it blank. Files offers Set up, which asks first, then makes a partition table with one partition, a FAT32 volume in it and the phone's five folders. The Store offers the same before it installs its first app |
| holds anything else | leaves it as it is, and Files says so |

## What it reaches

An app reaches nothing of the system but the interfaces its manifest names. Files' names one:

| Interface | What Files does with it |
|---|---|
| `storage` | lists a folder, makes one, renames an entry, deletes what is marked, asks the system to open a file, and sets up a blank disk |

Files is an app like the others, with nothing of its own in the kernel: any app has the `storage` interface once its manifest asks for it. An app names a place by a path from the volume's root, as `/Documents/Notes`, so it has no name for anything outside the volume. The interface lists a folder a part at a time, in an order the system sorts it in, makes a folder, renames an entry, deletes a file or a folder with all it holds, and sets up a blank disk. It reads and writes texts, which Files leaves to the Text Editor, and it has no dates: [The storage](../../docs/app-architecture.md#the-storage) has the rest.

## Sources

| File | What it holds |
|---|---|
| `package.xml` | the manifest |
| `Files.xml` | the screen: where the folder shown is, the list of what it holds, three bars of commands and six dialogs |
| `Program.cs` | what fills the screen and answers its events |
| `Entry.cs` | what the folder shown holds under one name, with what its row says of it |
| `EntryKinds.cs` | the kinds of thing a folder holds: a folder, and a file by what its name ends with |
| `TextFormats.cs` | how Files writes a size, a count and a text that has to fit a width |

`make apps` builds the package under `packages/Files/`, which the Store installs once it is published.

What Files stands on in the kernel:

| Path | What it holds |
|---|---|
| [`src/PegasiOS/Storage/PhoneStorage.cs`](../../src/PegasiOS/Storage/PhoneStorage.cs) | the phone's volume over Cosmos's file systems: what mounts it, what sets a blank disk up, and where a path of an app is in the kernel's own tree |
| [`src/PegasiOS/Storage/FilePath.cs`](../../src/PegasiOS/Storage/FilePath.cs) | the check every path an app gives goes through |
| [`src/PegasiOS/Apps/Interfaces/StorageInterface.cs`](../../src/PegasiOS/Apps/Interfaces/StorageInterface.cs) | the `storage` interface |
