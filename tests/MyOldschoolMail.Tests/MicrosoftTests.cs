using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.Tests;

/// <summary>Prüft die Anmeldung gegen einen nachgestellten Microsoft-Server, nicht gegen den echten.</summary>
public class MicrosoftTests
{
    private const string ClientId = "11111111-2222-3333-4444-555555555555";

    private sealed class TokenServer(HttpStatusCode status, object answer) : HttpMessageHandler
    {
        public List<Dictionary<string, string>> Requests { get; } = [];
        public string? Url { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Url = request.RequestUri!.AbsoluteUri;
            Requests.Add(Parse(await request.Content!.ReadAsStringAsync(ct)));
            return new(status) { Content = new StringContent(JsonSerializer.Serialize(answer)) };
        }
    }

    private static Dictionary<string, string> Parse(string query)
    {
        var q = HttpUtility.ParseQueryString(query);
        return q.AllKeys.ToDictionary(k => k!, k => q[k]!);
    }

    private static string Url64(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static object Login(string who, string refresh = "R1") => new
    {
        access_token = "A1",
        refresh_token = refresh,
        expires_in = 3600,
        id_token = $"x.{Url64(Encoding.UTF8.GetBytes($$"""{"preferred_username":"{{who}}"}"""))}.y",
    };

    private static MicrosoftSignIn SignIn(TokenServer server) => new(new HttpClient(server), ClientId);

    [Fact]
    public async Task Browser_sign_in_exchanges_the_code_with_a_matching_proof()
    {
        var server = new TokenServer(HttpStatusCode.OK, Login("hans@outlook.at"));
        Dictionary<string, string> asked = [];
        var page = Task.FromResult("");
        var login = await SignIn(server).SignInAsync("hans@outlook.at", uri =>
        {
            asked = Parse(uri.Query);
            page = Task.Run(async () =>
            {
                using var browser = new HttpClient();
                // Fremde Anfragen dürfen die Anmeldung weder beenden noch einen Code unterschieben.
                Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync($"{asked["redirect_uri"]}/?code=FALSCH&state=anders")).StatusCode);
                Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync($"{asked["redirect_uri"]}/favicon.ico")).StatusCode);
                return await browser.GetStringAsync($"{asked["redirect_uri"]}/?code=C1&state={asked["state"]}");
            });
        }, new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token);

        Assert.Contains(Texts.Get("AppName"), await page);
        Assert.Equal(("hans@outlook.at", "R1", "A1"), (login.SignedInAs, login.RefreshToken, login.AccessToken));
        Assert.InRange(login.ValidUntil, DateTimeOffset.Now.AddMinutes(58), DateTimeOffset.Now.AddMinutes(61));
        var sent = Assert.Single(server.Requests);
        Assert.Equal("https://login.microsoftonline.com/consumers/oauth2/v2.0/token", server.Url);
        Assert.Equal("C1", sent["code"]);
        Assert.Equal(asked["redirect_uri"], sent["redirect_uri"]);
        Assert.Equal("S256", asked["code_challenge_method"]);
        Assert.Equal(asked["code_challenge"], Url64(SHA256.HashData(Encoding.ASCII.GetBytes(sent["code_verifier"]))));
        Assert.Contains("https://outlook.office.com/IMAP.AccessAsUser.All", asked["scope"]);
        Assert.DoesNotContain("client_secret", sent.Keys);
    }

    [Fact]
    public async Task Refusing_in_the_browser_is_reported_and_no_token_is_requested()
    {
        var server = new TokenServer(HttpStatusCode.OK, Login("hans@outlook.at"));
        var problem = await Assert.ThrowsAsync<MailProblem>(() => SignIn(server).SignInAsync("hans@outlook.at", uri =>
        {
            var asked = Parse(uri.Query);
            _ = new HttpClient().GetAsync($"{asked["redirect_uri"]}/?error=access_denied&state={asked["state"]}");
        }, default));
        Assert.Equal(Texts.Get("Err_MicrosoftDenied"), problem.Message);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task Waiting_for_the_browser_can_be_cancelled()
    {
        using var stop = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SignIn(new(HttpStatusCode.OK, Login("x"))).SignInAsync("hans@outlook.at", _ => stop.Cancel(), stop.Token));
    }

    [Fact]
    public async Task Renewing_takes_over_a_new_key_and_keeps_the_old_one_otherwise()
    {
        var rotated = await SignIn(new(HttpStatusCode.OK, Login("hans@outlook.at", "R2"))).RenewAsync("hans@outlook.at", "R1");
        Assert.Equal("R2", rotated.RefreshToken);
        var kept = await SignIn(new(HttpStatusCode.OK, new { access_token = "A2" })).RenewAsync("hans@outlook.at", "R1");
        Assert.Equal(("R1", "A2", "hans@outlook.at"), (kept.RefreshToken, kept.AccessToken, kept.SignedInAs));
    }

    [Theory]
    [InlineData("invalid_grant", ProblemKind.Password)]
    [InlineData("invalid_client", ProblemKind.Server)]
    public async Task Refused_key_asks_for_a_new_sign_in(string error, ProblemKind expected)
    {
        var problem = await Assert.ThrowsAsync<MailProblem>(() =>
            SignIn(new(HttpStatusCode.BadRequest, new { error })).RenewAsync("hans@outlook.at", "R1"));
        Assert.Equal(expected, problem.Kind);
    }

    [Fact]
    public void Without_registration_it_is_not_configured()
    {
        Assert.False(new MicrosoftSignIn(new(), "").IsConfigured);
        Assert.True(new MicrosoftSignIn(new(), ClientId).IsConfigured);
    }

    [Theory]
    [InlineData("hans@outlook.com")]
    [InlineData("hans@hotmail.de")]
    [InlineData("hans@live.at")]
    [InlineData("hans@msn.com")]
    public void Microsoft_addresses_use_the_browser(string address)
    {
        var account = Providers.FindKnown(address)!.Apply(Mails.Account("x") with { Address = address }, IncomingKind.Imap);
        Assert.Equal(SignInKind.Microsoft, account.SignIn);
        Assert.Equal(new("outlook.office365.com", 993, Encryption.Ssl), account.Incoming);
        Assert.Equal(new("smtp-mail.outlook.com", 587, Encryption.StartTls), account.Outgoing);
        Assert.Equal(address, account.UserName);
    }

    [Theory]
    [InlineData("a@gmail.com", "Guide_Gmail", "abcdefghijklmnop")]
    [InlineData("a@icloud.com", "Guide_Apple", "abcd efgh ijkl mnop")]
    [InlineData("a@yahoo.de", "Guide_Yahoo", "abcd efgh ijkl mnop")]
    [InlineData("a@beispiel.at", null, "abcd efgh ijkl mnop")]
    public void App_password_providers_are_explained(string address, string? guide, string cleaned)
    {
        Assert.Equal(guide, Providers.FindGuide(address)?.TextKey);
        Assert.Equal(cleaned, Providers.CleanPassword(address, "abcd efgh ijkl mnop"));
    }

    [Theory]
    [InlineData("NO AUTHENTICATE failed.")]
    [InlineData("OK done")]
    public async Task A_mailbox_that_refuses_a_fresh_token_has_its_access_switched_off(string answer)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var token = "";
        _ = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var reader = new StreamReader(client.GetStream());
            async Task Say(string s) => await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes(s + "\r\n"));
            await Say("* OK [CAPABILITY IMAP4rev1 AUTH=PLAIN AUTH=XOAUTH2 SASL-IR] test");
            while (await reader.ReadLineAsync() is { } line)
            {
                var parts = line.Split(' ');
                if (parts[1] == "AUTHENTICATE")
                {
                    token = $"{parts[2]} {Encoding.UTF8.GetString(Convert.FromBase64String(parts[3]))}";
                    await Say($"{parts[0]} {answer}");
                }
                else
                {
                    // So antwortet Outlook.com, wenn der Zugriff für E-Mail-Programme im Postfach ausgeschaltet ist.
                    await Say($"{parts[0]} BAD User is authenticated but not connected.");
                }
            }
        });
        var account = Mails.Account("hans@outlook.at") with
        {
            Address = "hans@outlook.at",
            SignIn = SignInKind.Microsoft,
            Incoming = new("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, Encryption.None),
        };
        var problem = await Assert.ThrowsAsync<MailProblem>(() => MailSync.TestAsync(account, "A1"));
        Assert.Equal("XOAUTH2 user=hans@outlook.at\u0001auth=Bearer A1\u0001\u0001", token);
        Assert.Equal(ProblemKind.AccessOff, problem.Kind);
    }
}
