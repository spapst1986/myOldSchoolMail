using System.Text.RegularExpressions;
using System.Xml.Linq;
using MyOldschoolMail.Core;

namespace MyOldschoolMail.Tests;

/// <summary>Ein falscher Name fiele sonst erst auf, wenn jemand die betreffende Seite öffnet.</summary>
public sealed class ResourceTests
{
    private static readonly string Source = FindSource();

    private static string FindSource()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "MyOldschoolMail.slnx")))
            d = d.Parent;
        return Path.Combine(d!.FullName, "src");
    }

    private static string AllCode() => string.Join('\n', Directory.GetFiles(Source, "*.*", SearchOption.AllDirectories)
        .Where(f => Path.GetExtension(f) is ".cs" or ".xaml" && !f.Contains("/obj/") && !f.Contains("\\obj\\") && !f.EndsWith("Icons.xaml"))
        .Select(File.ReadAllText));

    [Fact]
    public void Every_text_exists_and_is_used()
    {
        var defined = XDocument.Load(Path.Combine(Source, "MyOldschoolMail.Core/Texte.resx")).Descendants("data").Select(d => (string)d.Attribute("name")!).ToHashSet();
        var code = AllCode();
        var used = Regex.Matches(code, @"\{l:T (\w+)\}|Texts\.Get\(""(\w+)""").Select(m => m.Groups[1].Value + m.Groups[2].Value).ToHashSet();
        Assert.Empty(used.Except(defined));
        Assert.DoesNotContain(defined, k => !used.Contains(k) && !code.Contains($"\"{k}\""));
        foreach (var key in defined)
            Assert.NotEmpty(Texts.Get(key));
    }

    [Fact]
    public void Every_symbol_exists()
    {
        var defined = Regex.Matches(File.ReadAllText(Path.Combine(Source, "MyOldschoolMail.App/Icons.xaml")), "x:Key=\"icon-([\\w-]+)\"").Select(m => m.Groups[1].Value).ToHashSet();
        var used = Regex.Matches(AllCode(), @"(?:Ui\.Icon|l:Icon[^>]*? Kind)=""([\w-]+)""").Select(m => m.Groups[1].Value).Append("info").ToHashSet();
        Assert.True(used.Count > 20);
        Assert.Empty(used.Except(defined));
    }
}
