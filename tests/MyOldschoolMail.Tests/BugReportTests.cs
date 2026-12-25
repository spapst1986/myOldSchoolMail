using System.Web;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.Tests;

public sealed class BugReportTests
{
    [Fact]
    public void Url_opens_a_filled_form_and_asks_for_the_screenshot()
    {
        var url = BugReport.Url("Drucken geht nicht & hängt\nseit gestern", "myOldSchoolMail 1.0", hasScreenshot: true);
        Assert.StartsWith(BugReport.Repository + "/issues/new?", url.AbsoluteUri);
        var query = HttpUtility.ParseQueryString(url.Query);
        Assert.Equal("Drucken geht nicht & hängt", query["title"]);
        Assert.Contains("seit gestern", query["body"]);
        Assert.Contains("myOldSchoolMail 1.0", query["body"]);
        Assert.Contains(Texts.Get("Report_PasteHere"), query["body"]);
        Assert.DoesNotContain(Texts.Get("Report_PasteHere"), HttpUtility.ParseQueryString(BugReport.Url("x", "y", false).Query)["body"]);
    }

    [Fact]
    public void Long_reports_are_shortened_to_what_github_accepts()
    {
        var url = BugReport.Url(string.Concat(Enumerable.Repeat("Ärger 😀 ", 2000)), new string('ü', 5000), false);
        Assert.True(url.AbsoluteUri.Length <= 6000);
        Assert.StartsWith("Ärger 😀", HttpUtility.ParseQueryString(url.Query)["body"]);
    }

    [Fact]
    public void Personal_details_are_removed()
    {
        var text = BugReport.Redact(@"Passwort für hans.berger@beispiel.at falsch in C:\Users\Hans Berger\AppData\x.db (<maria@beispiel.at>)");
        Assert.Equal(@"Passwort für ***@*** falsch in C:\Users\***\AppData\x.db (<***@***>)", text);
    }

    [Fact]
    public void Only_the_last_error_is_used()
    {
        var log = Path.GetTempFileName();
        File.WriteAllText(log, "2026-12-24 alt\n\n2026-12-25 neu von x@beispiel.at\n   at Foo\n\n");
        Assert.Equal("2026-12-25 neu von ***@***\n   at Foo", BugReport.LastError(log));
        File.Delete(log);
        Assert.Null(BugReport.LastError(log));
    }
}
