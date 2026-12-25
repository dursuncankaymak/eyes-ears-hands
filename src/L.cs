using System.Globalization;
using System.Text.Json;
namespace Eeh;

/// Messages follow the Windows display language. The English text is the key; lang/xx.json holds the translation.
/// No file for a language, or a missing line, means English. Commands themselves never change with the language.
static class L
{
    public static string Code { get; private set; } = "en";
    static Dictionary<string, string> _t = [];

    public static void Load(string? code = null)
    {
        code = (code ?? Environment.GetEnvironmentVariable("EEH_LANG") ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName).ToLowerInvariant();
        using var s = typeof(L).Assembly.GetManifestResourceStream("lang." + code);
        _t = s == null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(s)!; Code = s == null ? "en" : code;
    }

    public static string T(string en, params object[] a)
    {
        var f = _t.GetValueOrDefault(en, en);
        return a.Length == 0 ? f : string.Format(CultureInfo.InvariantCulture, f, a);
    }
    public static Exception X(string en, params object[] a) => new(T(en, a));
}
