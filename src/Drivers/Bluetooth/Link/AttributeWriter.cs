using System;

namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>Hears what a phone wrote to an attribute it may write to.</summary>
/// <param name="handle">The attribute's place in the table, from 1.</param>
/// <returns>0 when it was taken, else the error the phone is answered, one of <see cref="AttributeServer"/>'s.</returns>
internal delegate byte AttributeWriter(ushort handle, ReadOnlySpan<byte> value);
