using System.Net;
using System.Net.Sockets;
using System.Text;
using FoxOffice.Core;
using Xunit;

namespace FoxOffice.Tests;

public sealed class MailSenderTests
{
    [Fact]
    public async Task SmtpSendsAuthenticatedMessageAndAttachment()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); int port = ((IPEndPoint)listener.LocalEndpoint).Port; var commands = new List<string>(); var data = new StringBuilder(); var server = Task.Run(async () => { using var client = await listener.AcceptTcpClientAsync(); using var stream = client.GetStream(); using var reader = new StreamReader(stream, Encoding.ASCII, false, 4096, true); using var writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, true) { AutoFlush = true, NewLine = "\r\n" }; await writer.WriteLineAsync("250 localhost".Replace("250", "220")); bool inData = false; while (true) { string? line = await reader.ReadLineAsync(); if (line is null) break; if (inData) { if (line == ".") { inData = false; await writer.WriteLineAsync("250 queued"); } else data.AppendLine(line); continue; } commands.Add(line); string command = line.Split(' ')[0].ToUpperInvariant(); if (command is "EHLO" or "HELO") { await writer.WriteLineAsync("250-localhost"); await writer.WriteLineAsync("250-AUTH PLAIN LOGIN"); await writer.WriteLineAsync("250 SIZE 10000000"); } else if (command == "AUTH") { if (line.Equals("AUTH LOGIN", StringComparison.OrdinalIgnoreCase)) { await writer.WriteLineAsync("334 VXNlcm5hbWU6"); await reader.ReadLineAsync(); await writer.WriteLineAsync("334 UGFzc3dvcmQ6"); await reader.ReadLineAsync(); } await writer.WriteLineAsync("235 authenticated"); } else if (command is "MAIL" or "RCPT") await writer.WriteLineAsync("250 ok"); else if (command == "DATA") { inData = true; await writer.WriteLineAsync("354 send data"); } else if (command == "QUIT") { await writer.WriteLineAsync("221 bye"); break; } else await writer.WriteLineAsync("250 ok"); } });
        string root = Path.Combine(Path.GetTempPath(), "foxmail-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root); string attachment = Path.Combine(root, "hello.txt"); File.WriteAllText(attachment, "attachment-body"); try { var settings = new SmtpSettings("127.0.0.1", port, "none", "user@example.com", "sender@example.com", 30, true); var draft = new EmailDraft("receiver@example.com", "", "", "Test message", "Hello body", [attachment]); var result = await MailSender.SendAsync(settings, draft, "secret"); Assert.Equal(1, result.Accepted); Assert.Empty(result.RejectedRecipients); await server.WaitAsync(TimeSpan.FromSeconds(10)); Assert.Contains(commands, c => c.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase)); Assert.Contains(commands, c => c.StartsWith("MAIL FROM", StringComparison.OrdinalIgnoreCase)); Assert.Contains(commands, c => c.StartsWith("RCPT TO", StringComparison.OrdinalIgnoreCase)); string message = data.ToString(); Assert.Contains("Subject: Test message", message); Assert.Contains("hello.txt", message); Assert.Contains("Hello body", message); } finally { listener.Stop(); try { await server.WaitAsync(TimeSpan.FromSeconds(2)); } catch { } Directory.Delete(root, true); }
    }
    [Fact]
    public async Task PlaintextCannotBeUsedForRemoteHostAndSettingsDoNotPersistTestOverride()
    {
        var settings = new SmtpSettings("example.com", 25, "none", "", "sender@example.com", 30, true); await Assert.ThrowsAsync<ArgumentException>(() => MailSender.SendAsync(settings, new EmailDraft("to@example.com", "", "", "s", "b", []), "")); string path = Path.Combine(Path.GetTempPath(), "foxmail-settings-" + Guid.NewGuid().ToString("N") + ".json"); try { SmtpSettingsStore.Save(path, settings); string json = File.ReadAllText(path); Assert.DoesNotContain("secret", json); Assert.False(SmtpSettingsStore.Load(path).AllowLocalPlaintext); } finally { if (File.Exists(path)) File.Delete(path); }
    }
}
