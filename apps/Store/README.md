# Store

The Store installs apps on the phone. The phone comes with three apps, About, Settings and the Store, which is behind the Store tile. Every other app is installed by the Store from an online repository, `https://aura.valentin.bzh/pegasi`: a list, `repository.json`, and one file for each package, in the format of [Aura's repository](https://github.com/aura-systems/Aura-Operating-System/tree/main/SRC/Packages).

<p align="center">
  <img src="../../docs/images/store-app.png" alt="The Store running in GlieseOS" width="320"><br>
  <sub>The Store's page of Files, as it installs, in the PinePhone virtual machine.</sub>
</p>

It lists the repository's apps and the ones the phone has. The apps that have an update come first, and the line over the list says so. The list is read when the Store starts and each time its screen comes back, so a version published while the Store waited behind Home shows without a tap on Refresh. A tap on a row opens the app's page: what the app is, its version, its size, its author, whether the phone has it, and what it can reach of the system. The button at the top of the page installs the app, updates it or opens it, and Remove is at the bottom while the app is installed. Before anything is installed, a dialog says what the app can reach of the system: the interfaces its package asks for. The button then fills from the left as the install goes. An installed app is one file of the phone's storage, `/Apps/<Name>.pkg`. It gets a tile at once, and is there the next time the phone starts. On a blank disk, the Store offers to set the disk up first.

Its code is about 700 lines of C#, which make a module of 69 KB. Installing an app takes half a second to three quarters of a second in the virtual machine: about half of it the download, and most of the rest the validation of its code.

## A download is not trusted

Over https, the server proves itself with a certificate that leads to one of Mozilla's roots and names the host. A package is a zip archive, and the kernel takes nothing of it on its word:

- every place and every size the archive gives is checked against the bytes there are, each file against the CRC-32 the archive keeps of it, and a file's name is one name, with no folder in it;
- the package is the one the list tells of: the same name, and the same interfaces as the list said and the dialog showed;
- each of its modules is validated by the kernel's engine before the package is written to the storage.

A package that fails any of it leaves the phone as it was. The files of a package are stored in its archive as they are, not compressed: the kernel has nothing to inflate them with. Packages are not signed: the phone trusts the one repository whose address is built in its kernel, as far as TLS proves it.

The network is the virtual machine's: the kernel has no driver for the phone's Wi-Fi or its modem yet. Without a network, the Store says so and lists what is installed.

## What it reaches

An app reaches nothing of the system but the interfaces its manifest names. The Store's names two:

| Interface | What the Store does with it |
|---|---|
| `packages` | reads the repository's list and what the phone has, installs an app, removes one, opens one |
| `storage` | sees whether the disk has a volume, and sets a blank disk up |

The Store is an app like the others: any app has the `packages` interface once its manifest asks for it. The app gives no address: the system downloads from the repository it has. [Packages and the Store](../../docs/app-architecture.md#packages-and-the-store) has the rest.

## Publishing an app

`make apps` builds the packages, and `scripts/publish-apps.sh <destination>` publishes the ones the phone does not come with: it zips each to `packages/<Name>.pkg` and writes `repository.json` from their manifests, into a folder or over rsync.

## Sources

| File | What it holds |
|---|---|
| `package.xml` | the manifest |
| `Store.xml` | the screen: the page of the apps, the page of one app and five dialogs |
| `Program.cs` | what fills the pages and answers their events |
| `PendingWork.cs` | what the Store said it is about to do, and does once the phone has shown the words |
| `TextFormats.cs` | how the Store writes a size, and a text that has to fit a width |

`make apps` builds the package into the kernel's image, under `Resources/Apps/Store/`.

What the Store stands on in the kernel, and beside it:

| Path | What it holds |
|---|---|
| [`src/Network/`](../../src/Network) | what downloads: an http or https GET, with a bound on what it takes, over [Cosmos.Network.Http](https://github.com/CosmosOS/Cosmos.Network.Http) |
| [`src/Packages/`](../../src/Packages) | the repository's list, the archive a package travels in, and the package manager: what installs a package, removes one, and reads the installed ones when the phone starts |
| [`src/Apps/Interfaces/PackagesInterface.cs`](../../src/Apps/Interfaces/PackagesInterface.cs) | the `packages` interface |
| [`packages/`](../../packages), [`scripts/publish-apps.sh`](../../scripts/publish-apps.sh) | the built packages of the apps the phone does not come with, and what publishes them |
