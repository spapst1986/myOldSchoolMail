using System.Globalization;
using System.Resources;

namespace MyOldschoolMail.Core;

/// <summary>Alle Texte für die Benutzer: Deutsch in Texte.resx, Englisch in Texte.en.resx.</summary>
public static class Texts
{
    private static readonly ResourceManager Resources = new("MyOldschoolMail.Core.Texte", typeof(Texts).Assembly);

    /// <summary>Bestimmt Sprache und Schreibweise von Datum und Zahlen. Wird einmal beim Start gesetzt.</summary>
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("de-AT");

    /// <summary>„de“ oder „en“.</summary>
    public static string Language => Culture.TwoLetterISOLanguageName;

    /// <param name="language">Alles außer Deutsch ergibt Englisch.</param>
    public static void SetLanguage(string language) => Culture = CultureInfo.GetCultureInfo(language == "de" ? "de-AT" : "en-GB");

    public static string Get(string key) => Get(key, Culture);

    internal static string Get(string key, CultureInfo culture) => Resources.GetString(key, culture)
        ?? throw new ArgumentException($"Text '{key}' fehlt in Texte.resx.", nameof(key));

    public static string Get(string key, params object[] args) => string.Format(Culture, Get(key), args);

    /// <param name="format">In deutscher Schreibweise, z. B. „d. MMMM yyyy“ oder „dd.MM.yyyy“.</param>
    public static string Date(IFormattable value, string format) => value.ToString(
        Language == "de" ? format : format.Replace("d. ", "d ").Replace("dd.MM.yyyy", "dd/MM/yyyy"), Culture);
}
