// This code is licensed under the BSD 3-Clause license (see LICENSE for details)

namespace PegasiOS.Apps;

/// <summary>An element of an app's layout with the buttons of a gamepad on it, which the app reads.</summary>
internal interface IGamePad
{
    /// <summary>The buttons held now.</summary>
    PadButtons HeldButtons { get; }
}
