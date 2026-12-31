using System;

namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>Sends the phone a message of the pairing. The bytes are the sender's for the call only.</summary>
internal delegate void PairingSender(ReadOnlySpan<byte> message);
