using System;
using System.Collections.Generic;

namespace GlieseOS.Drivers.Bluetooth.Link;

/// <summary>
/// What the watch offers a phone: its name, what it is, and a line of text each way, the
/// "Nordic UART service" that apps of phones know a Bangle.js by. The phone writes to one end
/// of it and is told what the watch says at the other. Neither is open to a phone that was
/// not paired with the watch's code.
/// </summary>
internal sealed class PhoneService
{
    /// <summary>The longest line that is taken. What a phone writes past it, up to the line's end, is dropped.</summary>
    public const int LongestLine = 4096;

    /// <summary>What a watch is among the kinds of devices.</summary>
    private const ushort WatchAppearance = 0x00C0;

    // The services every device has, their characteristics, and how a phone asks to be told.
    private const ushort AccessService = 0x1800;
    private const ushort AttributeService = 0x1801;
    private const ushort NameType = 0x2A00;
    private const ushort AppearanceType = 0x2A01;
    private const ushort SubscriptionType = 0x2902;

    // What a phone is told it can do with a characteristic.
    private const byte CanRead = 0x02;
    private const byte CanWriteSilently = 0x04;
    private const byte CanWrite = 0x08;
    private const byte CanBeTold = 0x10;

    private const byte LineEnd = (byte)'\n';

    private readonly List<GattAttribute> _table = [];
    private readonly byte[] _line = new byte[LongestLine];
    private readonly ushort _fromPhone;
    private readonly ushort _subscription;

    private int _lineLength;
    private bool _isTooLong;

    /// <param name="name">The watch's name.</param>
    public PhoneService(string name)
    {
        StartService(Short(AccessService));
        Characteristic(Short(NameType), CanRead, GattAccess.Read, System.Text.Encoding.ASCII.GetBytes(name));
        Characteristic(Short(AppearanceType), CanRead, GattAccess.Read, Short(WatchAppearance));
        StartService(Short(AttributeService));
        StartService(LineType(1));
        _fromPhone = Characteristic(LineType(2), CanWrite | CanWriteSilently, GattAccess.Write | GattAccess.Trusted, []);
        ToPhone = Characteristic(LineType(3), CanBeTold, GattAccess.None, []);
        _subscription = Add(Short(SubscriptionType), new byte[2], GattAccess.Read | GattAccess.Write | GattAccess.Trusted);
        Server = new AttributeServer(_table, OnWritten);
    }

    public AttributeServer Server { get; }

    /// <summary>The attribute the watch speaks to the phone with.</summary>
    public ushort ToPhone { get; }

    /// <summary>Whether the phone asked to be told what the watch says.</summary>
    public bool IsHeard { get; private set; }

    /// <summary>Hears each line the phone wrote, without its end. The bytes are its for the call only.</summary>
    public LineTaker? LineCame { get; set; }

    /// <summary>The lines that came and their bytes, and those that were too long.</summary>
    public int Lines { get; private set; }

    public long Bytes { get; private set; }

    public int TooLong { get; private set; }

    /// <summary>The number the line's service is found by, its lowest byte first.</summary>
    public static byte[] LineService => LineType(1);

    /// <summary>The phone is gone: a line it had begun is no line, and the next one asks again to be told.</summary>
    public void Forget()
    {
        IsHeard = false;
        _table[_subscription - 1].Value.AsSpan().Clear();
        _lineLength = 0;
        _isTooLong = false;
        Server.Forget();
    }

    private byte OnWritten(ushort handle, ReadOnlySpan<byte> value)
    {
        if (handle == _subscription)
        {
            if (value.Length != 2)
            {
                return AttributeServer.WrongLength;
            }

            IsHeard = (value[0] & 1) != 0;
            _table[handle - 1].Value[0] = IsHeard ? (byte)1 : (byte)0;
            return 0;
        }

        if (handle == _fromPhone)
        {
            TakeText(value);
        }

        return 0;
    }

    private void TakeText(ReadOnlySpan<byte> text)
    {
        Bytes += text.Length;
        foreach (byte value in text)
        {
            if (value == LineEnd)
            {
                if (_isTooLong)
                {
                    TooLong++;
                }
                else
                {
                    Lines++;
                    LineCame?.Invoke(_line.AsSpan(0, _lineLength));
                }

                // A line can hold what a message said: it is not left in memory.
                _line.AsSpan(0, _lineLength).Clear();
                _lineLength = 0;
                _isTooLong = false;
            }
            else if (_lineLength == LongestLine)
            {
                _isTooLong = true;
            }
            else
            {
                _line[_lineLength++] = value;
            }
        }
    }

    private void StartService(byte[] kind)
    {
        Add(Short(AttributeServer.ServiceType), kind, GattAccess.Read);
    }

    /// <summary>Adds a characteristic: a line that says it, then the one that holds it.</summary>
    /// <returns>The place of the second.</returns>
    private ushort Characteristic(byte[] kind, int properties, GattAccess access, byte[] value)
    {
        int place = _table.Count + 2;
        Add(Short(AttributeServer.CharacteristicType), [(byte)properties, (byte)place, (byte)(place >> 8), .. kind], GattAccess.Read);
        return Add(kind, value, access);
    }

    private ushort Add(byte[] type, byte[] value, GattAccess access)
    {
        _table.Add(new GattAttribute(type, value, access));
        EndService();
        return (ushort)_table.Count;
    }

    /// <summary>The last service that was started goes to the end of the table.</summary>
    private void EndService()
    {
        for (int i = _table.Count - 1; i >= 0; i--)
        {
            if (_table[i].Type is [0x00, 0x28])
            {
                _table[i].LastOfService = (ushort)_table.Count;
                return;
            }
        }
    }

    private static byte[] Short(ushort number)
    {
        return [(byte)number, (byte)(number >> 8)];
    }

    /// <summary>6E40000n-B5A3-F393-E0A9-E50E24DCCA9E: 1 is the line, 2 the end a phone writes to, 3 the one it is told at.</summary>
    private static byte[] LineType(byte part)
    {
        return [0x9E, 0xCA, 0xDC, 0x24, 0x0E, 0xE5, 0xA9, 0xE0, 0x93, 0xF3, 0xA3, 0xB5, part, 0x00, 0x40, 0x6E];
    }
}
