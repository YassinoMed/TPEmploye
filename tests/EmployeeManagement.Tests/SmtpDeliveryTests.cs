using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using EmployeeManagement.Api.Configuration;
using EmployeeManagement.Api.Services;
using EmployeeManagement.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace EmployeeManagement.Tests;

/// <summary>
/// Integration tests for the real SMTP transport of <see cref="EmailSender"/>:
/// a minimal fake SMTP relay is started on a loopback port and the sender must
/// complete the full EHLO / MAIL FROM / RCPT TO / DATA / QUIT dialogue against
/// it. These tests complement <see cref="MailConfigurationTests"/>, which only
/// covers the configuration resolution and the file-outbox fallback used when
/// no relay is configured.
/// </summary>
public class SmtpDeliveryTests
{
    // ------------------------------------------------- nominal delivery

    [Fact]
    public async Task SendAsync_DeliversTheMessageOverSmtp_WhenTheRelayIsConfigured()
    {
        using var server = new FakeSmtpServer();
        var sender = CreateSender(server.Port);

        var result = await sender.SendAsync(new EmailMessage(
            "amine.trabelsi@company.com",
            "Test SMTP",
            "Hello, this is an SMTP delivery test."));

        Assert.True(result.Success, result.Error);
        Assert.Null(result.OutboxPath);

        await WaitForAsync(() => server.GetData().Length > 0);

        Assert.Contains("no-reply@employee-management.local", server.GetLastMailFrom());
        Assert.Contains("amine.trabelsi@company.com", server.GetLastRcptTo());
        Assert.Contains("Subject: Test SMTP", server.GetData());
        Assert.Contains("To: amine.trabelsi@company.com", server.GetData());
        Assert.Contains("Hello, this is an SMTP delivery test.", server.GetData());
        Assert.Contains(server.GetCommands(), c => c.StartsWith("QUIT", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task SendAsync_Authenticates_WhenTheRelayAdvertisesAuthAndCredentialsAreSet()
    {
        using var server = new FakeSmtpServer(advertiseAuth: true);
        var sender = CreateSender(server.Port, username: "smtp-user", password: "smtp-pass");

        var result = await sender.SendAsync(new EmailMessage(
            "fatma.benali@company.com", "Auth test", "Body"));

        Assert.True(result.Success, result.Error);
        await WaitForAsync(() => server.GetData().Length > 0);
        Assert.Contains(server.GetCommands(), c => c.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("fatma.benali@company.com", server.GetLastRcptTo());
    }

    // ------------------------------------------------------ failure modes

    [Fact]
    public async Task SendAsync_ReturnsFailure_WhenTheRelayIsUnreachable()
    {
        var port = GetFreePort(); // opened then closed: nothing listens there
        var sender = CreateSender(port, timeoutSeconds: 5);

        var result = await sender.SendAsync(new EmailMessage("x@example.org", "S", "B"));

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.Null(result.OutboxPath); // must not silently fall back to the outbox
    }

    [Fact]
    public async Task SendAsync_ReturnsFailure_WhenTheRelayDoesNotAnswer()
    {
        using var server = new SilentSmtpServer();
        var sender = CreateSender(server.Port, timeoutSeconds: 2);

        var result = await sender.SendAsync(new EmailMessage("x@example.org", "S", "B"));

        Assert.False(result.Success);
        Assert.Contains("did not answer within 2 seconds", result.Error);
    }

    // ------------------------------------------- business flow over SMTP

    [Fact]
    public async Task AccountEmailService_SendsThePasswordResetLinkOverSmtp()
    {
        using var server = new FakeSmtpServer();
        var settings = CreateSettings(server.Port);
        var sender = new EmailSender(settings, new StubHostEnvironment(), NullLogger<EmailSender>.Instance);
        var service = new AccountEmailService(sender, settings, NullLogger<AccountEmailService>.Instance);

        var user = new User { Username = "youssef", Email = "youssef.gharbi@company.com" };
        var result = await service.SendPasswordResetAsync(user, "RAW-TOKEN-123");

        Assert.True(result.Success, result.Error);
        await WaitForAsync(() => server.GetData().Length > 0);
        Assert.Contains("Subject: Reset your EmployeeManagement password", server.GetData());
        Assert.Contains("/reset-password?token=RAW-TOKEN-123", server.GetData());
        Assert.Contains("youssef.gharbi@company.com", server.GetLastRcptTo());
    }

    [Fact]
    public async Task AccountEmailService_SendsTheVerificationLinkOverSmtp()
    {
        using var server = new FakeSmtpServer();
        var settings = CreateSettings(server.Port);
        var sender = new EmailSender(settings, new StubHostEnvironment(), NullLogger<EmailSender>.Instance);
        var service = new AccountEmailService(sender, settings, NullLogger<AccountEmailService>.Instance);

        var user = new User { Username = "aicha", Email = "aicha.kefi@company.com" };
        var result = await service.SendEmailVerificationAsync(user, "VERIFY-TOKEN-456");

        Assert.True(result.Success, result.Error);
        await WaitForAsync(() => server.GetData().Length > 0);
        Assert.Contains("Subject: Verify your EmployeeManagement email address", server.GetData());
        Assert.Contains("/verify-email?token=VERIFY-TOKEN-456", server.GetData());
    }

    [Fact]
    public async Task AccountEmailService_FailsFastWithoutContactingTheRelay_WhenTheUserHasNoEmail()
    {
        using var server = new FakeSmtpServer();
        var settings = CreateSettings(server.Port);
        var sender = new EmailSender(settings, new StubHostEnvironment(), NullLogger<EmailSender>.Instance);
        var service = new AccountEmailService(sender, settings, NullLogger<AccountEmailService>.Instance);

        var result = await service.SendPasswordResetAsync(
            new User { Username = "admin", Email = null }, "TOKEN");

        Assert.False(result.Success);
        Assert.Contains("no email", result.Error);
        await Task.Delay(300);
        Assert.Equal(0, server.GetConnectionCount());
    }

    // ----------------------------------------------------------- helpers

    private static MailSettings CreateSettings(
        int port, string? username = null, string? password = null, int timeoutSeconds = 10) => new()
        {
            Mailer = "smtp",
            // Scheme null + non-standard port => SecureSocketOptions.Auto: the fake
            // relay never advertises STARTTLS, so the session stays in clear text.
            Scheme = null,
            Host = "127.0.0.1",
            Port = port,
            Username = username ?? string.Empty,
            Password = password ?? string.Empty,
            FromAddress = "no-reply@employee-management.local",
            FromName = "Employee Management",
            PublicWebUrl = "http://localhost:5281",
            OutboxDirectory = Path.Combine(Path.GetTempPath(), $"unused_outbox_{Guid.NewGuid():N}"),
            TimeoutSeconds = timeoutSeconds,
        };

    private static EmailSender CreateSender(
        int port, string? username = null, string? password = null, int timeoutSeconds = 10) =>
        new(CreateSettings(port, username, password, timeoutSeconds),
            new StubHostEnvironment(),
            NullLogger<EmailSender>.Instance);

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static async Task WaitForAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.ElapsedMilliseconds > timeoutMs)
            {
                throw new TimeoutException("The fake SMTP relay did not receive the expected data in time.");
            }
            await Task.Delay(50);
        }
    }

    private sealed class StubHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "EmployeeManagement.Tests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; }
            = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    /// <summary>
    /// Minimal SMTP relay: answers the greeting, EHLO, MAIL FROM, RCPT TO, DATA
    /// and QUIT, and records everything it receives. It never advertises STARTTLS,
    /// so a client using SecureSocketOptions.Auto stays in clear text.
    /// </summary>
    private sealed class FakeSmtpServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly List<TcpClient> _clients = new();
        private readonly object _gate = new();

        private string _lastMailFrom = string.Empty;
        private string _lastRcptTo = string.Empty;
        private string _data = string.Empty;
        private List<string> _commands = new();
        private int _connectionCount;

        public FakeSmtpServer(bool advertiseAuth = false)
        {
            AdvertiseAuth = advertiseAuth;
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(AcceptLoopAsync);
        }

        public int Port { get; }

        public bool AdvertiseAuth { get; }

        public string GetLastMailFrom() { lock (_gate) { return _lastMailFrom; } }

        public string GetLastRcptTo() { lock (_gate) { return _lastRcptTo; } }

        public string GetData() { lock (_gate) { return _data; } }

        public IReadOnlyList<string> GetCommands() { lock (_gate) { return _commands.ToArray(); } }

        public int GetConnectionCount() { lock (_gate) { return _connectionCount; } }

        private async Task AcceptLoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_cts.Token);
                }
                catch (OperationCanceledException) { break; }
                catch (SocketException) { break; }
                catch (ObjectDisposedException) { break; }

                lock (_gate)
                {
                    _clients.Add(client);
                    _connectionCount++;
                }
                _ = Task.Run(() => HandleClientAsync(client));
            }
        }

        private async Task HandleClientAsync(TcpClient client)
        {
            try
            {
                using (client)
                {
                    var stream = client.GetStream();
                    var reader = new StreamReader(stream, Encoding.ASCII);
                    var writer = new StreamWriter(stream, new UTF8Encoding(false))
                    {
                        AutoFlush = true,
                        NewLine = "\r\n",
                    };

                    await writer.WriteLineAsync("220 fake.local ESMTP FakeSmtp ready");

                    var inData = false;
                    var data = new StringBuilder();

                    string? line;
                    while ((line = await reader.ReadLineAsync()) != null)
                    {
                        if (inData)
                        {
                            if (line == ".")
                            {
                                inData = false;
                                lock (_gate) { _data = data.ToString(); }
                                await writer.WriteLineAsync("250 OK: queued as 12345");
                            }
                            else
                            {
                                // Dot-unstuffing per RFC 5321 §4.5.2.
                                if (line.StartsWith("..", StringComparison.Ordinal))
                                {
                                    line = line.Substring(1);
                                }
                                data.Append(line).Append("\r\n");
                            }
                            continue;
                        }

                        lock (_gate) { _commands.Add(line); }

                        var verb = line.Split(' ')[0].ToUpperInvariant();
                        switch (verb)
                        {
                            case "EHLO":
                            case "HELO":
                                await writer.WriteLineAsync("250-fake.local greets you");
                                if (AdvertiseAuth)
                                {
                                    await writer.WriteLineAsync("250-AUTH PLAIN LOGIN");
                                }
                                await writer.WriteLineAsync("250 8BITMIME");
                                break;
                            case "AUTH":
                                await writer.WriteLineAsync("235 2.7.0 Authentication successful");
                                break;
                            case "MAIL":
                                lock (_gate) { _lastMailFrom = line; }
                                await writer.WriteLineAsync("250 OK");
                                break;
                            case "RCPT":
                                lock (_gate) { _lastRcptTo = line; }
                                await writer.WriteLineAsync("250 OK");
                                break;
                            case "DATA":
                                inData = true;
                                await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");
                                break;
                            case "RSET":
                            case "NOOP":
                                await writer.WriteLineAsync("250 OK");
                                break;
                            case "QUIT":
                                await writer.WriteLineAsync("221 Bye");
                                return;
                            default:
                                await writer.WriteLineAsync("502 Command not implemented");
                                break;
                        }
                    }
                }
            }
            catch
            {
                // The client disconnected abruptly: nothing to do for a fake relay.
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            _listener.Stop();
            lock (_gate)
            {
                foreach (var client in _clients)
                {
                    try { client.Close(); } catch { /* best effort */ }
                }
            }
            _cts.Dispose();
        }
    }

    /// <summary>
    /// Accepts TCP connections but never answers: used to prove that the sender
    /// honours its delivery timeout instead of hanging forever.
    /// </summary>
    private sealed class SilentSmtpServer : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly List<TcpClient> _clients = new();

        public SilentSmtpServer()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(AcceptLoopAsync);
        }

        public int Port { get; }

        private async Task AcceptLoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_cts.Token);
                }
                catch
                {
                    break;
                }
                lock (_clients) { _clients.Add(client); }
                // Deliberately keep the connection open without ever sending the greeting.
                _ = Task.Run(async () =>
                {
                    try { await Task.Delay(Timeout.Infinite, _cts.Token); }
                    catch { /* shutting down */ }
                });
            }
        }

        public void Dispose()
        {
            _cts.Cancel();
            _listener.Stop();
            lock (_clients)
            {
                foreach (var client in _clients)
                {
                    try { client.Close(); } catch { /* best effort */ }
                }
            }
            _cts.Dispose();
        }
    }
}
