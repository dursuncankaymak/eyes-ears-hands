using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Eeh;
using Xunit;

public class Tests
{
    static string Src([CallerFilePath] string me = "") => Path.Combine(Path.GetDirectoryName(me)!, "..", "src");

    [Theory]
    [InlineData("Card 4111 1111 1111 1111 ok", "Card [card hidden] ok")]
    [InlineData("Amex 378282246310005", "Amex [card hidden]")]
    [InlineData("IBAN DE89 3704 0044 0532 0130 00 end", "IBAN [IBAN hidden] end")]
    [InlineData("GB82 WEST 1234 5698 7654 32", "[IBAN hidden]")]
    [InlineData("TR330006100519786457841326", "[IBAN hidden]")]
    [InlineData("ID 10000000146", "ID [ID hidden]")]
    [InlineData("Order 4111111111111112, phone 05321234567", "Order 4111111111111112, phone 05321234567")]
    [InlineData("DE89 is a road, 1280,720 a point", "DE89 is a road, 1280,720 a point")]
    [InlineData("Timestamp 1766650000000", "Timestamp 1766650000000")]
    public void Hides_only_real_numbers(string text, string expected) { L.Load("en"); Assert.Equal(expected, Redact.Clean(text)); }

    [Theory]
    [InlineData("text Saved 5", "text", "Saved", 5)]
    [InlineData("text Saved", "text", "Saved", 10)]
    [InlineData("text \"Level 2\" 7", "text", "Level 2", 7)]
    [InlineData("text \"Level 2\"", "text", "Level 2", 10)]
    [InlineData("gone Please wait 30", "gone", "Please wait", 30)]
    [InlineData("still 3", "still", "", 3)]
    [InlineData("yazi Kaydedildi 5", "text", "Kaydedildi", 5)]
    public void Reads_what_to_wait_for(string line, string kind, string text, double sec) => Assert.Equal((kind, text, sec), Words.ParseWait(line.Split(' ')));

    [Fact] public void Waiting_for_nothing_is_an_error() { Assert.ThrowsAny<Exception>(() => Words.ParseWait([])); Assert.ThrowsAny<Exception>(() => Words.ParseWait(["text"])); Assert.ThrowsAny<Exception>(() => Words.ParseWait(["rain"])); }

    [Fact] public void Names_match_without_case_and_accents()
    {
        Assert.True(Ui.Same("FILE", "file")); Assert.True(Ui.Same(" Café ", "cafe")); Assert.True(Ui.Has("Save as…", "SAVE")); Assert.False(Ui.Has("Save", "")); Assert.False(Ui.Same("Save", "Save as"));
        Assert.Equal(0, Ui.Distance("Save", "save")); Assert.Equal(1, Ui.Distance("Save", "")); Assert.InRange(Ui.Distance("Settings", "Settlngs"), 0.1, 0.2);
    }

    [Fact] public void Keys()
    {
        Assert.Equal([17, 65], Native.ParseKeys("ctrl+a").Select(k => (int)k)); Assert.Equal([115], Native.ParseKeys("F4").Select(k => (int)k)); Assert.Equal([18, 9], Native.ParseKeys("alt+tab").Select(k => (int)k));
        Assert.ThrowsAny<Exception>(() => Native.ParseKeys("")); Assert.ThrowsAny<Exception>(() => Native.ParseKeys("ctrl+banana"));
    }

    [Fact] public void Picture_crop_keeps_screen_coordinates()
    {
        var s = new Shot(new byte[100 * 50 * 4], 100, 50, 1000, 200).Crop(1010, 190, 500, 30);
        Assert.Equal((90, 20, 1010, 200), (s.W, s.H, s.X, s.Y));
        Assert.Equal(0, Shot.Difference(s.Fingerprint(), s.Fingerprint())); Assert.ThrowsAny<Exception>(() => s.Crop(0, 0, 10, 10));
    }

    /// Every translated line belongs to a text in the source and has the same {0} places
    [Fact] public void Translations_fit_the_source()
    {
        var src = string.Concat(Directory.GetFiles(Src(), "*.cs").Select(File.ReadAllText));
        static string Places(string s) => string.Join(' ', Regex.Matches(s, @"\{\d[^}]*\}").Select(m => m.Value).Order());
        foreach (var f in Directory.GetFiles(Path.Combine(Src(), "lang"), "*.json"))
            foreach (var (en, other) in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f))!)
            { Assert.True(src.Contains('"' + en.Replace("\"", "\\\"") + '"'), $"{Path.GetFileName(f)}: not in the source: {en}"); Assert.Equal(Places(en), Places(other)); }
    }

    [Fact] public void Unknown_language_falls_back_to_English()
    {
        try { L.Load("xx"); Assert.Equal("done", L.T("done")); L.Load("tr"); Assert.Equal("tamam", L.T("done")); } finally { L.Load("en"); }
    }
}
