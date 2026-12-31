// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

using GlieseOS.Sdk;

namespace SettingsApp;

/// <summary>
/// The Bluetooth's page: its switch, how the device is with its phone, and a button that forgets
/// the phone. A pairing starts on the phone: the page says how, and the system shows the code.
/// The device does what is asked on its own time, so the page looks at how it goes.
/// </summary>
internal static class BluetoothPage
{
    /// <summary>How often the page looks at the phone, while it is shown.</summary>
    private const int LookPeriod = 300;

    private static Element s_on;
    private static Element s_note;
    private static Element s_forget;

    private static bool s_open;

    /// <summary>What the page shows, as it was last seen.</summary>
    private static string s_seen = string.Empty;

    /// <summary>Finds the page's elements and asks for its events. Once, when the app starts.</summary>
    public static void Start()
    {
        s_on = App.Find("bluetooth-on");
        s_note = App.Find("bluetooth-note");
        s_forget = App.Find("bluetooth-forget");
        App.On("bluetooth-turn", OnTurn);
        App.On("bluetooth-ask", () => App.Find("bluetooth-dialog").Show());
        App.On("bluetooth-forget", OnForget);
        App.Every(LookPeriod, OnLook);
    }

    /// <summary>The page is about to be shown.</summary>
    public static void Open()
    {
        s_open = true;
        Fill(Bluetooth.Status);
    }

    public static void Leave()
    {
        s_open = false;
    }

    /// <summary>How the device is with its phone, for the row that leads to the page.</summary>
    public static string InShort(BluetoothStatus status)
    {
        return status.State switch
        {
            BluetoothState.Failed => "Not working",
            BluetoothState.Off => "Off",
            BluetoothState.Connected => "Connected",
            _ => "On"
        };
    }

    private static void OnTurn()
    {
        Bluetooth.Turn(s_on.Checked);
        Fill(Bluetooth.Status);
    }

    private static void OnForget()
    {
        Bluetooth.Forget();
        Fill(Bluetooth.Status);
    }

    private static void OnLook()
    {
        if (!s_open)
        {
            return;
        }

        BluetoothStatus status = Bluetooth.Status;
        if (SeenOf(status) != s_seen)
        {
            Fill(status);
        }
    }

    private static void Fill(BluetoothStatus status)
    {
        s_seen = SeenOf(status);
        s_on.Checked = status.State is not (BluetoothState.Off or BluetoothState.Failed);
        s_note.SetText(InFull(status));
        if (status.Known)
        {
            s_forget.Show();
        }
        else
        {
            s_forget.Hide();
        }
    }

    private static string InFull(BluetoothStatus status)
    {
        return status.State switch
        {
            BluetoothState.Failed => $"Bluetooth stopped: {status.Problem}. It starts again with the device.",
            BluetoothState.Off => "No phone can see the device.",
            BluetoothState.Connected => "The phone is connected.",
            BluetoothState.Joining => "A phone is connecting...",
            _ => status.Known
                ? "Waiting for the phone. It comes back with no code."
                : $"To pair a phone, add {status.Name} in its Gadgetbridge app, then type the code shown here."
        };
    }

    private static string SeenOf(BluetoothStatus status)
    {
        return $"{(int)status.State} {status.Known}";
    }
}
