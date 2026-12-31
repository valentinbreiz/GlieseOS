using System;

namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>Hears a line a phone wrote, without its end. The bytes are the taker's for the call only.</summary>
internal delegate void LineTaker(ReadOnlySpan<byte> line);
