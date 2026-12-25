using System.Net.Sockets;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Net.Pop3;
using MailKit.Net.Smtp;
using MailKit.Security;

namespace MyOldschoolMail.Core;

public enum ProblemKind { Password, NoConnection, Certificate, Recipient, TooLarge, NotSupported, Server, AccessOff }

/// <summary>Ein Fehler mit einem Text, den man ohne Technikwissen versteht.</summary>
public sealed class MailProblem(ProblemKind kind, string message, Exception? inner = null) : Exception(message, inner)
{
    public ProblemKind Kind { get; } = kind;

    public static MailProblem From(Exception ex, Account account)
    {
        switch (ex)
        {
            case MailProblem p:
                return p;
            case AuthenticationException:
                if (account.SignIn == SignInKind.Microsoft)
                    return new(ProblemKind.AccessOff, Texts.Get("Err_MicrosoftAccessOff"), ex);
                var guide = Providers.FindGuide(account.Address);
                return new(ProblemKind.Password, Texts.Get("Err_Password", account.Address) + (guide == null ? "" : "\n\n" + Texts.Get(guide.TextKey)), ex);
            // So antwortet Outlook.com, wenn die Anmeldung stimmt, IMAP im Postfach aber ausgeschaltet ist.
            case ImapCommandException when account.SignIn == SignInKind.Microsoft
                && (ex.Message + (ex as ImapCommandException)?.ResponseText).Contains("not connected", StringComparison.OrdinalIgnoreCase):
                return new(ProblemKind.AccessOff, Texts.Get("Err_MicrosoftAccessOff"), ex);
            case SslHandshakeException:
                return new(ProblemKind.Certificate, Texts.Get("Err_Certificate"), ex);
            case SmtpCommandException { ErrorCode: SmtpErrorCode.RecipientNotAccepted } s:
                return new(ProblemKind.Recipient, Texts.Get("Err_Recipient", s.Mailbox?.Address ?? ""), ex);
            case SmtpCommandException { StatusCode: SmtpStatusCode.ExceededStorageAllocation }:
                return new(ProblemKind.TooLarge, Texts.Get("Err_TooLarge"), ex);
            case SocketException or IOException or TimeoutException or OperationCanceledException or ServiceNotConnectedException:
                return new(ProblemKind.NoConnection, Texts.Get("Err_NoConnection"), ex);
            case ImapCommandException or ImapProtocolException or Pop3CommandException or Pop3ProtocolException
                or SmtpCommandException or SmtpProtocolException or NotSupportedException:
                return new(ProblemKind.Server, Texts.Get("Err_Server", ex.Message), ex);
            default:
                return new(ProblemKind.Server, Texts.Get("Err_Server", ex.Message), ex);
        }
    }
}
