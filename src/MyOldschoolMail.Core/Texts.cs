using System.Globalization;
using System.Resources;

namespace MyOldschoolMail.Core;

/// <summary>Alle Texte für die Benutzer stehen in Texte.resx.</summary>
public static class Texts
{
    public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-AT");
    private static readonly ResourceManager Resources = new("MyOldschoolMail.Core.Texte", typeof(Texts).Assembly);

    public static string Get(string key) => Resources.GetString(key, CultureInfo.InvariantCulture)
        ?? throw new ArgumentException($"Text '{key}' fehlt in Texte.resx.", nameof(key));

    public static string Get(string key, params object[] args) => string.Format(German, Get(key), args);
}
