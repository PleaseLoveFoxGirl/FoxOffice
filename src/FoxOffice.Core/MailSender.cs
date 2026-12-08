using System.Net;
using System.Text.Json;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace FoxOffice.Core;

public sealed record SmtpSettings(string Host, int Port, string Security, string Username, string From, int TimeoutSeconds = 60, bool AllowLocalPlaintext = false);
public sealed record EmailDraft(string To, string Cc, string Bcc, string Subject, string TextBody, IReadOnlyList<string> Attachments);
public sealed record MailSendResult(int Accepted, IReadOnlyList<string> RejectedRecipients);

public static class MailSender
{
    public static async Task<MailSendResult> SendAsync(SmtpSettings settings, EmailDraft draft, string password, CancellationToken cancellationToken = default)
    {
        Validate(settings, draft); var message = new MimeMessage(); message.From.Add(MailboxAddress.Parse(settings.From)); AddAddresses(message.To, draft.To); AddAddresses(message.Cc, draft.Cc); AddAddresses(message.Bcc, draft.Bcc); if (message.To.Count + message.Cc.Count + message.Bcc.Count is 0 or > 100) throw new ArgumentException("Email requires 1–100 recipients."); message.Subject = draft.Subject;
        var builder = new BodyBuilder { TextBody = draft.TextBody }; foreach (string path in draft.Attachments) builder.Attachments.Add(path); message.Body = builder.ToMessageBody();
        using var client = new SmtpClient { Timeout = checked(settings.TimeoutSeconds * 1000) }; var security = settings.Security.ToLowerInvariant() switch { "ssl" => SecureSocketOptions.SslOnConnect, "starttls" => SecureSocketOptions.StartTls, "starttlswhenavailable" => SecureSocketOptions.StartTlsWhenAvailable, "none" when settings.AllowLocalPlaintext && IsLoopback(settings.Host) => SecureSocketOptions.None, "auto" => SecureSocketOptions.Auto, _ => throw new ArgumentException("Plaintext SMTP is restricted to explicit loopback testing.") };
        await client.ConnectAsync(settings.Host, settings.Port, security, cancellationToken).ConfigureAwait(false); if (!string.IsNullOrWhiteSpace(settings.Username)) await client.AuthenticateAsync(settings.Username, password, cancellationToken).ConfigureAwait(false); var result = await client.SendAsync(message, cancellationToken).ConfigureAwait(false); await client.DisconnectAsync(true, cancellationToken).ConfigureAwait(false); return new MailSendResult(result.AcceptedRecipients.Count, result.RejectedRecipients.Select(address => address.ToString()).ToArray());
    }
    private static void AddAddresses(InternetAddressList target, string text) { if (string.IsNullOrWhiteSpace(text)) return; var parsed = InternetAddressList.Parse(text); if (parsed.Count == 0 || parsed.Any(address => address is not MailboxAddress)) throw new ArgumentException("Only mailbox recipients are supported."); target.AddRange(parsed); }
    private static void Validate(SmtpSettings settings, EmailDraft draft)
    {
        if (string.IsNullOrWhiteSpace(settings.Host) || settings.Host.Any(char.IsWhiteSpace) || settings.Port is < 1 or > 65535 || settings.TimeoutSeconds is < 5 or > 300) throw new ArgumentException("Invalid SMTP endpoint or timeout."); if (settings.Username.Length > 320 || settings.From.Length > 320 || draft.Subject.Length > 998 || draft.TextBody.Length > 10_000_000) throw new ArgumentException("Email field exceeds its limit."); _ = MailboxAddress.Parse(settings.From); if (draft.Attachments.Count > 20) throw new ArgumentException("At most 20 attachments are allowed."); long total = 0; foreach (string path in draft.Attachments) { var file = new FileInfo(path); if (!file.Exists || file.Length > 64 * 1024 * 1024) throw new IOException("Attachment missing or exceeds 64 MiB."); total = checked(total + file.Length); } if (total > 128 * 1024 * 1024) throw new IOException("Attachments exceed the 128 MiB total limit.");
    }
    private static bool IsLoopback(string host) => IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address);
}

public static class SmtpSettingsStore
{
    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FoxOffice", "mail-settings.json");
    public static SmtpSettings Load(string path) { if (!File.Exists(path)) return new SmtpSettings("", 587, "starttls", "", ""); var settings = JsonSerializer.Deserialize<SmtpSettings>(AtomicFiles.ReadAllText(path, 1024 * 1024)) ?? throw new InvalidDataException("Invalid mail settings."); if (settings.AllowLocalPlaintext) settings = settings with { AllowLocalPlaintext = false }; return settings; }
    public static void Save(string path, SmtpSettings settings) { var safe = settings with { AllowLocalPlaintext = false }; AtomicFiles.WriteAllText(path, JsonSerializer.Serialize(safe, new JsonSerializerOptions { WriteIndented = true }), false, true); }
}
