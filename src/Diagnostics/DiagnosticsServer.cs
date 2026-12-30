using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Cosmos.Kernel.System.Diagnostics;
using Cosmos.Kernel.System.Network;

namespace GlieseOS.Diagnostics;

/// <summary>
/// Says what the watch's drivers found to whoever connects to it, in a build made to try them
/// (<c>-p:NetworkDiagnostics=true</c>): the watch has no serial port, and its face is not the
/// place for it. A connection is sent the report as it is at that moment
/// (<see cref="DiagnosticsReport"/>), as text, and is closed: <c>nc (address) 2323</c> prints it.
/// <para>
/// Nothing that is sent to the watch is read, so a connection can ask for nothing else and
/// change nothing. Anyone on the watch's network can read the report.
/// </para>
/// </summary>
internal static class DiagnosticsServer
{
    /// <summary>The port the watch listens on.</summary>
    public const int Port = 2323;

    /// <summary>The connections that wait for their turn at most.</summary>
    private const int MostWaiting = 16;

    /// <summary>How long a reader that takes nothing more is waited for, and the pause when no connection could be taken.</summary>
    private const int SendMilliseconds = 10000;
    private const int PauseMilliseconds = 1000;

    /// <summary>Listens, on a thread of its own, in a kernel with a network. The card may have no address yet. Call it once the drivers have started.</summary>
    public static void Start()
    {
        if (!NetworkManager.IsEnabled)
        {
            return;
        }

        try
        {
            DiagnosticsReport.Begin();
            TcpListener listener = new(IPAddress.Any, Port);
            listener.Start(MostWaiting);
            new Thread(() => Run(listener)).Start();
        }
        catch (Exception exception)
        {
            // The watch goes on without its diagnostics.
            Write($"not listening: {exception.Message}");
        }
    }

    private static void Run(TcpListener listener)
    {
        while (true)
        {
            Socket reader;
            try
            {
                reader = listener.AcceptSocket();
            }
            catch (Exception exception)
            {
                Write($"no connection taken: {exception.Message}");
                Thread.Sleep(PauseMilliseconds);
                continue;
            }

            Send(reader);
        }
    }

    /// <summary>Sends the report to a reader and closes the connection. One that left is no trouble to the next.</summary>
    private static void Send(Socket reader)
    {
        try
        {
            using (reader)
            {
                reader.SendTimeout = SendMilliseconds;
                byte[] report = Encoding.UTF8.GetBytes(DiagnosticsReport.Write());
                reader.Send(report, 0, report.Length, SocketFlags.None);
                Write($"{report.Length} bytes sent");
            }
        }
        catch (Exception exception)
        {
            Write($"not sent: {exception.Message}");
        }
    }

    private static void Write(string text)
    {
        Log.WriteString($"[GlieseOS] diagnostics: {text}\n");
    }
}
