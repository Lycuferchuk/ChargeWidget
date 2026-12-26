using System.Globalization;

namespace ChargeWidget;

/// The interface has two languages, so every text is written in place as a pair.
static class Language
{
    static bool _ukrainian;

    /// "uk", "en", or null for the language of Windows.
    public static void Use(string? code) =>
        _ukrainian = (code ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName) == "uk";

    public static string Text(string english, string ukrainian) => _ukrainian ? ukrainian : english;
}
