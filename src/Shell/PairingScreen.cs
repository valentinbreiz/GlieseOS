using System;
using GlieseOS.Apps;
using GlieseOS.Drivers.Bluetooth.Link;
using GlieseOS.Hardware;

namespace GlieseOS.Shell;

/// <summary>
/// What a device shows over everything else while a phone asks to be paired with it: the code to
/// type on that phone. Who types it holds both devices, which is what the pairing rests on. The
/// screen goes with the code, once it was typed, right or wrong, or by its button, which tells
/// the phone no. Back is that too.
/// </summary>
internal sealed class PairingScreen
{
    private const string LayoutFile = "Pairing.xml";

    /// <summary>The digits are read in two halves.</summary>
    private const int Half = 3;

    public AppHost Host { get; }

    /// <summary>The code it shows.</summary>
    public string Code { get; }

    /// <summary>Whether the phone was told no.</summary>
    public bool IsOver { get; private set; }

    /// <param name="code">Six digits.</param>
    /// <param name="width">The width a component of the screen spans.</param>
    public PairingScreen(string code, int width)
    {
        Code = code;
        Host = new AppHost("Pairing", width, LayoutFile, EmbeddedFiles.ReadText(LayoutFile));
        Host.On("cancel", OnCancel);
        Host.Find("code").Text = string.Concat(code.AsSpan(0, Half), " ", code.AsSpan(Half));
        Vibrator.Knock();
    }

    private void OnCancel()
    {
        PhoneLink.Current?.Decline();
        Host.Log("declined");
        IsOver = true;
    }
}
