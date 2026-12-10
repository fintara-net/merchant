using System.Net;
using System.Net.Sockets;
using System.Text;

namespace PermissionApp.Tests.Support;

/// <summary>
/// A minimal SMTP server on a free local port: enough for a real client to send to it. It keeps
/// what it receives, and can refuse mail with a chosen reply code.
/// </summary>
public sealed class FakeSmtpServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _accepting;

    public FakeSmtpServer()
    {
        _listener.Start();
        _accepting = AcceptAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>The DATA part of every accepted message (headers and body)</summary>
    public List<string> Messages { get; } = [];

    /// <summary>Recipients of every accepted message</summary>
    public List<string> Recipients { get; } = [];

    /// <summary>The AUTH PLAIN argument each time a client logged in</summary>
    public List<string> Logins { get; } = [];

    /// <summary>Set to e.g. "421 Try again later" to refuse MAIL FROM</summary>
    public string? RefuseMailWith { get; set; }

    private async Task AcceptAsync()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = ServeAsync(client);
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        var stream = client.GetStream();
        var reader = new StreamReader(stream, Encoding.ASCII);
        var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };
        string? recipient = null;
        try
        {
            await writer.WriteLineAsync("220 fake ESMTP");
            while (await reader.ReadLineAsync(_stop.Token) is { } line)
            {
                var command = line.Split(' ', 2)[0].ToUpperInvariant();
                switch (command)
                {
                    case "EHLO":
                        await writer.WriteAsync("250-fake\r\n250-AUTH PLAIN\r\n250 8BITMIME\r\n");
                        break;
                    case "HELO":
                        await writer.WriteLineAsync("250 fake");
                        break;
                    case "AUTH":
                        lock (Logins) Logins.Add(line.Split(' ').Last());
                        await writer.WriteLineAsync("235 2.7.0 Authenticated");
                        break;
                    case "MAIL":
                        await writer.WriteLineAsync(RefuseMailWith ?? "250 OK");
                        break;
                    case "RCPT":
                        recipient = line[(line.IndexOf('<') + 1)..line.IndexOf('>')];
                        await writer.WriteLineAsync("250 OK");
                        break;
                    case "DATA":
                        await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");
                        var data = new StringBuilder();
                        while (await reader.ReadLineAsync(_stop.Token) is { } dataLine && dataLine != ".")
                        {
                            data.Append(dataLine).Append("\r\n");
                        }
                        lock (Messages)
                        {
                            Messages.Add(data.ToString());
                            Recipients.Add(recipient ?? "");
                        }
                        await writer.WriteLineAsync("250 OK queued");
                        break;
                    case "QUIT":
                        await writer.WriteLineAsync("221 Bye");
                        return;
                    default:
                        await writer.WriteLineAsync("250 OK");
                        break;
                }
            }
        }
        catch (IOException) { }
        catch (OperationCanceledException) { }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Stop();
        await _accepting;
        _stop.Dispose();
    }
}
