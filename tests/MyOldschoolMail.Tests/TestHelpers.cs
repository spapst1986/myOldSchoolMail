using System.Net;
using System.Net.Sockets;
using System.Text;
using MailKit;
using MailKit.Net.Imap;
using MimeKit;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.Tests;

/// <summary>Läuft nur, wenn der Test-Mailserver gestartet ist (tools/testserver.sh).</summary>
public sealed class ServerFactAttribute : FactAttribute
{
    public ServerFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("MOSM_TEST_SERVER") != "1")
            Skip = "Test-Mailserver nicht gestartet, siehe tools/testserver.sh";
    }
}

public sealed class TempStore : IDisposable
{
    public string Folder { get; } = Directory.CreateTempSubdirectory("mosm-test-").FullName;
    public MailStore Store { get; set; }

    public TempStore() => Store = new MailStore(Path.Combine(Folder, "mail.db"));

    public void Dispose()
    {
        Store.ReleaseFile();
        Directory.Delete(Folder, true);
    }
}

public static class Mails
{
    public static byte[] Raw(string subject, string text = "Hallo", string? id = null, string from = "Maria Huber <maria@beispiel.at>")
    {
        var m = new MimeMessage();
        m.From.Add(MailboxAddress.Parse(from));
        m.To.Add(MailboxAddress.Parse("Hans <hans@test.at>"));
        m.Subject = subject;
        m.Date = DateTimeOffset.Now;
        m.MessageId = id ?? $"{Guid.NewGuid():N}@beispiel.at";
        m.Body = new TextPart("plain") { Text = text };
        return Bytes(m);
    }

    public static byte[] Bytes(MimeMessage m)
    {
        var ms = new MemoryStream();
        m.WriteTo(ms);
        return ms.ToArray();
    }

    public static MimeMessage Parse(byte[] raw) => MimeMessage.Load(new MemoryStream(raw));

    public static Account Account(string user, IncomingKind kind = IncomingKind.Imap, int smtpPort = 1) => new()
    {
        DisplayName = "Hans",
        Address = "hans@test.at",
        UserName = user,
        Kind = kind,
        Incoming = new("127.0.0.1", kind == IncomingKind.Imap ? 10143 : 10110, Encryption.None),
        Outgoing = new("127.0.0.1", smtpPort, Encryption.None),
        SyncMonths = 0,
    };
}

/// <summary>Direkter Blick auf den Server, so wie ihn ein zweites Gerät hätte.</summary>
public sealed class OtherDevice : IAsyncDisposable
{
    private readonly ImapClient _client = new();
    private string _user = "";

    public static async Task<OtherDevice> ConnectAsync(string user)
    {
        var d = new OtherDevice { _user = user };
        await d._client.ConnectAsync("127.0.0.1", 10143, MailKit.Security.SecureSocketOptions.None);
        await d._client.AuthenticateAsync(user, "geheim");
        return d;
    }

    public async Task<IMailFolder> OpenAsync(string name)
    {
        var folder = await _client.GetFolderAsync(name);
        if (folder.IsOpen)
            await folder.CloseAsync(false);
        await folder.OpenAsync(FolderAccess.ReadWrite);
        return folder;
    }

    /// <summary>Von Hand, weil MailKit übergeordnete Ordner immer mit anlegt.</summary>
    /// <param name="path">Nur ASCII, Ebenen mit Punkt getrennt.</param>
    public async Task CreateAsync(string path)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, 10143);
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream);
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"a LOGIN {_user} geheim\r\nb CREATE {path}\r\n"));
        while (await reader.ReadLineAsync() is { } line)
            if (line.StartsWith("b "))
            {
                Xunit.Assert.StartsWith("b OK", line);
                return;
            }
    }

    public async Task DeleteAsync(string path)
    {
        var folder = await _client.GetFolderAsync(path);
        if (folder.IsOpen)
            await folder.CloseAsync(false);
        await folder.DeleteAsync();
    }

    public async Task DeliverAsync(byte[] raw, string folder = "INBOX") =>
        await (await _client.GetFolderAsync(folder)).AppendAsync(Mails.Parse(raw), MessageFlags.None);

    public async Task<List<string>> SubjectsAsync(string folder)
    {
        var f = await OpenAsync(folder);
        return [.. (await f.FetchAsync(0, -1, MessageSummaryItems.Envelope)).Select(s => s.Envelope!.Subject!)];
    }

    public async ValueTask DisposeAsync()
    {
        await _client.DisconnectAsync(true);
        _client.Dispose();
    }
}

/// <summary>Kleinster SMTP-Server, der E-Mails nur entgegennimmt.</summary>
public sealed class SmtpSink : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    public List<string> Messages { get; } = [];
    public List<string> Recipients { get; } = [];
    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>Trennt nach der Annahme sofort die Verbindung.</summary>
    public bool DropAfterData { get; init; }

    public SmtpSink()
    {
        _listener.Start();
        _ = Task.Run(async () =>
        {
            while (true)
                await HandleAsync(await _listener.AcceptTcpClientAsync());
        });
    }

    private async Task HandleAsync(TcpClient client)
    {
        using var _ = client;
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        async Task Say(string s) => await stream.WriteAsync(Encoding.ASCII.GetBytes(s + "\r\n"));
        await Say("220 test");
        while (await reader.ReadLineAsync() is { } line)
        {
            if (line.StartsWith("RCPT"))
            {
                if (line.Contains("gibtsnicht"))
                {
                    await Say("550 unknown user");
                    continue;
                }
                Recipients.Add(line);
            }
            if (line == "DATA")
            {
                await Say("354 go");
                var text = new StringBuilder();
                while (await reader.ReadLineAsync() is { } l && l != ".")
                    text.AppendLine(l.StartsWith("..") ? l[1..] : l);
                Messages.Add(text.ToString());
                await Say("250 ok");
                if (DropAfterData)
                    return;
                continue;
            }
            await Say(line == "QUIT" ? "221 bye" : "250 ok");
        }
    }

    public void Dispose() => _listener.Stop();
}
