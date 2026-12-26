using System;

namespace GlieseOS.Drivers.Wifi;

/// <summary>Takes a packet the network sent, from the address it goes to up to its last byte. The bytes are the taker's for the call only.</summary>
internal delegate void PacketTaker(ReadOnlySpan<byte> packet);
