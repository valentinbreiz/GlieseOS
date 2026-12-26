using System;
using GlieseOS.Drivers.Sdio;

namespace GlieseOS.Drivers.Wifi;

/// <summary>
/// The questions and orders the host gives the chip's firmware, each a control message the
/// firmware answers with one: sixteen bytes (the command, the length of what follows, flags
/// with the number of the exchange in their high half, and how it went), then the command's
/// own bytes. Most are about a variable the firmware names: its name, a zero, then its value.
/// </summary>
internal sealed class BcmControl
{
    /// <summary>The commands that read and write a named variable.</summary>
    private const uint GetVariable = 262;
    private const uint SetVariable = 263;

    /// <summary>The sixteen bytes: where each of the four words is.</summary>
    private const int HeaderLength = 16;
    private const int LengthAt = 4;
    private const int FlagsAt = 8;
    private const int StatusAt = 12;

    /// <summary>The flags: the firmware says the command failed, the command writes, and the number of the exchange in 31:16.</summary>
    private const uint Failed = 0x01;
    private const uint Writes = 0x02;
    private const int NumberShift = 16;

    /// <summary>No more than this is sent of a message, whatever length it names.</summary>
    private const int LongestSent = 1518;

    /// <summary>How long an answer is waited for, and how often the chip is asked.</summary>
    private const uint AnswerWaitMicroseconds = 2000000;
    private const uint AnswerStepMicroseconds = 500;

    private readonly BcmFrames _frames;
    private readonly IDelay _delay;

    private ushort _number;

    public BcmControl(BcmFrames frames, IDelay delay)
    {
        _frames = frames;
        _delay = delay;
    }

    /// <summary>What the firmware said of the last command when it refused it, a negative number of its own; 0 when it did not refuse it.</summary>
    public int LastRefusal { get; private set; }

    /// <summary>Reads a variable of the firmware.</summary>
    /// <param name="name">The variable's name.</param>
    /// <param name="value">Where its value goes; its length is what the firmware is asked for, and must hold the name.</param>
    /// <returns>Null once the value is read, else what did not pass.</returns>
    public string? Get(string name, Span<byte> value)
    {
        return Get(name, [], value);
    }

    /// <summary>Reads a variable of the firmware that is asked with parameters: they follow its name.</summary>
    /// <param name="parameters">What the firmware is told about the question.</param>
    /// <param name="value">Where the value goes; its length is what the firmware is asked for, and must hold the name and the parameters.</param>
    /// <returns>Null once the value is read, else what did not pass.</returns>
    public string? Get(string name, ReadOnlySpan<byte> parameters, Span<byte> value)
    {
        if (value.Length < name.Length + 1 + parameters.Length)
        {
            throw new ArgumentException("The value's buffer must hold the variable's name and its parameters.", nameof(value));
        }

        // The firmware is given the whole buffer, the name at its start.
        byte[] body = new byte[value.Length];
        for (int i = 0; i < name.Length; i++)
        {
            body[i] = (byte)name[i];
        }

        parameters.CopyTo(body.AsSpan(name.Length + 1));

        string? failure = Exchange(GetVariable, writes: false, body, name);
        if (failure is null)
        {
            body.CopyTo(value);
        }

        return failure;
    }

    /// <summary>Writes a variable of the firmware.</summary>
    /// <returns>Null once the firmware took it, else what did not pass.</returns>
    public string? Set(string name, ReadOnlySpan<byte> value)
    {
        byte[] body = new byte[name.Length + 1 + value.Length];
        for (int i = 0; i < name.Length; i++)
        {
            body[i] = (byte)name[i];
        }

        value.CopyTo(body.AsSpan(name.Length + 1));
        return Exchange(SetVariable, writes: true, body, name);
    }

    /// <summary>Gives the firmware an order that is about no variable: a command and its bytes.</summary>
    /// <param name="command">The command's number.</param>
    /// <param name="name">What the command is called when it does not pass.</param>
    /// <returns>Null once the firmware took it, else what did not pass.</returns>
    public string? Order(uint command, string name, ReadOnlySpan<byte> value)
    {
        return Exchange(command, writes: true, value.ToArray(), name);
    }

