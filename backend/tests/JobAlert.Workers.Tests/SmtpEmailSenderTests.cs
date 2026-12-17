using System.Net;
using System.Net.Sockets;
using JobAlert.Core.Email;
using JobAlert.Infrastructure.Email;
using Microsoft.Extensions.Options;

namespace JobAlert.Workers.Tests;

/// <summary>
/// Sends to a small mail server in the test. Once the server has accepted an email, nothing that goes wrong while
/// hanging up may make it look unsent, because it would be sent again.
/// </summary>
public class SmtpEmailSenderTests
{
    private enum OnQuit { Answer, HangUp, StaySilent }

    /// <summary>Accepts one email and then does what the test says at QUIT. Returns how many emails it accepted.</summary>
    private static async Task<int> ServeAsync(TcpListener listener, OnQuit onQuit, Action? accepted = null)
    {
        using var client = await listener.AcceptTcpClientAsync();
        using var reader = new StreamReader(client.GetStream());
        await using var writer = new StreamWriter(client.GetStream()) { NewLine = "\r\n", AutoFlush = true };
        var emails = 0;
        await writer.WriteLineAsync("220 test");
        while (await reader.ReadLineAsync() is { } line)
        {
            if (line.StartsWith("EHLO")) await writer.WriteLineAsync("250-test\r\n250 AUTH PLAIN");
            else if (line.StartsWith("AUTH")) await writer.WriteLineAsync("235 ok");
            else if (line == "DATA")
            {
                await writer.WriteLineAsync("354 go");
                while (await reader.ReadLineAsync() is { } text && text != ".") { }
                emails++;
                await writer.WriteLineAsync("250 accepted");
                accepted?.Invoke();
            }
            else if (line == "QUIT")
            {
                if (onQuit == OnQuit.Answer) await writer.WriteLineAsync("221 bye");
                if (onQuit == OnQuit.StaySilent) await Task.Delay(TimeSpan.FromSeconds(4));
                if (onQuit == OnQuit.HangUp) client.Client.Close(0); // a reset, not a polite end
                break;
            }
            else await writer.WriteLineAsync("250 ok");
        }
        return emails;
    }

    private static async Task<(SendResult Result, int Accepted)> SendAsync(OnQuit onQuit, CancellationTokenSource? stopOnAccept = null)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var server = ServeAsync(listener, onQuit, stopOnAccept is null ? null : stopOnAccept.Cancel);
            var sender = new SmtpEmailSender(Options.Create(new EmailOptions
            {
                FromAddress = "alerts@example.com",
                Smtp = new SmtpOptions
                {
                    Host = "127.0.0.1", Port = ((IPEndPoint)listener.LocalEndpoint).Port, SecureSocketOptions = "None",
                    Username = "user", Password = "password", TimeoutSec = 2,
                },
            }));
            var result = await sender.SendAsync(
                new OutgoingEmail("asha@example.com", "Asha", "Subject", "<p>Hi</p>", "Hi", "id@example.com", null), stopOnAccept?.Token ?? default);
            return (result, await server);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task An_accepted_email_stays_accepted_however_the_connection_ends(int onQuit)
    {
        var (result, accepted) = await SendAsync((OnQuit)onQuit);

        Assert.Equal((SendOutcome.Accepted, 1), (result.Outcome, accepted));
    }

    [Fact]
    public async Task An_accepted_email_stays_accepted_when_the_app_stops_at_that_moment()
    {
        using var stop = new CancellationTokenSource();

        var (result, accepted) = await SendAsync(OnQuit.StaySilent, stop);

        Assert.Equal((SendOutcome.Accepted, 1), (result.Outcome, accepted));
    }
}
