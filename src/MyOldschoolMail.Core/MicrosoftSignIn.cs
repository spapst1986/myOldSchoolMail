using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MyOldschoolMail.Core;

public sealed record MicrosoftLogin(string SignedInAs, string RefreshToken, string AccessToken, DateTimeOffset ValidUntil);

/// <summary>
/// Anmeldung bei Outlook.com, Hotmail und Live über den Browser (OAuth 2.0 mit PKCE). Das Passwort sieht nur Microsoft;
/// das Programm bekommt einen Schlüssel, den man in seinem Microsoft-Konto jederzeit widerrufen kann.
/// </summary>
/// <param name="clientId">Kennung der App-Registrierung bei Microsoft, siehe docs/microsoft-anmeldung.md. Sie ist kein Geheimnis.</param>
public sealed class MicrosoftSignIn(HttpClient http, string clientId, string authority = "https://login.microsoftonline.com/consumers/oauth2/v2.0")
{
    /// <summary>Hier die Kennung eintragen, sobald die App bei Microsoft registriert ist.</summary>
    public const string DefaultClientId = "";

    private const string Scope = "https://outlook.office.com/IMAP.AccessAsUser.All https://outlook.office.com/POP.AccessAsUser.All "
        + "https://outlook.office.com/SMTP.Send offline_access openid email profile";

    public bool IsConfigured => Guid.TryParse(clientId, out _);

    /// <param name="openBrowser">Öffnet die Anmeldeseite im Browser des Benutzers.</param>
    public async Task<MicrosoftLogin> SignInAsync(string address, Action<Uri> openBrowser, CancellationToken ct)
    {
        var verifier = RandomText();
        var state = RandomText();
        using var listener = Listen(out var redirect);
        openBrowser(new Uri($"{authority}/authorize?" + Query(new()
        {
            ["client_id"] = clientId,
            ["response_type"] = "code",
            ["response_mode"] = "query",
            ["redirect_uri"] = redirect,
            ["scope"] = Scope,
            ["state"] = state,
            ["code_challenge"] = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))),
            ["code_challenge_method"] = "S256",
            ["login_hint"] = address,
        })));
        var code = await WaitForCodeAsync(listener, state, ct);
        return await RequestAsync(new()
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirect,
            ["code_verifier"] = verifier,
        }, address, null, ct);
    }

    /// <summary>Holt einen neuen, etwa eine Stunde gültigen Zugang. Microsoft kann dabei auch den Schlüssel erneuern.</summary>
    public Task<MicrosoftLogin> RenewAsync(string address, string refreshToken, CancellationToken ct = default) => RequestAsync(new()
    {
        ["grant_type"] = "refresh_token",
        ["refresh_token"] = refreshToken,
    }, address, refreshToken, ct);

    private async Task<MicrosoftLogin> RequestAsync(Dictionary<string, string> form, string address, string? oldRefreshToken, CancellationToken ct)
    {
        form["client_id"] = clientId;
        form["scope"] = Scope;
        try
        {
            using var response = await http.PostAsync($"{authority}/token", new FormUrlEncodedContent(form), ct);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var root = json.RootElement;
            if (!response.IsSuccessStatusCode)
                throw Text(root, "error") is "invalid_grant" or "interaction_required" or "consent_required" or "login_required"
                    ? new MailProblem(ProblemKind.Password, Texts.Get("Err_MicrosoftAgain", address))
                    : new MailProblem(ProblemKind.Server, Texts.Get("Err_Server", Text(root, "error_description") ?? Text(root, "error") ?? response.StatusCode.ToString()));
            var refresh = Text(root, "refresh_token") ?? oldRefreshToken;
            if (Text(root, "access_token") is not { } access || refresh == null)
                throw new MailProblem(ProblemKind.Server, Texts.Get("Err_Server", "access_token"));
            var seconds = root.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 600;
            return new(SignedInAs(Text(root, "id_token")) ?? address, refresh, access, DateTimeOffset.Now.AddSeconds(seconds));
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new MailProblem(ProblemKind.NoConnection, Texts.Get("Err_NoConnection"), ex);
        }
    }

    // ---- Rückweg aus dem Browser ----

    private static HttpListener Listen(out string redirect)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            redirect = $"http://localhost:{port}";
            var listener = new HttpListener { Prefixes = { redirect + "/" } };
            try
            {
                listener.Start();
                return listener;
            }
            catch (HttpListenerException) when (attempt < 5)
            {
                // Der Port wurde inzwischen von einem anderen Programm belegt.
            }
        }
    }

    private static async Task<string> WaitForCodeAsync(HttpListener listener, string state, CancellationToken ct)
    {
        while (true)
        {
            var context = await listener.GetContextAsync().WaitAsync(ct);
            var query = context.Request.QueryString;
            // Nur die Antwort auf genau diese Anmeldung zählt; anderes, etwa das Seitensymbol, wird übergangen.
            if (query["state"] != state)
            {
                context.Response.StatusCode = 404;
                context.Response.Close();
                continue;
            }
            var code = query["code"];
            await AnswerAsync(context.Response, Texts.Get(code != null ? "Browser_Done" : "Browser_Failed"));
            return code ?? throw new MailProblem(ProblemKind.Password, query["error"] == "access_denied"
                ? Texts.Get("Err_MicrosoftDenied")
                : Texts.Get("Err_Server", query["error_description"] ?? query["error"] ?? ""));
        }
    }

    private static async Task AnswerAsync(HttpListenerResponse response, string text)
    {
        var page = Encoding.UTF8.GetBytes($"""
            <!DOCTYPE html><html lang="{Texts.Language}"><head><meta charset="utf-8"><title>{Texts.Get("AppName")}</title></head>
            <body style="font:28px/1.5 'Segoe UI',Arial,sans-serif;color:#14171A;max-width:700px;margin:80px auto;padding:0 24px">{WebUtility.HtmlEncode(text)}</body></html>
            """);
        response.ContentType = "text/html; charset=utf-8";
        response.ContentLength64 = page.Length;
        try
        {
            await response.OutputStream.WriteAsync(page);
            response.Close();
        }
        catch (Exception ex) when (ex is HttpListenerException or IOException)
        {
            // Browser schon geschlossen; die Anmeldung selbst ist trotzdem angekommen.
        }
    }

    // ---- Hilfen ----

    /// <summary>Liest den Kontonamen aus dem Ausweis. Er kommt direkt vom Token-Server über TLS und dient nur zum Vergleich.</summary>
    private static string? SignedInAs(string? idToken)
    {
        if (idToken?.Split('.') is not [_, var payload, _])
            return null;
        try
        {
            var base64 = payload.Replace('-', '+').Replace('_', '/');
            using var json = JsonDocument.Parse(Convert.FromBase64String(base64.PadRight((base64.Length + 3) / 4 * 4, '=')));
            return Text(json.RootElement, "preferred_username") ?? Text(json.RootElement, "email");
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;

    private static string RandomText() => Base64Url(RandomNumberGenerator.GetBytes(32));

    private static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Query(Dictionary<string, string> values) =>
        string.Join('&', values.Select(v => $"{v.Key}={Uri.EscapeDataString(v.Value)}"));
}