    /// <summary>Asks the firmware a question that is about no variable: a command, and room for its answer.</summary>
    /// <param name="command">The command's number.</param>
    /// <param name="name">What the command is called when it does not pass.</param>
    /// <param name="value">What the firmware is given with the question, and where its answer goes.</param>
    /// <returns>Null once the firmware answered, else what did not pass.</returns>
    public string? Ask(uint command, string name, Span<byte> value)
    {
        byte[] body = value.ToArray();
        string? failure = Exchange(command, writes: false, body, name);
        if (failure is null)
        {
            body.CopyTo(value);
        }

        return failure;
    }

    /// <summary>Sends a command and waits for its answer, which replaces <paramref name="body"/>.</summary>
    private string? Exchange(uint command, bool writes, byte[] body, string name)
    {
        LastRefusal = 0;

        // The firmware says in its frames how many it takes: it is asked until it takes one.
        string? failure = Wait(() => _frames.CanSend, out _);
        if (failure is not null)
        {
            return $"{name}: {failure}";
        }

        if (!_frames.CanSend)
        {
            return $"{name}: the firmware takes no message";
        }

        _number++;
        uint flags = ((uint)_number << NumberShift) | (writes ? Writes : 0);
        byte[] message = new byte[Math.Min(HeaderLength + body.Length, LongestSent)];
        Store(message, 0, command);
        Store(message, LengthAt, (uint)body.Length);
        Store(message, FlagsAt, flags);
        body.AsSpan(0, message.Length - HeaderLength).CopyTo(message.AsSpan(HeaderLength));

        SdioStatus status = _frames.SendControl(message);
        if (status != SdioStatus.Done)
        {
            return $"{name}: not sent ({status})";
        }

        // An answer to an earlier exchange is passed over.
        byte[]? answer = null;
        failure = Wait(
            () =>
            {
                byte[]? control = _frames.TakeControl();
                if (control is not null && control.Length >= HeaderLength && (Load(control, FlagsAt) >> NumberShift) == _number)
                {
                    answer = control;
                }

                return answer is not null;
            },
            out _);
        if (failure is not null)
        {
            return $"{name}: {failure}";
        }

        if (answer is null)
        {
            return _frames.FirmwareHasStopped ? $"{name}: the firmware stopped" : $"{name}: no answer";
        }

        if ((Load(answer, FlagsAt) & Failed) != 0)
        {
            LastRefusal = (int)Load(answer, StatusAt);
            return $"{name}: refused ({LastRefusal})";
        }

        int given = Math.Min(answer.Length - HeaderLength, body.Length);
        answer.AsSpan(HeaderLength, given).CopyTo(body);
        return null;
    }

    /// <summary>Asks the chip for frames until <paramref name="done"/> says so or the time is up.</summary>
    /// <returns>Null, or the failure of the bus.</returns>
    private string? Wait(Func<bool> done, out uint waited)
    {
        waited = 0;
        while (true)
        {
            if (done())
            {
                return null;
            }

            if (waited > AnswerWaitMicroseconds)
            {
                return null;
            }

            SdioStatus status = _frames.Poll();
            if (status != SdioStatus.Done)
            {
                return $"the chip's frames failed ({status})";
            }

            if (done())
            {
                return null;
            }

            _delay.Wait(AnswerStepMicroseconds);
            waited += AnswerStepMicroseconds;
        }
    }

    private static void Store(byte[] bytes, int at, uint value)
    {
        bytes[at] = (byte)value;
        bytes[at + 1] = (byte)(value >> 8);
        bytes[at + 2] = (byte)(value >> 16);
        bytes[at + 3] = (byte)(value >> 24);
    }

    private static uint Load(byte[] bytes, int at)
    {
        return bytes[at] | ((uint)bytes[at + 1] << 8) | ((uint)bytes[at + 2] << 16) | ((uint)bytes[at + 3] << 24);
    }
}
