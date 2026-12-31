using System;

namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>Fills bytes with random ones.</summary>
internal delegate void RandomFiller(Span<byte> bytes);
