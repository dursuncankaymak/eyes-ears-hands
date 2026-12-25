namespace Eeh;

/// The command words. English is the real one, the rest are aliases: a script written on one computer has to work on every other.
static class Words
{
    static readonly Dictionary<string, string> Alias = new()
    {
        // long option names
        ["--window"] = "-p", ["--size"] = "-b", ["--out"] = "-o", ["--seconds"] = "-s", ["--file"] = "-w", ["--region"] = "-r", ["--filter"] = "-a", ["--language"] = "-d",
        // Turkish, from the version this grew out of
        ["--sonra"] = "--then", ["--hepsi"] = "--all", ["--fark"] = "--diff", ["--ince"] = "--thorough", ["--ekran"] = "--screen", ["--yazi"] = "--transcribe", ["--tut"] = "--keep",
        ["pencereler"] = "windows", ["bak"] = "look", ["oku"] = "read", ["dugmeler"] = "controls", ["bekle"] = "wait", ["yap"] = "do", ["dinle"] = "listen",
        ["tikla"] = "click", ["cift"] = "double", ["sag"] = "right", ["uzerine"] = "hover", ["varsa-tikla"] = "click-if", ["yaz"] = "type", ["doldur"] = "fill", ["tus"] = "key",
        ["kaydir"] = "scroll", ["surukle"] = "drag", ["bekle-yazi"] = "wait-text", ["bekle-yok"] = "wait-gone", ["bekle-sabit"] = "wait-still", ["bekle-degisim"] = "wait-change", ["dur"] = "sleep",
        ["yazi"] = "text", ["yok"] = "gone", ["sabit"] = "still", ["degisim"] = "change",
    };
    public static string Of(string s) => Alias.GetValueOrDefault(s, s);

    public static bool TakesValue(string s) => s is "-p" or "-b" or "-d" or "-o" or "-s" or "-w" or "-r" or "-a" or "--then" or "--lang" or "--ocr-lang";
    public static bool IsSwitch(string s) => s is "--all" or "--diff" or "--thorough" or "--screen" or "--transcribe" or "--keep";

    /// What to wait for and for how long. Text that ends in a number needs quotes: text "Level 2" 10
    public static (string kind, string text, double seconds) ParseWait(string[] a)
    {
        if (a.Length == 0) throw L.X("Nothing to wait for: change, still, text <text> or gone <text>");
        var kind = Of(a[0]); if (kind is not ("change" or "still" or "text" or "gone")) throw L.X("Unknown wait: {0}", a[0]);
        bool needsText = kind is "text" or "gone"; double sec = 10; var rest = a.Skip(1).ToList();
        var quoted = System.Text.RegularExpressions.Regex.Match(string.Join(' ', rest), "^\"(.+)\"\\s*([\\d.]*)$");
        if (quoted.Success) { rest = [quoted.Groups[1].Value]; if (quoted.Groups[2].Value != "") rest.Add(quoted.Groups[2].Value); }
        if (rest.Count > (needsText ? 1 : 0) && double.TryParse(rest[^1], System.Globalization.CultureInfo.InvariantCulture, out var v)) { sec = Math.Clamp(v, 0.1, 600); rest.RemoveAt(rest.Count - 1); }
        var text = string.Join(' ', rest).Trim();
        if (needsText && text == "") throw L.X("The text to wait for is empty");
        return (kind, text, sec);
    }
}
