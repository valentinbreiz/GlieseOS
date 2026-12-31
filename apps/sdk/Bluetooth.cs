// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace GlieseOS.Sdk;

/// <summary>
/// The phone paired with the device over Bluetooth: the "bluetooth" interface. An app has it
/// when its package.xml asks, with &lt;Uses interface="bluetooth" /&gt;; without it, the app is
/// not loaded.
/// <para>
/// The device takes one phone at a time. A pairing starts on the phone, and the system shows the
/// code to type there: no app sees it. The device goes about what is asked here on its own time:
/// a method returns at once, and <see cref="Status" /> says what came of it.
/// </para>
/// </summary>
public static class Bluetooth
{
    /// <summary>How far the device is with its phone. It changes while an app runs.</summary>
    public static BluetoothStatus Status => BluetoothImports.Status();

    /// <summary>
    /// Turns it on or off, until the device restarts: it is on then. Off, no phone sees the
    /// device, and the one that is on it is let go, and stays known.
    /// </summary>
    public static void Turn(bool on)
    {
        BluetoothImports.Turn(on);
    }

    /// <summary>Forgets the phone, which is let go: it needs a new code to come back.</summary>
    public static void Forget()
    {
        BluetoothImports.Forget();
    }
}
